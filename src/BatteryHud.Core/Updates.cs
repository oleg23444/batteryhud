using System.Text.Json.Nodes;

namespace BatteryHud.Core;

/// <summary>Остання версія з GitHub Releases: що нового і де взяти установник.</summary>
public sealed record ReleaseInfo(Version Version, string Tag, string Notes, string PageUrl, string? AssetUrl, string? Sha256);

public static class UpdateCheck
{
    public const string Repo = "oleg23444/batteryhud";
    public const string RepoUrl = "https://github.com/" + Repo;
    public const string LatestApi = "https://api.github.com/repos/" + Repo + "/releases/latest";

    /// <summary>«v1.2.0», «1.2», «1.2.0-beta» → 1.2.0, 1.2, 1.2.</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().TrimStart('v', 'V');
        var end = 0;
        while (end < s.Length && (char.IsDigit(s[end]) || s[end] == '.')) end++;
        s = s[..end].Trim('.');
        if (s.Length == 0) return false;
        if (!s.Contains('.')) s += ".0";
        return Version.TryParse(s, out version!);
    }

    public static bool IsNewer(Version latest, Version current) => Normalize(latest) > Normalize(current);

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>Розбирає відповідь GitHub API. Чернетки й пре-релізи пропускає.</summary>
    public static ReleaseInfo? ParseRelease(string json)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(json) as JsonObject; } catch { return null; }
        if (o is null) return null;
        if (o["draft"]?.GetValue<bool>() == true || o["prerelease"]?.GetValue<bool>() == true) return null;
        var tag = o["tag_name"]?.GetValue<string>();
        if (!TryParseVersion(tag, out var version)) return null;

        string? url = null, sha = null;
        if (o["assets"] is JsonArray assets)
            foreach (var a in assets.OfType<JsonObject>())
            {
                var name = a["name"]?.GetValue<string>() ?? "";
                if (!name.StartsWith("Voltglance-Setup", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                url = a["browser_download_url"]?.GetValue<string>();
                var digest = a["digest"]?.GetValue<string>();
                if (digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = digest[7..].ToLowerInvariant();
                break;
            }
        if (url is not null && !IsTrustedDownload(url)) url = null;
        return new ReleaseInfo(version, tag!, o["body"]?.GetValue<string>() ?? "", o["html_url"]?.GetValue<string>() ?? RepoUrl, url, sha);
    }

    /// <summary>Качаємо тільки з нашого репозиторію на github.com.</summary>
    public static bool IsTrustedDownload(string url) =>
        url.StartsWith("https://github.com/" + Repo + "/releases/download/", StringComparison.Ordinal);
}
