using System.Text.RegularExpressions;

namespace BatteryHud.Core;

/// <summary>Один пристрій, як його повернув сканер.</summary>
public sealed record DeviceReading(string Id, string Name, int? Percent, bool Connected, bool Charging = false);

/// <summary>Вузол пристрою Windows (в одного Bluetooth-пристрою їх багато).</summary>
public sealed record PnpNode(string Id, string Name, int? Battery, bool? Connected);

public static class PnpMerger
{
    private static readonly Regex Mac = new(@"(?:DEV_|&0&|_)([0-9A-F]{12})(?=_C[0-9A-F]{8}|\\|$)", RegexOptions.IgnoreCase);
    private static readonly Regex Suffix = new(@"\s+(Hands-?Free(\s+AG)?(\s+Audio)?|Stereo|Avrcp\s+Transport|A2DP.*|HFP.*)$", RegexOptions.IgnoreCase);

    public static string? Address(string id) => Mac.Match(id) is { Success: true } m ? m.Groups[1].Value.ToUpperInvariant() : null;

    public static string CleanName(string name)
    {
        var n = name.Trim().Replace(" - Find My", "");
        for (var i = 0; i < 3; i++) n = Suffix.Replace(n, "").Trim();
        return n;
    }

    /// <summary>Пристроєм вважаємо те, де хоч один вузол віддає заряд. «Підключено» беремо з головного вузла DEV_.</summary>
    public static List<DeviceReading> Merge(IReadOnlyList<PnpNode> nodes)
    {
        var result = new List<DeviceReading>();
        var groups = nodes.GroupBy(n => Address(n.Id) ?? CleanName(n.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var g in groups)
        {
            var withBattery = g.Where(n => n.Battery is >= 0 and <= 100).ToList();
            if (withBattery.Count == 0) continue;
            var main = g.FirstOrDefault(n => n.Id.Contains(@"\DEV_", StringComparison.OrdinalIgnoreCase));
            var connected = main?.Connected
                ?? (g.Any(n => n.Connected == true) || g.All(n => n.Connected is null));
            var name = CleanName(main?.Name is { Length: > 0 } m ? m : withBattery[0].Name);
            if (name.Length == 0) continue;
            result.Add(new DeviceReading(g.Key, name, connected ? withBattery[0].Battery : null, connected));
        }
        return result;
    }
}

public static class Undetected
{
    private static readonly string[] Human = { "mouse", "keyboard", "controller", "gamepad", "миш", "клав", "headset", "headphone", "earbud", "buds", "speaker" };

    /// <summary>Пристрої, які Windows бачить, але заряду не віддає: для звіту «мого пристрою немає». Без адрес і серійників.</summary>
    public static List<string> Find(IReadOnlyList<PnpNode> nodes, IReadOnlyList<DeviceReading> shown)
    {
        var result = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in nodes.GroupBy(n => PnpMerger.Address(n.Id) ?? PnpMerger.CleanName(n.Name), StringComparer.OrdinalIgnoreCase))
        {
            if (g.Any(n => n.Battery is >= 0 and <= 100)) continue;
            foreach (var n in g)
            {
                var bluetooth = n.Id.StartsWith(@"BTHENUM\DEV_", StringComparison.OrdinalIgnoreCase) || n.Id.StartsWith(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase);
                var name = PnpMerger.CleanName(n.Name);
                var hid = n.Id.StartsWith(@"HID\", StringComparison.OrdinalIgnoreCase) && Human.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
                if (name.Length == 0 || !(bluetooth || hid)) continue;
                if (shown.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                result.Add($"{Feedback.Redact(name)} · {Feedback.DeviceClass(n.Id)} · {(n.Connected switch { true => "підключено", false => "не підключено", _ => "стан невідомий" })}");
            }
        }
        return result.Take(30).ToList();
    }
}

public static class DeviceIcons
{
    public static readonly string[] Kinds = { "mouse", "headphones", "earbuds", "laptop", "keyboard", "gamepad", "phone", "watch", "speaker", "battery" };

    public static string Guess(string name)
    {
        var n = name.ToLowerInvariant();
        bool Has(params string[] words) => words.Any(n.Contains);
        if (Has("airpods", "buds", "wf-", "earbud")) return "earbuds";
        if (Has("wh-", "headphone", "headset", "навуш", "sony")) return "headphones";
        if (Has("mouse", "миш", "attack shark", "mx ", "g502", "g pro")) return "mouse";
        if (Has("keyboard", "клав")) return "keyboard";
        if (Has("ноутбук", "laptop")) return "laptop";
        if (Has("controller", "gamepad", "dualsense", "xbox", "джойст", "геймпад")) return "gamepad";
        if (Has("watch", "годин")) return "watch";
        if (Has("speaker", "колонк")) return "speaker";
        if (Has("phone", "телефон")) return "phone";
        return "battery";
    }

    public static string? FromOldEmoji(string? icon) => icon switch
    {
        "🎧" or "🎵" => "headphones",
        "🖱️" => "mouse",
        "⌨️" => "keyboard",
        "🎮" => "gamepad",
        "📱" => "phone",
        "⌚" => "watch",
        "🔊" => "speaker",
        "💻" => "laptop",
        "🔋" => "battery",
        _ => icon
    };
}

public enum Level { Unknown, Low, Mid, Good }

public sealed record DeviceView(string Key, string Title, string Icon, int? Percent, bool Connected, bool Charging, Level Level, bool Dim = false)
{
    public string Text(bool sign) => Percent is int p ? p + (sign ? "%" : "") : "—";
}

public static class DeviceViews
{
    /// <summary>Об'єднує свіжі дані з налаштуваннями; запам'ятовує останній заряд і порядок нових пристроїв.</summary>
    public static List<DeviceView> Build(AppConfig cfg, IReadOnlyList<DeviceReading> readings, DateTime now)
    {
        var live = new Dictionary<string, DeviceReading>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in readings)
        {
            live[r.Name] = r;
            if (!cfg.Devices.TryGetValue(r.Name, out var s))
                cfg.Devices[r.Name] = s = new DeviceSetting { Order = cfg.Devices.Count == 0 ? 1 : cfg.Devices.Values.Max(d => d.Order) + 1 };
            if (r.Connected) { s.LastSeen = now; if (r.Percent is int p) s.LastPercent = p; }
        }

        var list = new List<DeviceView>();
        foreach (var (key, s) in cfg.Devices.OrderBy(d => d.Value.Order).ThenBy(d => d.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            if (s.Hidden) continue;
            var on = live.TryGetValue(key, out var r) && r.Connected;
            if (!on && !cfg.ShowDisconnected) continue;
            var pct = on ? r!.Percent ?? s.LastPercent : s.LastPercent;
            var level = !on || pct is not int v ? Level.Unknown
                : v <= cfg.LowPercent ? Level.Low : v <= cfg.MidPercent ? Level.Mid : Level.Good;
            list.Add(new DeviceView(key,
                string.IsNullOrWhiteSpace(s.CustomName) ? key : s.CustomName!,
                string.IsNullOrWhiteSpace(s.CustomIcon) ? DeviceIcons.Guess(key) : s.CustomIcon!,
                pct, on, on && r!.Charging, level, !on && cfg.DimDisconnected));
        }
        return list;
    }
}

/// <summary>Попереджає про низький заряд один раз, поки пристрій не зарядять.</summary>
public sealed class LowNotifier
{
    private readonly HashSet<string> _told = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _full = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Заряджається й дійшов до потрібного рівня — один раз, поки не відключать від мережі.</summary>
    public List<DeviceView> CheckFull(IEnumerable<DeviceView> views, int at)
    {
        var result = new List<DeviceView>();
        foreach (var v in views)
        {
            if (!v.Charging) _full.Remove(v.Key);
            else if (v.Percent >= at && _full.Add(v.Key)) result.Add(v);
        }
        return result;
    }

    public List<DeviceView> Check(IEnumerable<DeviceView> views, int low)
    {
        var result = new List<DeviceView>();
        foreach (var v in views)
        {
            if (!v.Connected || v.Percent is not int p) continue;
            if (v.Charging || p > low + 5) _told.Remove(v.Key);
            else if (p <= low && _told.Add(v.Key)) result.Add(v);
        }
        return result;
    }
}
