using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class DesktopUsageReaderTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private static string Sample(DateTimeOffset t, string org, double? fh, double? sd)
    {
        string u = string.Join(",", new[]
        {
            fh is { } f ? $"\"fh\":{f.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : null,
            sd is { } s ? $"\"sd\":{s.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : null
        }.Where(x => x is not null));
        return $"{{\"t\":{t.ToUnixTimeMilliseconds()},\"org\":\"{org}\",\"u\":{{{u}}}}}";
    }

    private static DesktopUsageReader ReaderWith(TestHome home, params string[] samples) =>
        new(home.Write("plan-usage-history.json", $"{{\"version\":2,\"samples\":[{string.Join(",", samples)}]}}"));

    [Fact]
    public void ReturnsLatestSampleOfTheOrganization()
    {
        using var home = new TestHome();
        var reader = ReaderWith(home,
            Sample(T0, "org-a", 10, 5),
            Sample(T0.AddMinutes(15), "org-b", 90, 90),
            Sample(T0.AddMinutes(30), "org-a", 20, 6));

        var s = reader.Read("org-a", T0.AddHours(1))!;

        Assert.Equal(20, s.FiveHour!.Pct);
        Assert.Equal(6, s.SevenDay!.Pct);
        Assert.Equal(T0.AddMinutes(30), s.At);
        Assert.Equal(UsageSource.Desktop, s.Source);
        Assert.Null(s.Opus);
        Assert.Null(s.Sonnet);
        Assert.True(s.FiveHour.ResetEstimated);
    }

    [Fact]
    public void OtherOrganizationOnlyGivesNull()
    {
        using var home = new TestHome();
        var reader = ReaderWith(home, Sample(T0, "org-b", 50, 50));
        Assert.Null(reader.Read("org-a", T0));
    }

    [Fact]
    public void UnknownOrganizationUsesEverySample()
    {
        using var home = new TestHome();
        var reader = ReaderWith(home, Sample(T0, "org-a", 10, 5), Sample(T0.AddMinutes(15), "org-b", 70, 40));
        Assert.Equal(70, reader.Read(null, T0.AddHours(1))!.FiveHour!.Pct);
    }

    [Fact]
    public void EstimatesResetFromWindowStart()
    {
        using var home = new TestHome();
        var reader = ReaderWith(home,
            Sample(T0, "o", 0, 30),
            Sample(T0.AddMinutes(15), "o", 4, 31),
            Sample(T0.AddMinutes(30), "o", 9, 32));

        var s = reader.Read("o", T0.AddHours(1))!;

        Assert.Equal(T0.AddMinutes(15).AddHours(5), s.FiveHour!.ResetsAt);
        Assert.Null(s.SevenDay!.ResetsAt); // sem início visível da semana: não inventa
    }

    [Fact]
    public void BigDropMarksNewWindow()
    {
        using var home = new TestHome();
        var reader = ReaderWith(home,
            Sample(T0, "o", 80, 1),
            Sample(T0.AddMinutes(15), "o", 3, 1));

        Assert.Equal(T0.AddMinutes(15).AddHours(5), reader.Read("o", T0.AddHours(1))!.FiveHour!.ResetsAt);
    }

    [Fact]
    public void ResetAlreadyPastIsDropped()
    {
        using var home = new TestHome();
        var reader = ReaderWith(home, Sample(T0, "o", 0, 1), Sample(T0.AddMinutes(15), "o", 5, 1));
        Assert.Null(reader.Read("o", T0.AddHours(6))!.FiveHour!.ResetsAt);
    }

    [Fact]
    public void MissingOrBrokenFileGivesNull()
    {
        using var home = new TestHome();
        Assert.Null(new DesktopUsageReader(Path.Combine(home.Root, "nope.json")).Read(null, T0));
        Assert.Null(new DesktopUsageReader(home.Write("bad.json", "{\"samples\":[{\"t\":")).Read(null, T0));
    }
}
