using System.Globalization;

namespace ClaudeBarWin.Data;

/// <summary>
/// Todos os textos do app (pt-BR). Horários são mostrados no fuso de <c>now</c>, o que deixa as
/// funções puras e testáveis: em produção <c>now</c> é <see cref="DateTimeOffset.Now"/>.
/// </summary>
public static class UsageFormat
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>% inteiro, arredondado para baixo: 89,6% não aparece como 90%.</summary>
    public static int Pct(double pct) => (int)Math.Floor(Math.Clamp(pct, 0, 100));

    /// <summary>"48 min", "2h13" ou, a partir de 24 h, null (aí se mostra o dia).</summary>
    internal static string? Countdown(TimeSpan left)
    {
        if (left < TimeSpan.FromMinutes(1)) return "menos de 1 min";
        if (left < TimeSpan.FromHours(1)) return $"{(int)left.TotalMinutes} min";
        if (left < TimeSpan.FromHours(24)) return $"{(int)left.TotalHours}h{left.Minutes:00}";
        return null;
    }

    private static string Day(DateTimeOffset t) =>
        PtBr.DateTimeFormat.GetAbbreviatedDayName(t.DayOfWeek).TrimEnd('.');

    private static string Clock(DateTimeOffset t) => t.ToString("HH:mm", PtBr);

    /// <summary>Linha do painel: "Reinicia em 2h13 · 16:45" / "Reinicia sex, 05/12 · 14:00".</summary>
    public static string ResetLine(UsageWindow w, DateTimeOffset now)
    {
        if (w.ResetsAt is not { } r) return "Horário de reset desconhecido";
        var local = r.ToOffset(now.Offset);
        string approx = w.ResetEstimated ? "≈ " : "";
        string tail = w.ResetEstimated ? " (estimado)" : "";

        if (local <= now) return "Reiniciando agora";
        if (Countdown(local - now) is { } c)
            return w.ResetEstimated ? $"Reinicia em {approx}{c}{tail}" : $"Reinicia em {c} · {Clock(local)}";
        return $"Reinicia {approx}{Day(local)}, {local.ToString("dd/MM", PtBr)} · {Clock(local)}{tail}";
    }

    /// <summary>Frase do aviso: "Reinicia em 48 min (15:20)" / "Reinicia sex, 05/12 às 14:00".</summary>
    public static string ResetPhrase(UsageWindow w, DateTimeOffset now)
    {
        if (w.ResetsAt is not { } r) return "Horário de reset desconhecido";
        var local = r.ToOffset(now.Offset);
        string approx = w.ResetEstimated ? "por volta de " : "";
        if (local <= now) return "Reiniciando agora";
        if (Countdown(local - now) is { } c)
            return w.ResetEstimated ? $"Reinicia em cerca de {c}" : $"Reinicia em {c} ({Clock(local)})";
        return $"Reinicia {approx}{Day(local)}, {local.ToString("dd/MM", PtBr)} às {Clock(local)}";
    }

    /// <summary>Trecho do tooltip: "reinicia em 2h13" / "reinicia sex 14:00" / "" se desconhecido.</summary>
    internal static string ResetShort(UsageWindow w, DateTimeOffset now)
    {
        if (w.ResetsAt is not { } r) return "";
        var local = r.ToOffset(now.Offset);
        string approx = w.ResetEstimated ? "≈ " : "";
        if (local <= now) return " · reiniciando";
        if (Countdown(local - now) is { } c) return $" · reinicia em {approx}{c}";
        return $" · reinicia {approx}{Day(local)} {Clock(local)}";
    }

    /// <summary>"agora", "há 3 min", "há 2 h", "há 3 dias".</summary>
    public static string Ago(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1)) return "agora";
        if (age < TimeSpan.FromHours(1)) return $"há {(int)age.TotalMinutes} min";
        if (age < TimeSpan.FromHours(48)) return $"há {(int)age.TotalHours} h";
        return $"há {(int)age.TotalDays} dias";
    }

    public static string SourceLabel(UsageSource s) => s switch
    {
        UsageSource.Api => "Fonte: API Anthropic",
        UsageSource.Desktop => "Fonte: Claude Desktop (local)",
        _ => ""
    };

    /// <summary>Rodapé do painel: "Atualizado há 3 min" ou, se velho, "Última leitura às 12:58".</summary>
    public static string UpdatedLine(UsageSnapshot snap, bool stale, DateTimeOffset now)
    {
        var at = snap.At.ToOffset(now.Offset);
        if (!stale) return now - at < TimeSpan.FromMinutes(1) ? "Atualizado agora" : $"Atualizado {Ago(now - at)}";
        return at.Date == now.Date
            ? $"Última leitura às {Clock(at)}"
            : $"Última leitura em {at.ToString("dd/MM", PtBr)} às {Clock(at)}";
    }

    /// <summary>Título e texto do aviso dentro do painel, ou null quando está tudo em dia.</summary>
    public static (string Title, string Text)? Banner(UsageStatus st, DateTimeOffset now)
    {
        string? fallback = st.Snapshot?.Source == UsageSource.Desktop && !st.Stale
            ? " Enquanto isso, uso os dados do Claude Desktop."
            : null;
        string staleNote = st.Snapshot is { } s && st.Stale
            ? $" Mostrando a leitura {Ago(now - s.At)}."
            : st.Snapshot is null ? " Ainda não há leitura para mostrar." : "";
        string extra = fallback ?? staleNote;

        switch (st.Problem)
        {
            case FetchProblem.TokenExpired:
                return ("Token expirado", "Abra o Claude Code para renovar." + extra);
            case FetchProblem.NoCredentials:
                return ("Claude Code sem login", "Faça login no Claude Code para ver o uso." + extra);
            case FetchProblem.Unauthorized:
                return ("Acesso negado pela API", "Abra o Claude Code para renovar o login." + extra);
            case FetchProblem.RateLimited:
                string when = st.RetryAt is { } ra ? $" Tento de novo às {Clock(ra.ToOffset(now.Offset))}." : "";
                return ("API em pausa por limite (429)", when.TrimStart() + extra);
            case FetchProblem.Network:
                return ("Sem conexão com a API", "Tento de novo na próxima leitura." + extra);
        }
        if (st.Stale && st.Snapshot is { } old)
            return ("Sem leitura recente", $"Última leitura {Ago(now - old.At)}.");
        return null;
    }

    /// <summary>Texto do tooltip dos anéis (uma linha por janela, mais o problema se houver).</summary>
    public static string Tooltip(UsageStatus st, DateTimeOffset now)
    {
        var lines = new List<string>();
        if (st.Snapshot is { } s)
        {
            if (s.FiveHour is { } f) lines.Add($"Sessão 5h: {Pct(f.Pct)}%{ResetShort(f, now)}");
            if (s.SevenDay is { } w) lines.Add($"Semana 7d: {Pct(w.Pct)}%{ResetShort(w, now)}");
        }
        if (Banner(st, now) is { } b)
            lines.Add(st.Snapshot is null ? $"ClaudeBar: {b.Title}" : b.Title + (st.Stale && st.Snapshot is { } o ? $" (leitura {Ago(now - o.At)})" : ""));
        if (lines.Count == 0) lines.Add("ClaudeBar: lendo o uso…");
        return string.Join("\n", lines);
    }
}
