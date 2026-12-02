using System.Net;
using System.Net.Http;
using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class UsageApiClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private const string FullJson = """
        {
          "five_hour": { "utilization": 42.0, "resets_at": "2026-12-02T14:13:00+00:00" },
          "seven_day": { "utilization": 18.5, "resets_at": "2026-12-05T17:00:00+00:00" },
          "seven_day_opus": { "utilization": 9.0, "resets_at": null },
          "seven_day_sonnet": null,
          "extra_usage": { "is_enabled": false }
        }
        """;

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(respond(request));
        }
    }

    [Fact]
    public void ParsesAllWindows()
    {
        var s = UsageApiClient.Parse(FullJson, Now)!;

        Assert.Equal(42.0, s.FiveHour!.Pct);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 14, 13, 0, TimeSpan.Zero), s.FiveHour.ResetsAt);
        Assert.False(s.FiveHour.ResetEstimated);
        Assert.Equal(18.5, s.SevenDay!.Pct);
        Assert.Equal(9.0, s.Opus!.Pct);
        Assert.Null(s.Opus.ResetsAt);
        Assert.Null(s.Sonnet);
        Assert.Equal(UsageSource.Api, s.Source);
        Assert.Equal(Now, s.At);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("{\"five_hour\":{\"resets_at\":\"2026-12-02T14:00:00Z\"}}")]
    public void UnusableBodiesGiveNull(string json) => Assert.Null(UsageApiClient.Parse(json, Now));

    [Fact]
    public void ClampsOutOfRangePercent()
    {
        var s = UsageApiClient.Parse("{\"five_hour\":{\"utilization\":130}}", Now)!;
        Assert.Equal(100, s.FiveHour!.Pct);
    }

    [Fact]
    public async Task SendsBearerTokenAndBetaHeader()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(FullJson) });
        var r = await new UsageApiClient(handler, () => Now).FetchAsync("secret");

        Assert.Equal(FetchProblem.None, r.Problem);
        Assert.Equal("Bearer secret", handler.Last!.Headers.GetValues("Authorization").Single());
        Assert.Equal("oauth-2025-04-20", handler.Last.Headers.GetValues("anthropic-beta").Single());
        Assert.Equal(HttpMethod.Get, handler.Last.Method);
    }

    [Fact]
    public async Task RateLimitCarriesRetryAfter()
    {
        var handler = new FakeHandler(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(900));
            return resp;
        });
        var r = await new UsageApiClient(handler).FetchAsync("t");

        Assert.Equal(FetchProblem.RateLimited, r.Problem);
        Assert.Equal(TimeSpan.FromSeconds(900), r.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, FetchProblem.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, FetchProblem.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError, FetchProblem.Network)]
    public async Task MapsErrorStatus(HttpStatusCode code, FetchProblem expected)
    {
        var r = await new UsageApiClient(new FakeHandler(_ => new HttpResponseMessage(code))).FetchAsync("t");
        Assert.Equal(expected, r.Problem);
    }

    [Fact]
    public async Task ExceptionsBecomeNetworkProblem()
    {
        var r = await new UsageApiClient(new FakeHandler(_ => throw new HttpRequestException("offline"))).FetchAsync("t");
        Assert.Equal(FetchProblem.Network, r.Problem);
    }
}
