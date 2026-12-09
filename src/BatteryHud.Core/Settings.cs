using System.Text.Json;
using System.Text.Json.Nodes;

namespace BatteryHud.Core;

public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

public static class Styles
{
    public static readonly (string Id, string Title)[] All =
    {
        ("mini", "Міні"), ("card", "Картка"), ("rings", "Кільця"), ("pill", "Пігулка"), ("cells", "Батарейки"),
        ("text", "Напис без фону"), ("aqua", "Акваріум"), ("tiles", "Плитки"), ("panel", "Велика панель")
    };

    public static readonly (string Id, string Title)[] Themes =
    {
        ("dark", "Темна"), ("light", "Світла"), ("neon", "Неон"), ("sunset", "Захід сонця")
    };

    /// <summary>Вигляд самої програми (вікно налаштувань).</summary>
    public static readonly (string Id, string Title)[] AppThemes =
    {
        ("night", "Ніч"), ("light", "День"), ("ocean", "Океан"), ("amethyst", "Аметист")
    };
}

/// <summary>Вигляд однієї поверхні: плашки поверх вікон або віджета на робочому столі.</summary>
public sealed class Surface
{
    public bool Enabled { get; set; } = true;
    public string Style { get; set; } = "mini";
    public string Theme { get; set; } = "dark";
    public double Scale { get; set; } = 1;
    public double Opacity { get; set; } = 1;
    public double Background { get; set; } = 1;
    public double IconScale { get; set; } = 1;
    public double NameScale { get; set; } = 1;
    public double PercentScale { get; set; } = 1;
    public double Spacing { get; set; } = 1;
    public double Rounding { get; set; } = 1;
    public bool ShowIcons { get; set; } = true;
    public bool ShowNames { get; set; }
    public bool ShowPercent { get; set; } = true;
    public bool ShowSign { get; set; } = true;
    public bool ShowBars { get; set; } = true;
    public bool Vertical { get; set; }
    public int Columns { get; set; } = 2;
    public Corner Corner { get; set; } = Corner.BottomRight;
    public double? X { get; set; }
    public double? Y { get; set; }
    public bool ClickThrough { get; set; }
    public bool Locked { get; set; }

    public Surface Clone() => (Surface)MemberwiseClone();

    /// <summary>Вибір стилю ставить типові «що показувати» для нього; далі все можна змінити.</summary>
    public void UseStyle(string style)
    {
        Style = style;
        ShowIcons = ShowPercent = ShowBars = true;
        ShowNames = style is "card" or "text" or "aqua" or "tiles" or "panel";
        Vertical = style is "card" or "cells" or "text";
    }

    internal void Normalize()
    {
        if (!Styles.All.Any(s => s.Id == Style)) UseStyle("mini");
        if (!Styles.Themes.Any(t => t.Id == Theme)) Theme = "dark";
        Scale = Fit(Scale, 0.5, 3, 1);
        Opacity = Fit(Opacity, 0.15, 1, 1);
        Background = Fit(Background, 0, 1, 1);
        IconScale = Fit(IconScale, 0.5, 2.5, 1);
        NameScale = Fit(NameScale, 0.5, 2.5, 1);
        PercentScale = Fit(PercentScale, 0.5, 2.5, 1);
        Spacing = Fit(Spacing, 0, 3, 1);
        Rounding = Fit(Rounding, 0, 2, 1);
        Columns = Math.Clamp(Columns, 1, 6);
    }

    internal static double Fit(double v, double min, double max, double fallback) =>
        double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
}

public sealed class DeviceSetting
{
    public string? CustomName { get; set; }
    /// <summary>Назва значка (mouse, headphones…) або власний емодзі.</summary>
    public string? CustomIcon { get; set; }
    public bool Hidden { get; set; }
    public int Order { get; set; }
    public int? LastPercent { get; set; }
    public DateTime LastSeen { get; set; }
}

public sealed class AppConfig
{
    /// <summary>Копія для підказок «як буде»: поверхні й пристрої спільні, міняються лише прості поля.</summary>
    public AppConfig Shallow() => (AppConfig)MemberwiseClone();

    public int Version { get; set; } = 3;
    public Surface Overlay { get; set; } = new();
    public Surface Widget { get; set; } = DefaultWidget();
    public bool ShowDisconnected { get; set; } = true;
    /// <summary>Відключені пристрої сірі (так) чи виглядають як звичайні, з останнім зарядом (ні).</summary>
    public bool DimDisconnected { get; set; } = true;
    public int LowPercent { get; set; } = 20;
    public int MidPercent { get; set; } = 50;
    public string? ColorGood { get; set; }
    public string? ColorMid { get; set; }
    public string? ColorLow { get; set; }
    public bool Animations { get; set; } = true;
    public bool PauseAnimationsOnBattery { get; set; } = true;
    public bool Notify { get; set; } = true;
    public bool NotifyFull { get; set; }
    public int FullPercent { get; set; } = 80;
    public bool HideInFullscreen { get; set; }
    public bool Hotkey { get; set; } = true;
    public bool AirPods { get; set; } = true;
    /// <summary>Вигляд самої програми (вікна налаштувань): night, light, ocean, amethyst.</summary>
    public string AppTheme { get; set; } = "night";
    public int IntervalSeconds { get; set; } = 60;
    public bool Autostart { get; set; } = true;
    /// <summary>Раз на добу дивитись на GitHub, чи є нова версія, і сповіщати про неї.</summary>
    public bool CheckUpdates { get; set; } = true;
    public Dictionary<string, DeviceSetting> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static Surface DefaultWidget()
    {
        var s = new Surface { Corner = Corner.TopRight };
        s.UseStyle("aqua");
        return s;
    }

    public void Normalize()
    {
        Overlay ??= new Surface();
        Widget ??= DefaultWidget();
        Overlay.Normalize();
        Widget.Normalize();
        if (!Styles.AppThemes.Any(t => t.Id == AppTheme)) AppTheme = "night";
        LowPercent = Math.Clamp(LowPercent, 1, 90);
        MidPercent = Math.Clamp(MidPercent, LowPercent, 99);
        IntervalSeconds = Math.Clamp(IntervalSeconds, 10, 3600);
        FullPercent = Math.Clamp(FullPercent, 50, 100);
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
        AppConfig? c = null;
        try
        {
            if (File.Exists(_path) && JsonNode.Parse(File.ReadAllText(_path)) is JsonObject o)
            {
                c = o.ContainsKey("Version") ? o.Deserialize<AppConfig>() : FromVersion1(o);
            }
        }
        catch
        {
            // Пошкоджений файл не стираємо мовчки: лишаємо копію, а програма стартує з типовими налаштуваннями.
            try { File.Copy(_path, _path + ".broken", overwrite: true); } catch { }
        }
        c ??= new AppConfig();
        if (c.Version < 3)
        {
            c.Overlay ??= new Surface();
            c.Overlay.ClickThrough = false;   // з 1.1 плашку перетягують і закріплюють кнопкою на ній самій
            c.Version = 3;
        }
        c.Normalize();
        return c;
    }

    /// <summary>Налаштування 0.1.x: переносимо пристрої, положення й загальні перемикачі.</summary>
    private static AppConfig FromVersion1(JsonObject o)
    {
        var c = new AppConfig { Version = 2 };
        T? Get<T>(string key) => o[key] is { } n ? n.Deserialize<T>() : default;
        c.Overlay.Enabled = Get<bool?>("OverlayVisible") ?? true;
        c.Overlay.Corner = (Corner)(Get<int?>("Corner") ?? (int)Corner.BottomRight);
        c.Overlay.X = Get<double?>("CustomX");
        c.Overlay.Y = Get<double?>("CustomY");
        c.ShowDisconnected = Get<bool?>("ShowDisconnected") ?? true;
        c.LowPercent = Get<int?>("LowPercent") ?? 20;
        c.IntervalSeconds = Get<int?>("IntervalSeconds") ?? 60;
        c.Autostart = Get<bool?>("Autostart") ?? true;
        c.Devices = Get<Dictionary<string, DeviceSetting>>("Devices") ?? new();
        foreach (var d in c.Devices.Values) d.CustomIcon = DeviceIcons.FromOldEmoji(d.CustomIcon);
        return c;
    }

    public void Save(AppConfig c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(c, Opts));
        File.Move(tmp, _path, overwrite: true);
    }
}
