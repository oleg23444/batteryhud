using System.Windows;
using System.Windows.Media;

namespace BatteryHud.App;

/// <summary>Кольори самого вікна налаштувань. Кисті лежать у ресурсах програми, тож усе перемикається на льоту.</summary>
public static class AppTheme
{
    // Порядок: Bg, Side, Card, Line, Text, Muted, Words, Accent, AccentBg, Hover, TipBg, TipLine, Track, Input, InputLine, SwitchOn
    private static readonly string[] Keys =
        { "Bg", "Side", "Card", "Line", "Text", "Muted", "Words", "Accent", "AccentBg", "Hover", "TipBg", "TipLine", "Track", "Input", "InputLine", "SwitchOn" };

    private static readonly Dictionary<string, (bool Dark, string[] Colors)> Themes = new()
    {
        ["night"] = (true, new[] { "#12141C", "#0D0F15", "#191C27", "#262A38", "#ECEEF5", "#8E94A6", "#B8BDD0", "#4FF0A8", "#17282A", "#4A5068", "#1A1D29", "#3A3F55", "#383D4E", "#10121A", "#343A4E", "#2BDBBB" }),
        ["light"] = (false, new[] { "#F3F5FA", "#E6E9F2", "#FFFFFF", "#D8DCE8", "#1C2030", "#646B80", "#4A5068", "#0E9F6E", "#E3F6EE", "#9AA3BD", "#FFFFFF", "#C5CBDB", "#C3C9DA", "#FFFFFF", "#C5CBDB", "#12B76A" }),
        ["ocean"] = (true, new[] { "#0B1722", "#07111A", "#112334", "#1C3650", "#E6F1FA", "#7F9BB3", "#AFC6DA", "#3DD6F5", "#0F2D3B", "#3F6A8C", "#0F2030", "#2B4B68", "#2A4660", "#0A1520", "#26425C", "#19B8D8" }),
        ["amethyst"] = (true, new[] { "#17131F", "#110E18", "#211B2E", "#322A45", "#F0EBFA", "#9A90B3", "#C3BAD8", "#B48CFF", "#2A2040", "#6A5C8E", "#1D1729", "#3F3459", "#3E3556", "#130F1B", "#3B3252", "#9B6BFF" }),
    };

    public static bool IsDark(string id) => !Themes.TryGetValue(id, out var t) || t.Dark;

    public static string Color(string id, string key)
    {
        var t = Themes.TryGetValue(id, out var x) ? x : Themes["night"];
        return t.Colors[Array.IndexOf(Keys, key)];
    }

    /// <summary>Підміняє кисті в ресурсах: усе, що на них посилається (DynamicResource), перефарбується саме.</summary>
    public static void Apply(string id)
    {
        if (!Themes.TryGetValue(id, out var t)) t = Themes["night"];
        var r = Application.Current.Resources;
        for (var i = 0; i < Keys.Length; i++)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(t.Colors[i]));
            b.Freeze();
            r[Keys[i]] = b;
        }
    }

    public static SolidColorBrush Brush(string key) => (SolidColorBrush)Application.Current.Resources[key];
}
