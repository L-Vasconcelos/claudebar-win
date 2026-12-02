namespace ClaudeBarWin.Data;

/// <summary>Uma janela de cota: % usado e quando zera. <see cref="ResetEstimated"/> = hora deduzida, não informada.</summary>
public sealed record UsageWindow(double Pct, DateTimeOffset? ResetsAt, bool ResetEstimated = false);

/// <summary>De onde veio a leitura.</summary>
public enum UsageSource
{
    /// <summary>Endpoint OAuth da Anthropic (5h, 7d, Opus, Sonnet e resets exatos).</summary>
    Api,
    /// <summary>Histórico local do Claude Desktop (só 5h e 7d, reset estimado).</summary>
    Desktop
}

/// <summary>Por que a última tentativa de leitura pela API não trouxe dado novo.</summary>
public enum FetchProblem
{
    None,
    /// <summary>Não há <c>~/.claude/.credentials.json</c> com token.</summary>
    NoCredentials,
    /// <summary>O token salvo pelo Claude Code expirou; o app não renova (só leitura).</summary>
    TokenExpired,
    /// <summary>A API devolveu 401/403.</summary>
    Unauthorized,
    /// <summary>A API devolveu 429; esperando o cooldown.</summary>
    RateLimited,
    /// <summary>Falha de rede, timeout ou resposta inesperada.</summary>
    Network
}

/// <summary>Leitura completa num instante. Opus/Sonnet são null quando a fonte não os traz.</summary>
public sealed record UsageSnapshot(
    UsageWindow? FiveHour,
    UsageWindow? SevenDay,
    UsageWindow? Opus,
    UsageWindow? Sonnet,
    UsageSource Source,
    DateTimeOffset At);

/// <summary>O que a interface precisa saber depois de cada atualização.</summary>
public sealed record UsageStatus(
    UsageSnapshot? Snapshot,
    FetchProblem Problem,
    DateTimeOffset? RetryAt,
    bool Stale,
    string? PlanLabel);
