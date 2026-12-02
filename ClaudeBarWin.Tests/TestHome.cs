namespace ClaudeBarWin.Tests;

/// <summary>Pasta temporária que faz o papel de %USERPROFILE% / %APPDATA% nos testes.</summary>
internal sealed class TestHome : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "claudebar-tests", Guid.NewGuid().ToString("N"));

    public TestHome() => Directory.CreateDirectory(Root);

    public string Write(string relative, string contents)
    {
        var full = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, contents);
        return full;
    }

    public string WriteCredentials(string token = "tok", DateTimeOffset? expiresAt = null,
        string sub = "max", string tier = "default_claude_max_5x")
    {
        string exp = expiresAt is { } e ? $",\"expiresAt\":{e.ToUnixTimeMilliseconds()}" : "";
        return Write(Path.Combine(".claude", ".credentials.json"),
            $"{{\"claudeAiOauth\":{{\"accessToken\":\"{token}\",\"refreshToken\":\"r\"{exp},\"subscriptionType\":\"{sub}\",\"rateLimitTier\":\"{tier}\"}}}}");
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch { }
    }
}
