namespace BatteryHud.Core;

public enum Level { Unknown, Low, Mid, Good }

public sealed record DeviceView(string Key, string Title, string Icon, int? Percent, bool Connected, Level Level)
{
    public string PercentText => Percent is int p ? p + "%" : "—";
}

public static class OverlayModel
{
    public static Level LevelOf(int? percent, int low) =>
        percent is not int p ? Level.Unknown : p <= low ? Level.Low : p <= 50 ? Level.Mid : Level.Good;

    /// <summary>Об'єднує свіжі дані з налаштуваннями; оновлює «останній відомий заряд» у config.Devices.</summary>
    public static List<DeviceView> Build(AppConfig cfg, IReadOnlyList<DeviceReading> readings, DateTime now)
    {
        var live = new Dictionary<string, DeviceReading>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in readings) live[r.Name] = r;

        foreach (var r in readings)
        {
            if (!cfg.Devices.TryGetValue(r.Name, out var s)) cfg.Devices[r.Name] = s = new DeviceSetting();
            if (r.Connected) { s.LastSeen = now; if (r.Percent is int p) s.LastPercent = p; }
        }

        var list = new List<DeviceView>();
        foreach (var (key, s) in cfg.Devices)
        {
            if (s.Hidden) continue;
            var isLive = live.TryGetValue(key, out var r) && r.Connected;
            if (!isLive && !cfg.ShowDisconnected) continue;
            int? pct = isLive ? (r!.Percent ?? s.LastPercent) : s.LastPercent;
            var title = string.IsNullOrWhiteSpace(s.CustomName) ? key : s.CustomName!;
            var icon = string.IsNullOrWhiteSpace(s.CustomIcon) ? IconGuesser.Guess(key) : s.CustomIcon!;
            list.Add(new DeviceView(key, title, icon, pct, isLive, LevelOf(isLive ? pct : null, cfg.LowPercent)));
        }
        return list.OrderByDescending(v => v.Connected).ThenBy(v => v.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
