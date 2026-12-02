using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class UsageFormatTests
{
    // Quarta, 02/12/2026 14:32 em Brasília.
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 14, 32, 0, TimeSpan.FromHours(-3));

    [Theory]
    [InlineData(89.99, 89)]
    [InlineData(-3, 0)]
    [InlineData(150, 100)]
    public void PctRoundsDownAndClamps(double input, int expected) => Assert.Equal(expected, UsageFormat.Pct(input));

    [Fact]
    public void ResetLineUsesCountdownThenWeekday()
    {
        Assert.Equal("Reinicia em 2h13 · 16:45",
            UsageFormat.ResetLine(new UsageWindow(42, Now.AddHours(2).AddMinutes(13)), Now));
        Assert.Equal("Reinicia em 48 min · 15:20",
            UsageFormat.ResetLine(new UsageWindow(42, Now.AddMinutes(48)), Now));
        Assert.Equal("Reinicia sáb, 05/12 · 14:00",
            UsageFormat.ResetLine(new UsageWindow(18, new DateTimeOffset(2026, 12, 5, 17, 0, 0, TimeSpan.Zero)), Now));
    }

    [Fact]
    public void ResetLineShowsLocalTimeOfNow()
    {
        // Reset informado em UTC aparece no fuso de "now".
        var reset = new DateTimeOffset(2026, 12, 2, 19, 45, 0, TimeSpan.Zero);
        Assert.Equal("Reinicia em 2h13 · 16:45", UsageFormat.ResetLine(new UsageWindow(1, reset), Now));
    }

    [Fact]
    public void EstimatedAndUnknownResets()
    {
        Assert.Equal("Reinicia em ≈ 1h40 (estimado)",
            UsageFormat.ResetLine(new UsageWindow(78, Now.AddMinutes(100), true), Now));
        Assert.Equal("Horário de reset desconhecido", UsageFormat.ResetLine(new UsageWindow(78, null), Now));
        Assert.Equal("Reiniciando agora", UsageFormat.ResetLine(new UsageWindow(78, Now.AddMinutes(-1)), Now));
    }

    [Theory]
    [InlineData(20, "agora")]
    [InlineData(180, "há 3 min")]
    [InlineData(7200, "há 2 h")]
    [InlineData(3 * 86400, "há 3 dias")]
    public void Ago(int seconds, string expected) => Assert.Equal(expected, UsageFormat.Ago(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void TooltipHasOneLinePerWindow()
    {
        var snap = new UsageSnapshot(
            new UsageWindow(42, Now.AddHours(2).AddMinutes(13)),
            new UsageWindow(18, new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.FromHours(-3))),
            null, null, UsageSource.Api, Now.AddMinutes(-3));
        var st = new UsageStatus(snap, FetchProblem.None, null, false, "Max 5×");

        Assert.Equal("Sessão 5h: 42% · reinicia em 2h13\nSemana 7d: 18% · reinicia sáb 14:00",
            UsageFormat.Tooltip(st, Now));
    }

    [Fact]
    public void TooltipAddsProblemLine()
    {
        var snap = new UsageSnapshot(new UsageWindow(42, null), null, null, null, UsageSource.Api, Now.AddHours(-2));
        var st = new UsageStatus(snap, FetchProblem.RateLimited, Now.AddMinutes(25), true, null);

        Assert.Equal("Sessão 5h: 42%\nAPI em pausa por limite (429) (leitura há 2 h)", UsageFormat.Tooltip(st, Now));
        Assert.Equal("ClaudeBar: Claude Code sem login",
            UsageFormat.Tooltip(new UsageStatus(null, FetchProblem.NoCredentials, null, true, null), Now));
    }

    [Fact]
    public void BannerExplainsFallbackAndRetry()
    {
        var desktop = new UsageSnapshot(new UsageWindow(78, null, true), null, null, null, UsageSource.Desktop, Now.AddMinutes(-12));
        var b = UsageFormat.Banner(new UsageStatus(desktop, FetchProblem.TokenExpired, null, false, null), Now)!.Value;
        Assert.Equal("Token expirado", b.Title);
        Assert.Equal("Abra o Claude Code para renovar. Enquanto isso, uso os dados do Claude Desktop.", b.Text);

        var api = desktop with { Source = UsageSource.Api, At = Now.AddHours(-2) };
        var r = UsageFormat.Banner(new UsageStatus(api, FetchProblem.RateLimited, Now.AddMinutes(25), true, null), Now)!.Value;
        Assert.Equal("Tento de novo às 14:57. Mostrando a leitura há 2 h.", r.Text);

        Assert.Null(UsageFormat.Banner(new UsageStatus(api with { At = Now }, FetchProblem.None, null, false, null), Now));
    }

    [Fact]
    public void UpdatedLine()
    {
        var snap = new UsageSnapshot(null, null, null, null, UsageSource.Api, Now.AddMinutes(-3));
        Assert.Equal("Atualizado há 3 min", UsageFormat.UpdatedLine(snap, false, Now));
        Assert.Equal("Última leitura às 14:29", UsageFormat.UpdatedLine(snap, true, Now));
    }
}
