using ClaudeBarWin.Data;
using Microsoft.Win32;

namespace ClaudeBarWin.Tray;

/// <summary>Cores do mockup aprovado, em versão para barra escura e clara.</summary>
public sealed record Palette(
    bool Light,
    Color Ok, Color Warn, Color Critical, Color Stale, Color RingTrack,
    Color Background, Color Border, Color Text, Color SubText, Color Muted, Color Divider,
    Color ChipBack, Color BarTrack, Color ButtonBack, Color ButtonHover,
    Color InfoBack, Color InfoIcon, Color NeutralBack, Color NeutralIcon)
{
    public static readonly Palette Dark = new(
        Light: false,
        Ok: Hex("#8FD3C8"), Warn: Hex("#F2B84B"), Critical: Hex("#E5534B"), Stale: Hex("#7A7A7A"),
        RingTrack: Color.FromArgb(41, 255, 255, 255),
        Background: Hex("#2B2B2B"), Border: Hex("#3A3A3A"), Text: Hex("#FFFFFF"), SubText: Hex("#ABABAB"),
        Muted: Hex("#8C8C8C"), Divider: Hex("#3A3A3A"),
        ChipBack: Color.FromArgb(20, 255, 255, 255), BarTrack: Color.FromArgb(31, 255, 255, 255),
        ButtonBack: Color.FromArgb(15, 255, 255, 255), ButtonHover: Color.FromArgb(36, 255, 255, 255),
        InfoBack: Color.FromArgb(26, 143, 211, 200), InfoIcon: Hex("#8FD3C8"),
        NeutralBack: Color.FromArgb(15, 255, 255, 255), NeutralIcon: Hex("#ABABAB"));

    public static readonly Palette LightTheme = new(
        Light: true,
        Ok: Hex("#1F8A78"), Warn: Hex("#B87800"), Critical: Hex("#C42B1C"), Stale: Hex("#9A9A9A"),
        RingTrack: Color.FromArgb(36, 0, 0, 0),
        Background: Hex("#F9F9F9"), Border: Hex("#E0E0E0"), Text: Hex("#1A1A1A"), SubText: Hex("#5C5C5C"),
        Muted: Hex("#6E6E6E"), Divider: Hex("#E5E5E5"),
        ChipBack: Color.FromArgb(15, 0, 0, 0), BarTrack: Color.FromArgb(25, 0, 0, 0),
        ButtonBack: Color.FromArgb(10, 0, 0, 0), ButtonHover: Color.FromArgb(28, 0, 0, 0),
        InfoBack: Color.FromArgb(26, 31, 138, 120), InfoIcon: Hex("#1F8A78"),
        NeutralBack: Color.FromArgb(10, 0, 0, 0), NeutralIcon: Hex("#5C5C5C"));

    /// <summary>Cor de um anel/barra: cinza se desatualizado, senão pelo limite atingido.</summary>
    public Color ForPct(double pct, bool stale) =>
        stale ? Stale : pct >= Limits.CriticalPct ? Critical : pct >= Limits.WarnPct ? Warn : Ok;

    /// <summary>Segue o tema da barra de tarefas do Windows (SystemUsesLightTheme).</summary>
    public static Palette FromSystem()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int v && v != 0 ? LightTheme : Dark;
        }
        catch
        {
            return Dark;
        }
    }

    private static Color Hex(string hex) => ColorTranslator.FromHtml(hex);
}
