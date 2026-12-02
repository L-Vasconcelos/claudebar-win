using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace ClaudeBarWin.Data;

/// <summary>Resultado de uma chamada à API. <see cref="RetryAfter"/> só vem em 429.</summary>
public sealed record ApiResult(FetchProblem Problem, UsageSnapshot? Snapshot = null, TimeSpan? RetryAfter = null);

public interface IUsageApi
{
    Task<ApiResult> FetchAsync(string accessToken, CancellationToken ct = default);
}

/// <summary>
/// Lê a cota real em <c>GET https://api.anthropic.com/api/oauth/usage</c> com o token que o
/// Claude Code deixou salvo. É o mesmo endpoint que o <c>/usage</c> do Claude Code consulta;
/// não é documentado, então tudo aqui é tolerante a campos ausentes.
/// </summary>
public sealed class UsageApiClient : IUsageApi
{
    internal const string UsageUrl = "https://api.anthropic.com/api/oauth/usage";
    private const string Beta = "oauth-2025-04-20";

    private readonly HttpClient _http;
    private readonly Func<DateTimeOffset> _clock;

    public UsageApiClient(HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(15);
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    public async Task<ApiResult> FetchAsync(string accessToken, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, UsageUrl);
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
            req.Headers.TryAddWithoutValidation("anthropic-beta", Beta);

            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);

            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new ApiResult(FetchProblem.Unauthorized);

            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
                return new ApiResult(FetchProblem.RateLimited, RetryAfter: ReadRetryAfter(resp));

            if (!resp.IsSuccessStatusCode)
                return new ApiResult(FetchProblem.Network);

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var snap = Parse(json, _clock());
            return snap is null ? new ApiResult(FetchProblem.Network) : new ApiResult(FetchProblem.None, snap);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return new ApiResult(FetchProblem.Network);
        }
    }

    private static TimeSpan? ReadRetryAfter(HttpResponseMessage resp)
    {
        var ra = resp.Headers.RetryAfter;
        if (ra?.Delta is { } d) return d;
        if (ra?.Date is { } date)
        {
            var delta = date - DateTimeOffset.UtcNow;
            return delta > TimeSpan.Zero ? delta : null;
        }
        return null;
    }

    /// <summary>Converte a resposta em snapshot; null se não houver nem 5h nem 7d.</summary>
    internal static UsageSnapshot? Parse(string json, DateTimeOffset at)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var five = ParseWindow(root, "five_hour");
            var seven = ParseWindow(root, "seven_day");
            if (five is null && seven is null) return null;

            return new UsageSnapshot(
                five, seven,
                ParseWindow(root, "seven_day_opus"),
                ParseWindow(root, "seven_day_sonnet"),
                UsageSource.Api, at);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static UsageWindow? ParseWindow(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.Object) return null;
        if (!el.TryGetProperty("utilization", out var u) || u.ValueKind != JsonValueKind.Number) return null;

        DateTimeOffset? reset = null;
        if (el.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(r.GetString(), out var dto))
            reset = dto;

        return new UsageWindow(Math.Clamp(u.GetDouble(), 0, 100), reset);
    }
}
