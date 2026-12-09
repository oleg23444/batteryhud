using BatteryHud.Core;

public class UpdateTests
{
    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.2", "1.2")]
    [InlineData("V1.10.3-beta", "1.10.3")]
    [InlineData("2", "2.0")]
    public void ParsesTags(string tag, string expected)
    {
        Assert.True(UpdateCheck.TryParseVersion(tag, out var v));
        Assert.Equal(Version.Parse(expected), v);
    }

    [Theory] [InlineData("")] [InlineData(null)] [InlineData("latest")]
    public void RejectsGarbage(string? tag) => Assert.False(UpdateCheck.TryParseVersion(tag, out _));

    [Fact] public void NewerComparesNumerically()
    {
        Assert.True(UpdateCheck.IsNewer(new Version(1, 10, 0), new Version(1, 9, 5)));
        Assert.False(UpdateCheck.IsNewer(new Version(1, 2), new Version(1, 2, 0)));
        Assert.False(UpdateCheck.IsNewer(new Version(1, 1, 0), new Version(1, 2, 0)));
    }

    private const string Good = """
    {"tag_name":"v1.2.0","draft":false,"prerelease":false,"body":"- нове","html_url":"https://github.com/oleg23444/batteryhud/releases/tag/v1.2.0",
     "assets":[{"name":"notes.txt","browser_download_url":"https://github.com/oleg23444/batteryhud/releases/download/v1.2.0/notes.txt"},
     {"name":"Voltglance-Setup-1.2.0.exe","digest":"sha256:ABCDEF","browser_download_url":"https://github.com/oleg23444/batteryhud/releases/download/v1.2.0/Voltglance-Setup-1.2.0.exe"}]}
    """;

    [Fact] public void ParsesRelease()
    {
        var r = UpdateCheck.ParseRelease(Good)!;
        Assert.Equal(new Version(1, 2, 0), r.Version);
        Assert.Equal("- нове", r.Notes);
        Assert.EndsWith("Voltglance-Setup-1.2.0.exe", r.AssetUrl);
        Assert.Equal("abcdef", r.Sha256);
    }

    [Fact] public void IgnoresForeignDownloadHost()
    {
        var r = UpdateCheck.ParseRelease(Good.Replace("github.com/oleg23444/batteryhud/releases/download", "evil.example/x"))!;
        Assert.Null(r.AssetUrl);
    }

    [Fact] public void SkipsDraftsPrereleasesAndJunk()
    {
        Assert.Null(UpdateCheck.ParseRelease(Good.Replace("\"prerelease\":false", "\"prerelease\":true")));
        Assert.Null(UpdateCheck.ParseRelease("not json"));
        Assert.Null(UpdateCheck.ParseRelease("{\"message\":\"Not Found\"}"));
    }
}
