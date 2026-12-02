using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class StateStoreTests
{
    [Fact]
    public void RoundTripsSnapshotCooldownAndAlerts()
    {
        using var home = new TestHome();
        var path = Path.Combine(home.Root, "sub", "state.json");
        var at = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.FromHours(-3));
        var store = new StateStore(path);

        store.Save(new AppState
        {
            LastSnapshot = new UsageSnapshot(
                new UsageWindow(42, at.AddHours(2)), new UsageWindow(18, at.AddDays(3), true),
                null, new UsageWindow(12, null), UsageSource.Desktop, at),
            CooldownUntil = at.AddMinutes(20),
            AlertsFired = new List<string> { "7d" }
        });
        var back = store.Load();

        Assert.Equal(42, back.LastSnapshot!.FiveHour!.Pct);
        Assert.True(back.LastSnapshot.SevenDay!.ResetEstimated);
        Assert.Null(back.LastSnapshot.Opus);
        Assert.Equal(UsageSource.Desktop, back.LastSnapshot.Source);
        Assert.Equal(at, back.LastSnapshot.At);
        Assert.Equal(at.AddMinutes(20), back.CooldownUntil);
        Assert.Equal(new[] { "7d" }, back.AlertsFired);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void CorruptOrMissingFileGivesEmptyState()
    {
        using var home = new TestHome();
        Assert.Null(new StateStore(Path.Combine(home.Root, "none.json")).Load().LastSnapshot);
        Assert.Null(new StateStore(home.Write("state.json", "{ broken")).Load().LastSnapshot);
    }
}
