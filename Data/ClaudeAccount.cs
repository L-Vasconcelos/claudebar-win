using System.Text.Json;

namespace ClaudeBarWin.Data;

/// <summary>Token e plano lidos de <c>~/.claude/.credentials.json</c>.</summary>
public sealed record ClaudeCredentials(
    string AccessToken,
    DateTimeOffset? ExpiresAt,
    string SubscriptionType,
    string RateLimitTier)
{
    /// <summary>Expirado ou a menos de 60 s de expirar (folga para relógio dessincronizado).</summary>
    public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } e && now >= e.AddSeconds(-60);

    /// <summary>"Max 5×", "Max 20×", "Pro"… ou null se o plano não é conhecido.</summary>
    public string? PlanLabel
    {
        get
        {
            if (RateLimitTier.Contains("max_20x", StringComparison.OrdinalIgnoreCase)) return "Max 20×";
            if (RateLimitTier.Contains("max_5x", StringComparison.OrdinalIgnoreCase)) return "Max 5×";
            if (string.IsNullOrWhiteSpace(SubscriptionType)) return null;
            return char.ToUpperInvariant(SubscriptionType[0]) + SubscriptionType[1..];
        }
    }
}

/// <summary>
/// Lê a conta do Claude Code <b>somente para leitura</b>. Este app nunca renova o token nem grava
/// nada em <c>~/.claude</c>: quem renova é o próprio Claude Code, quando é usado. Assim não há
/// risco de trocar o refresh token por baixo de uma sessão aberta e deslogá-la.
/// </summary>
public sealed class ClaudeAccount
{
    private readonly string _home;

    public ClaudeAccount(string? userHome = null)
        => _home = userHome ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private string CredentialsPath => Path.Combine(_home, ".claude", ".credentials.json");
    private string ClaudeJsonPath => Path.Combine(_home, ".claude.json");

    /// <summary>Credenciais atuais, ou null se o arquivo não existe, não tem token ou está ilegível.</summary>
    public ClaudeCredentials? ReadCredentials()
    {
        try
        {
            using var doc = ParseShared(CredentialsPath);
            if (doc is null || !doc.RootElement.TryGetProperty("claudeAiOauth", out var o)) return null;

            string? token = o.TryGetProperty("accessToken", out var t) ? t.GetString() : null;
            if (string.IsNullOrEmpty(token)) return null;

            DateTimeOffset? exp = o.TryGetProperty("expiresAt", out var e) && e.ValueKind == JsonValueKind.Number
                ? DateTimeOffset.FromUnixTimeMilliseconds(e.GetInt64())
                : null;
            return new ClaudeCredentials(token, exp, GetString(o, "subscriptionType"), GetString(o, "rateLimitTier"));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// UUID da organização logada no Claude Code (<c>~/.claude.json → oauthAccount.organizationUuid</c>),
    /// usado para filtrar o histórico do Claude Desktop. JsonDocument aceita as chaves duplicadas
    /// que esse arquivo às vezes tem.
    /// </summary>
    public string? ReadOrganizationUuid()
    {
        try
        {
            using var doc = ParseShared(ClaudeJsonPath);
            if (doc is null) return null;
            if (!doc.RootElement.TryGetProperty("oauthAccount", out var acc) || acc.ValueKind != JsonValueKind.Object)
                return null;
            var org = GetString(acc, "organizationUuid");
            return org.Length == 0 ? null : org;
        }
        catch
        {
            return null;
        }
    }

    private static JsonDocument? ParseShared(string path)
    {
        if (!File.Exists(path)) return null;
        // FileShare.ReadWrite: o Claude Code pode estar gravando o arquivo neste instante.
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonDocument.Parse(fs);
    }

    private static string GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
