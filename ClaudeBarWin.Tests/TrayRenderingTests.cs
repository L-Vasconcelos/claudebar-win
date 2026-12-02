using ClaudeBarWin.Data;
using ClaudeBarWin.Infra;
using ClaudeBarWin.Tray;

namespace ClaudeBarWin.Tests;

public class TrayRenderingTests
{
    [Theory]
    [InlineData(0, 0f)]
    [InlineData(0.1, 1f)]   // uso mínimo ainda aparece como um ponto
    [InlineData(25, 90f)]
    [InlineData(100, 360f)]
    [InlineData(130, 360f)]
    public void SweepFollowsPercent(double pct, float expected) => Assert.Equal(expected, RingRenderer.Sweep(pct), 3);

    [Fact]
    public void ColorsFollowLimits()
    {
        var p = Palette.Dark;
        Assert.Equal(p.Ok, p.ForPct(69.9, false));
        Assert.Equal(p.Warn, p.ForPct(70, false));
        Assert.Equal(p.Critical, p.ForPct(90, false));
        Assert.Equal(p.Stale, p.ForPct(95, true));
    }

    [Theory]
    [InlineData(96, 32)]
    [InlineData(120, 40)]
    [InlineData(144, 48)]
    public void SlotScalesWithDpi(int dpi, int expected)
    {
        using var bmp = RingRenderer.RenderSlot(Dpi.FactorFor(dpi), null, true, Palette.Dark);
        Assert.Equal(expected, bmp.Width);
        Assert.Equal(expected, bmp.Height);
    }

    [Fact]
    public void SlotBackgroundStillCatchesClicks()
    {
        using var bmp = RingRenderer.RenderSlot(1f, null, true, Palette.Dark);
        Assert.Equal(1, bmp.GetPixel(0, 0).A); // alfa 0 deixaria o clique atravessar a janela
    }

    [Fact]
    public void RingsUseStateColor()
    {
        var now = DateTimeOffset.Now;
        var snap = new UsageSnapshot(new UsageWindow(96, null), new UsageWindow(100, null), null, null, UsageSource.Api, now);
        using var bmp = RingRenderer.RenderSlot(1f, snap, false, Palette.Dark);

        // Topo do anel de fora (7d em 100%) — centro 16, raio 10.
        var top = bmp.GetPixel(16, 6);
        Assert.Equal(Palette.Dark.Critical.ToArgb(), top.ToArgb());
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(96, 1.0f)]
    [InlineData(144, 1.5f)]
    public void DpiFactor(int dpi, float expected) =>
        Assert.Equal(dpi <= 0 ? 1f : expected, Dpi.FactorFor(dpi));

    [Fact]
    public void DpiScaleRoundsHalfUp() => Assert.Equal(17, Dpi.Scale(11, 1.5f));
}
