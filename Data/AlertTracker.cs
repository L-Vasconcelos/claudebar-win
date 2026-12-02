namespace ClaudeBarWin.Data;

public sealed record UsageAlert(string Key, string Title, string Body);

/// <summary>
/// Decide quando avisar: uma vez por janela ao chegar em <see cref="Limits.CriticalPct"/>, rearmando
/// só abaixo de <see cref="Limits.RearmPct"/> (normalmente depois do reset). Assim uma janela que
/// oscila em 89–91% não avisa a cada leitura.
/// </summary>
public sealed class AlertTracker
{
    private readonly HashSet<string> _fired;

    /// <param name="fired">Conjunto persistido em <see cref="AppState.AlertsFired"/>; é alterado no lugar.</param>
    public AlertTracker(List<string> fired) => _fired = new HashSet<string>(fired);

    public IReadOnlyCollection<string> Fired => _fired;

    public List<UsageAlert> Check(UsageSnapshot snap, DateTimeOffset now)
    {
        var alerts = new List<UsageAlert>();
        Evaluate("5h", snap.FiveHour, "Sessão", "da janela de 5h", now, alerts);
        Evaluate("7d", snap.SevenDay, "Semana", "da janela semanal", now, alerts);
        return alerts;
    }

    private void Evaluate(string key, UsageWindow? w, string label, string phrase, DateTimeOffset now, List<UsageAlert> alerts)
    {
        if (w is null) return;
        if (w.Pct < Limits.RearmPct)
        {
            _fired.Remove(key);
            return;
        }
        if (w.Pct >= Limits.CriticalPct && _fired.Add(key))
        {
            int pct = (int)Math.Floor(w.Pct);
            string reset = UsageFormat.ResetPhrase(w, now);
            alerts.Add(new UsageAlert(key, $"{label} em {pct}%", $"Você usou {pct}% {phrase}. {reset}."));
        }
    }
}
