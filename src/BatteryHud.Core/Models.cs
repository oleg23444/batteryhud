using System.Text.Json;
using System.Text.RegularExpressions;

namespace BatteryHud.Core;

/// <summary>Один пристрій, як його повернув сканер.</summary>
public sealed record DeviceReading(string Id, string Name, int? Percent, bool Connected);

public static class BatteryParser
{
    /// <summary>Розбирає JSON зі скрипту PowerShell (масив або один об'єкт). Дублі за назвою зливає в один пристрій.</summary>
    public static List<DeviceReading> Parse(string? json)
    {
        var result = new List<DeviceReading>();
        if (string.IsNullOrWhiteSpace(json)) return result;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); } catch (JsonException) { return result; }
        using (doc)
        {
            var items = doc.RootElement.ValueKind switch
            {
                JsonValueKind.Array => doc.RootElement.EnumerateArray().ToList(),
                JsonValueKind.Object => new List<JsonElement> { doc.RootElement },
                _ => new List<JsonElement>()
            };
            var groups = new Dictionary<string, (string id, string name, int? pct, bool conn)>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in items)
            {
                if (it.ValueKind != JsonValueKind.Object) continue;
                var name = CleanName(Str(it, "name"));
                if (string.IsNullOrEmpty(name)) continue;
                var id = Str(it, "id") ?? name;
                int? pct = null;
                if (it.TryGetProperty("pct", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) && v is >= 0 and <= 100) pct = v;
                var conn = !(it.TryGetProperty("conn", out var c) && c.ValueKind == JsonValueKind.False);
                if (groups.TryGetValue(name, out var g))
                    groups[name] = (g.id, g.name, g.pct ?? (conn ? pct : null), g.conn || conn);
                else
                    groups[name] = (id, name, conn ? pct : null, conn);
            }
            foreach (var g in groups.Values) result.Add(new DeviceReading(g.id, g.name, g.pct, g.conn));
        }
        return result;
    }

    private static readonly Regex Suffix = new(@"\s+(Hands-?Free(\s+AG)?(\s+Audio)?|Stereo|Avrcp\s+Transport|A2DP.*|HFP.*)$", RegexOptions.IgnoreCase);

    /// <summary>Прибирає службові суфікси Bluetooth-профілів («… Hands-Free AG Audio»), щоб це був один пристрій.</summary>
    public static string? CleanName(string? n)
    {
        if (string.IsNullOrWhiteSpace(n)) return null;
        n = n.Trim();
        for (var i = 0; i < 3; i++) n = Suffix.Replace(n, "").Trim();
        return n.Length == 0 ? null : n;
    }

    private static string? Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

public static class IconGuesser
{
    public static readonly string[] Choices = { "🎧", "🎵", "🖱️", "⌨️", "🎮", "📱", "⌚", "🔊", "💻", "📷", "🔋" };

    public static string Guess(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("airpods") || n.Contains("buds") || n.Contains("wf-") || n.Contains("earbud")) return "🎧";
        if (n.Contains("wh-") || n.Contains("headphone") || n.Contains("headset") || n.Contains("навуш") || n.Contains("sony")) return "🎧";
        if (n.Contains("mouse") || n.Contains("миш") || n.Contains("mx ") || n.Contains("g502") || n.Contains("g pro")) return "🖱️";
        if (n.Contains("keyboard") || n.Contains("клав")) return "⌨️";
        if (n.Contains("controller") || n.Contains("gamepad") || n.Contains("dualsense") || n.Contains("xbox") || n.Contains("джойст")) return "🎮";
        if (n.Contains("watch") || n.Contains("годин")) return "⌚";
        if (n.Contains("speaker") || n.Contains("колонк")) return "🔊";
        if (n.Contains("iphone") || n.Contains("phone") || n.Contains("телефон")) return "📱";
        return "🔋";
    }
}
