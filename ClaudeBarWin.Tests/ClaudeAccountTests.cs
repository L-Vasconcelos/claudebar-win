using ClaudeBarWin.Data;

namespace ClaudeBarWin.Tests;

public class ClaudeAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void ReadsTokenExpiryAndPlan()
    {
        using var home = new TestHome();
        home.WriteCredentials("abc", Now.AddHours(2));

        var c = new ClaudeAccount(home.Root).ReadCredentials();

        Assert.NotNull(c);
        Assert.Equal("abc", c!.AccessToken);
        Assert.False(c.IsExpired(Now));
        Assert.Equal("Max 5×", c.PlanLabel);
    }

    [Fact]
    public void ExpiredWithinOneMinuteOfExpiry()
    {
        var c = new ClaudeCredentials("t", Now.AddSeconds(30), "", "");
        Assert.True(c.IsExpired(Now));
        Assert.False(new ClaudeCredentials("t", null, "", "").IsExpired(Now));
    }

    [Theory]
    [InlineData("max", "default_claude_max_20x", "Max 20×")]
    [InlineData("pro", "", "Pro")]
    [InlineData("", "", null)]
    public void PlanLabels(string sub, string tier, string? expected) =>
        Assert.Equal(expected, new ClaudeCredentials("t", null, sub, tier).PlanLabel);

    [Fact]
    public void MissingOrBrokenFileGivesNull()
    {
        using var home = new TestHome();
        Assert.Null(new ClaudeAccount(home.Root).ReadCredentials());

        home.Write(Path.Combine(".claude", ".credentials.json"), "{ not json");
        Assert.Null(new ClaudeAccount(home.Root).ReadCredentials());

        home.Write(Path.Combine(".claude", ".credentials.json"), "{\"claudeAiOauth\":{\"accessToken\":\"\"}}");
        Assert.Null(new ClaudeAccount(home.Root).ReadCredentials());
    }

    [Fact]
    public void ReadsOrganizationEvenWithDuplicateKeys()
    {
        using var home = new TestHome();
        home.Write(".claude.json",
            "{\"projects\":{\"C:/a\":{},\"C:/a\":{}},\"oauthAccount\":{\"accountUuid\":\"x\",\"organizationUuid\":\"org-1\"}}");

        Assert.Equal("org-1", new ClaudeAccount(home.Root).ReadOrganizationUuid());
    }

    [Fact]
    public void NeverWritesToClaudeFolder()
    {
        using var home = new TestHome();
        var path = home.WriteCredentials("abc", Now.AddHours(-1));
        var before = File.ReadAllText(path);
        var stamp = File.GetLastWriteTimeUtc(path);

        var account = new ClaudeAccount(home.Root);
        account.ReadCredentials();
        account.ReadOrganizationUuid();

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.Single(Directory.GetFiles(Path.Combine(home.Root, ".claude")));
    }
}
