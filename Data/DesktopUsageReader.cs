using System.Text.Json;

namespace ClaudeBarWin.Data;

/// <summary>
/// Fonte reserva: <c>%APPDATA%\Claude\plan-usage-history.json</c>, histórico que o Claude Desktop
/// grava sozinho (~a cada 15 min). Não usa token nem rede, então funciona com o token expirado ou
/// com a API em 429. Formato: <c>{ "version": 2, "samples": [ { "t": epochMs, "org": "uuid",
/// "u": { "fh": %5h, "sd": %7d } } ] }</c>. Não traz Opus/Sonnet nem hora de reset.
/// </summary>
public sealed class DesktopUsageReader
{
    private readonly string _path;

    public DesktopUsageReader(string? path = null)
        => _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Claude", "plan-usage-history.json");

    internal readonly record struct Sample(DateTimeOffset At, double? FiveHour, double? SevenDay);

    /// <summary>
    /// Última leitura da organização <paramref name="orgUuid"/> (amostras de outras contas são
    /// ignoradas; amostras sem <c>org</c> só valem quando a org é desconhecida). Null se não houver.
    /// </summary>
    public UsageSnapshot? Read(string? orgUuid, DateTimeOffset now)
    {
        var samples = ReadSamples(orgUuid);
        if (samples.Count == 0) return null;

        var last = samples[^1];
        return new UsageSnapshot(
            Window(samples, last.FiveHour, TimeSpan.FromHours(5), s => s.FiveHour, now),
            Window(samples, last.SevenDay, TimeSpan.FromDays(7), s => s.SevenDay, now),
            null, null, UsageSource.Desktop, last.At);
    }

    private static UsageWindow? Window(
        List<Sample> samples, double? pct, TimeSpan length, Func<Sample, double?> pick, DateTimeOffset now) =>
        pct is { } p
            ? new UsageWindow(Math.Clamp(p, 0, 100), EstimateReset(samples, length, pick, now), ResetEstimated: true)
            : null;

    /// <summary>
    /// Estima o reset: acha, de trás para frente, a amostra em que a janela começou (0 → positivo,
    /// ou queda de 10 pontos ou mais = janela anterior zerou) e soma a duração da janela. Sem início
    /// visível, ou com o resultado já no passado, devolve null em vez de inventar uma hora.
    /// </summary>
    internal static DateTimeOffset? EstimateReset(
        IReadOnlyList<Sample> samples, TimeSpan length, Func<Sample, double?> pick, DateTimeOffset now)
    {
        for (int i = samples.Count - 1; i > 0; i--)
        {
            double? cur = pick(samples[i]), prev = pick(samples[i - 1]);
            if (cur is null || prev is null) continue;
            if ((cur > 0 && prev <= 0) || prev - cur >= 10)
            {
                var reset = samples[i].At + length;
                return reset > now ? reset : null;
            }
        }
        return null;
    }

    private List<Sample> ReadSamples(string? orgUuid)
    {
        var result = new List<Sample>();
        try
        {
            if (!File.Exists(_path)) return result;
            using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            if (!doc.RootElement.TryGetProperty("samples", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return result;

            foreach (var el in arr.EnumerateArray())
            {
                if (!el.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.Number) continue;

                string? org = el.TryGetProperty("org", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;
                if (orgUuid is not null && !string.Equals(org, orgUuid, StringComparison.OrdinalIgnoreCase)) continue;

                double? fh = null, sd = null;
                if (el.TryGetProperty("u", out var u) && u.ValueKind == JsonValueKind.Object)
                {
                    if (u.TryGetProperty("fh", out var f) && f.ValueKind == JsonValueKind.Number) fh = f.GetDouble();
                    if (u.TryGetProperty("sd", out var s) && s.ValueKind == JsonValueKind.Number) sd = s.GetDouble();
                }
                if (fh is null && sd is null) continue;
                result.Add(new Sample(DateTimeOffset.FromUnixTimeMilliseconds(t.GetInt64()), fh, sd));
            }
        }
        catch
        {
            // Arquivo pela metade ou em outro formato: trata como "sem dado".
            result.Clear();
        }
        result.Sort((a, b) => a.At.CompareTo(b.At));
        return result;
    }
}
