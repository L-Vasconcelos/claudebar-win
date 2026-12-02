using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class AlertTrackerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 14, 32, 0, TimeSpan.FromHours(-3));

    private static UsageSnapshot Snap(double five, double seven) => new(
        new UsageWindow(five, Now.AddMinutes(48)), new UsageWindow(seven, Now.AddDays(3)),
        null, null, UsageSource.Api, Now);

    [Fact]
    public void FiresOncePerWindowAndRearmsBelow85()
    {
        var t = new AlertTracker(new List<string>());

        Assert.Empty(t.Check(Snap(89.9, 10), Now));
        var first = t.Check(Snap(90, 10), Now);
        Assert.Single(first);
        Assert.Equal("Sessão em 90%", first[0].Title);
        Assert.Equal("Você usou 90% da janela de 5h. Reinicia em 48 min (15:20).", first[0].Body);

        Assert.Empty(t.Check(Snap(99, 10), Now));
        Assert.Empty(t.Check(Snap(86, 10), Now)); // ainda acima do rearme
        Assert.Empty(t.Check(Snap(91, 10), Now));

        Assert.Empty(t.Check(Snap(3, 10), Now)); // reset da janela
        Assert.Single(t.Check(Snap(92, 10), Now));
    }

    [Fact]
    public void WindowsAreIndependent()
    {
        var t = new AlertTracker(new List<string>());
        var alerts = t.Check(Snap(95, 93), Now);

        Assert.Equal(2, alerts.Count);
        Assert.Contains(alerts, a => a.Title == "Semana em 93%");
        Assert.Equal(new[] { "5h", "7d" }, t.Fired.OrderBy(x => x));
    }

    [Fact]
    public void StartsFromPersistedState()
    {
        var t = new AlertTracker(new List<string> { "5h" });
        Assert.Empty(t.Check(Snap(95, 10), Now));
    }
}
