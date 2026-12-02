namespace ClaudeBarWin.Data;

/// <summary>Valores fixos do app (não há tela de configuração).</summary>
public static class Limits
{
    /// <summary>A partir daqui o anel fica âmbar.</summary>
    public const double WarnPct = 70;

    /// <summary>A partir daqui o anel fica vermelho e o Windows avisa.</summary>
    public const double CriticalPct = 90;

    /// <summary>O aviso só volta a disparar depois de a janela cair abaixo disto.</summary>
    public const double RearmPct = 85;

    /// <summary>Intervalo entre leituras automáticas.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(5);

    /// <summary>Pausa mínima depois de um 429, mesmo que a API peça menos.</summary>
    public static readonly TimeSpan MinCooldown = TimeSpan.FromMinutes(5);

    /// <summary>Leitura mais velha que isto deixa os anéis cinza.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);
}
