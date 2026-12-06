using System.Text.Json;

namespace BatteryHud.Core;

public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

public sealed class DeviceSetting
{
    public string? CustomName { get; set; }
    public string? CustomIcon { get; set; }
    public bool Hidden { get; set; }
    public int? LastPercent { get; set; }
    public DateTime LastSeen { get; set; }
}

public sealed class AppConfig
{
    public bool OverlayVisible { get; set; } = true;
    public Corner Corner { get; set; } = Corner.BottomRight;
    public double? CustomX { get; set; }
    public double? CustomY { get; set; }
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 0.75;
    public bool ClickThrough { get; set; } = true;
    public bool ShowDisconnected { get; set; } = true;
    public int LowPercent { get; set; } = 20;
    public int IntervalSeconds { get; set; } = 60;
    public bool Autostart { get; set; } = true;
    public Dictionary<string, DeviceSetting> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public void Normalize()
    {
        Scale = Math.Clamp(double.IsFinite(Scale) ? Scale : 1.0, 0.6, 2.5);
        Opacity = Math.Clamp(double.IsFinite(Opacity) ? Opacity : 0.75, 0.2, 1.0);
        LowPercent = Math.Clamp(LowPercent, 1, 99);
        IntervalSeconds = Math.Clamp(IntervalSeconds, 10, 3600);
        Devices = new Dictionary<string, DeviceSetting>(Devices ?? new(), StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class ConfigStore
{
    private readonly string _path;
    public ConfigStore(string path) => _path = path;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryHud", "config.json");

    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public AppConfig Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(_path)) ?? new AppConfig();
                c.Normalize();
                return c;
            }
        }
        catch { /* пошкоджений файл — стартуємо з типових налаштувань */ }
        var d = new AppConfig();
        d.Normalize();
        return d;
    }

    public void Save(AppConfig c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(c, Opts));
        File.Move(tmp, _path, overwrite: true);
    }
}
