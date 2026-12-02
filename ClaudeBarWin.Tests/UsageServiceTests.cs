using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class UsageServiceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeApi : IUsageApi
    {
        public Queue<ApiResult> Results { get; } = new();
        public int Calls { get; private set; }

        public Task<ApiResult> FetchAsync(string accessToken, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : new ApiResult(FetchProblem.Network));
        }
    }

    private sealed class Rig : IDisposable
    {
        public TestHome Home { get; } = new();
        public FakeApi Api { get; } = new();
        public DateTimeOffset Now { get; set; } = T0;
        public string StatePath => Path.Combine(Home.Root, "state.json");
        public string DesktopPath => Path.Combine(Home.Root, "plan-usage-history.json");

        public UsageService NewService() => new(
            new ClaudeAccount(Home.Root), Api, new DesktopUsageReader(DesktopPath), new StateStore(StatePath), () => Now);

        public void WriteDesktop(DateTimeOffset at, double fh, double sd) =>
            Home.Write("plan-usage-history.json",
                $"{{\"version\":2,\"samples\":[{{\"t\":{at.ToUnixTimeMilliseconds()},\"org\":\"o\",\"u\":{{\"fh\":{fh},\"sd\":{sd}}}}}]}}");

        public void Dispose() => Home.Dispose();
    }

    private static ApiResult Ok(DateTimeOffset at, double five = 42, double seven = 18) =>
        new(FetchProblem.None, new UsageSnapshot(
            new UsageWindow(five, at.AddHours(2)), new UsageWindow(seven, at.AddDays(3)),
            new UsageWindow(9, null), new UsageWindow(12, null), UsageSource.Api, at));

    [Fact]
    public async Task ApiSuccessBecomesCurrentAndIsCached()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddHours(4));
        rig.Api.Results.Enqueue(Ok(T0));

        var st = await rig.NewService().RefreshAsync();

        Assert.Equal(FetchProblem.None, st.Problem);
        Assert.False(st.Stale);
        Assert.Equal(42, st.Snapshot!.FiveHour!.Pct);
        Assert.Equal("Max 5×", st.PlanLabel);

        // Um novo processo começa com a leitura salva.
        var restarted = rig.NewService();
        Assert.Equal(42, restarted.Current.Snapshot!.FiveHour!.Pct);
    }

    [Fact]
    public async Task ExpiredTokenSkipsApiAndUsesDesktop()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddMinutes(-5));
        rig.WriteDesktop(T0.AddMinutes(-10), 78, 55);

        var st = await rig.NewService().RefreshAsync();

        Assert.Equal(0, rig.Api.Calls);
        Assert.Equal(FetchProblem.TokenExpired, st.Problem);
        Assert.Equal(UsageSource.Desktop, st.Snapshot!.Source);
        Assert.Equal(78, st.Snapshot.FiveHour!.Pct);
        Assert.False(st.Stale);
    }

    [Fact]
    public async Task OlderDesktopSampleDoesNotReplaceNewerApiReading()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddHours(4));
        rig.Api.Results.Enqueue(Ok(T0));
        var svc = rig.NewService();
        await svc.RefreshAsync();

        rig.WriteDesktop(T0.AddMinutes(-20), 10, 10);
        rig.Now = T0.AddMinutes(5);
        var st = await svc.RefreshAsync(); // FakeApi agora devolve Network

        Assert.Equal(FetchProblem.Network, st.Problem);
        Assert.Equal(UsageSource.Api, st.Snapshot!.Source);
        Assert.Equal(42, st.Snapshot.FiveHour!.Pct);
    }

    [Fact]
    public async Task RateLimitPausesApiEvenAcrossRestart()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddDays(1));
        rig.Api.Results.Enqueue(new ApiResult(FetchProblem.RateLimited, RetryAfter: TimeSpan.FromMinutes(20)));

        var st = await rig.NewService().RefreshAsync();
        Assert.Equal(FetchProblem.RateLimited, st.Problem);
        Assert.Equal(T0.AddMinutes(20), st.RetryAt);
        Assert.Equal(1, rig.Api.Calls);

        // Reiniciar o app não fura a pausa.
        rig.Now = T0.AddMinutes(10);
        st = await rig.NewService().RefreshAsync();
        Assert.Equal(FetchProblem.RateLimited, st.Problem);
        Assert.Equal(1, rig.Api.Calls);

        // Passada a pausa, volta a chamar.
        rig.Now = T0.AddMinutes(21);
        rig.Api.Results.Enqueue(Ok(rig.Now));
        st = await rig.NewService().RefreshAsync();
        Assert.Equal(FetchProblem.None, st.Problem);
        Assert.Equal(2, rig.Api.Calls);
    }

    [Fact]
    public async Task ShortRetryAfterStillWaitsMinimumCooldown()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddDays(1));
        rig.Api.Results.Enqueue(new ApiResult(FetchProblem.RateLimited, RetryAfter: TimeSpan.FromSeconds(10)));

        var st = await rig.NewService().RefreshAsync();

        Assert.Equal(T0 + Limits.MinCooldown, st.RetryAt);
    }

    [Fact]
    public async Task NoCredentialsWithoutDesktopHasNoSnapshot()
    {
        using var rig = new Rig();
        var st = await rig.NewService().RefreshAsync();

        Assert.Equal(FetchProblem.NoCredentials, st.Problem);
        Assert.Null(st.Snapshot);
        Assert.True(st.Stale);
        Assert.Equal(0, rig.Api.Calls);
    }

    [Fact]
    public async Task OldReadingTurnsStale()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddDays(1));
        rig.Api.Results.Enqueue(Ok(T0));
        var svc = rig.NewService();
        await svc.RefreshAsync();

        rig.Now = T0 + Limits.StaleAfter + TimeSpan.FromMinutes(1);
        var st = await svc.RefreshAsync();

        Assert.True(st.Stale);
        Assert.Equal(42, st.Snapshot!.FiveHour!.Pct);
    }

    [Fact]
    public async Task CriticalUsageRaisesOneAlertUntilItDrops()
    {
        using var rig = new Rig();
        rig.Home.WriteCredentials(expiresAt: T0.AddDays(1));
        var svc = rig.NewService();

        rig.Api.Results.Enqueue(Ok(T0, five: 91));
        await svc.RefreshAsync();
        Assert.Single(svc.PendingAlerts);
        Assert.Equal("Sessão em 91%", svc.PendingAlerts[0].Title);

        rig.Api.Results.Enqueue(Ok(T0, five: 95));
        await svc.RefreshAsync();
        Assert.Empty(svc.PendingAlerts);

        // Reiniciar não repete o aviso.
        rig.Api.Results.Enqueue(Ok(T0, five: 96));
        var restarted = rig.NewService();
        await restarted.RefreshAsync();
        Assert.Empty(restarted.PendingAlerts);
    }
}
