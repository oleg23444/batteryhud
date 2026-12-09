using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using BatteryHud.Core;
using Path = System.Windows.Shapes.Path;

namespace BatteryHud.App;

public sealed record Palette(Brush Background, Color Fg, Color Muted, Color Line, Color Track, Color Tile,
    Color Good, Color Good2, Color Mid, Color Mid2, Color Low, Color Low2, bool Glow)
{
    public static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

    private static Brush Gradient(params string[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.6, 1) };
        for (var i = 0; i < stops.Length; i++) g.GradientStops.Add(new GradientStop(Hex(stops[i]), (double)i / (stops.Length - 1)));
        return g;
    }

    private static Palette Make(Brush bg, string fg, string muted, string line, string track, string tile,
        string g, string g2, string m, string m2, string l, string l2, bool glow = false) =>
        new(bg, Hex(fg), Hex(muted), Hex(line), Hex(track), Hex(tile), Hex(g), Hex(g2), Hex(m), Hex(m2), Hex(l), Hex(l2), glow);

    public static Palette For(string theme, AppConfig cfg)
    {
        var p = theme switch
        {
            "light" => Make(Gradient("#F7FFFFFF", "#F7EEF1F8"), "#161A26", "#6D7488", "#18141E3C", "#1A141E3C", "#0C141E3C",
                "#12B76A", "#0EA5B7", "#F59E0B", "#F97316", "#F04461", "#D92045"),
            "neon" => Make(Gradient("#F2140828", "#F5050612"), "#FFFFFF", "#A99BD0", "#59B478FF", "#2AA078FF", "#1AA06EFF",
                "#2DFFD5", "#7A6BFF", "#FFE14D", "#FF4FD8", "#FF4F87", "#FF2BD0", glow: true),
            "sunset" => Make(Gradient("#F25E3278", "#F2BE4860", "#F2E87E54"), "#FFFFFF", "#FFD9D6", "#33FFFFFF", "#38FFFFFF", "#21FFFFFF",
                "#C6FFB0", "#4FD8B0", "#FFF08A", "#FFB82E", "#FFFFFF", "#FFB0C0"),
            _ => Make(Gradient("#F0222532", "#F00F1017"), "#FFFFFF", "#9AA1B5", "#17FFFFFF", "#1CFFFFFF", "#0EFFFFFF",
                "#4FF0A8", "#19C6D8", "#FFD166", "#FF9F45", "#FF6B7D", "#FF3D54")
        };
        // Власні кольори рівнів, якщо користувач їх задав.
        if (Custom(cfg.ColorGood) is { } cg) p = p with { Good = cg, Good2 = cg };
        if (Custom(cfg.ColorMid) is { } cm) p = p with { Mid = cm, Mid2 = cm };
        if (Custom(cfg.ColorLow) is { } cl) p = p with { Low = cl, Low2 = cl };
        return p;
    }

    private static Color? Custom(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        try { return Hex(s); } catch (FormatException) { return null; }
    }

    public (Color Main, Color Second) Of(Level l) => l switch
    {
        Level.Good => (Good, Good2),
        Level.Mid => (Mid, Mid2),
        Level.Low => (Low, Low2),
        _ => (Muted, Muted)
    };
}

public static class Icons
{
    private static readonly Dictionary<string, string> Data = new()
    {
        ["mouse"] = "M12,3 A6,6 0 0 1 18,9 V15 A6,6 0 0 1 6,15 V9 A6,6 0 0 1 12,3 Z M12,7 V11",
        ["headphones"] = "M4,15 V12 A8,8 0 0 1 20,12 V15 M3,16 A2,2 0 0 1 7,16 V18 A2,2 0 0 1 3,18 Z M17,16 A2,2 0 0 1 21,16 V18 A2,2 0 0 1 17,18 Z",
        ["earbuds"] = "M9,11 H8 A3.5,3.5 0 1 1 11.5,7.5 V20 M15,11 H16 A3.5,3.5 0 1 0 12.5,7.5",
        ["laptop"] = "M5,5 H19 V15 H5 Z M3,19 H21",
        ["keyboard"] = "M3,7 H21 V17 H3 Z M7,10.5 H7.2 M12,10.5 H12.2 M17,10.5 H17.2 M8,14 H16",
        ["gamepad"] = "M7,7 H17 C20,7 22,18 19,18 C17,18 16,15 14,15 H10 C8,15 7,18 5,18 C2,18 4,7 7,7 Z M8,10 V13 M6.5,11.5 H9.5",
        ["phone"] = "M7,3 H17 V21 H7 Z M11,18 H13",
        ["watch"] = "M7,7 H17 V17 H7 Z M9,7 L10,3 H14 L15,7 M9,17 L10,21 H14 L15,17",
        ["speaker"] = "M6,3 H18 V21 H6 Z M9,14 A3,3 0 1 0 15,14 A3,3 0 1 0 9,14 M12,7 H12.2",
        ["battery"] = "M3,8 H19 V16 H3 Z M21,11 V13 M6.5,11 V13"
    };

    /// <summary>Лінійний значок; якщо це не назва значка, а власний емодзі — показуємо текст.</summary>
    public static FrameworkElement Make(string icon, double size, Brush brush)
    {
        if (!Data.TryGetValue(icon, out var data))
            return new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = size * 0.85, Foreground = brush, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var path = new Path { Data = Geometry.Parse(data), Stroke = brush, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }
}

/// <summary>Малює список пристроїв у вибраному стилі. Один код і для плашки, і для віджета.</summary>
public sealed class Renderer
{
    private static readonly FontFamily Font = new("Segoe UI Variable Display, Segoe UI");
    private readonly Surface _s;
    private readonly Palette _p;
    private readonly bool _animate;

    private Renderer(Surface s, Palette p, bool animate) { _s = s; _p = p; _animate = animate; }

    public static FrameworkElement Build(Surface s, AppConfig cfg, IReadOnlyList<DeviceView> views, bool animate, bool searching = false)
    {
        var r = new Renderer(s, Palette.For(s.Theme, cfg), animate);
        const string wait = "Шукаю пристрої… деякі з’являться за мить";
        FrameworkElement root = views.Count == 0 ? r.Box(r.Label(searching ? wait : "Пристроїв не знайдено", 12, r._p.Muted), 12, 10) : r.Style(views);
        if (searching && views.Count > 0)   // уже відомі показуємо одразу, решту ще шукаємо
        {
            var note = r.Label(wait, 10.5, r._p.Muted);
            note.Margin = new Thickness(4, 3, 4, 0);
            note.HorizontalAlignment = HorizontalAlignment.Right;
            root = new StackPanel { Children = { root, note } };
        }
        root.LayoutTransform = new ScaleTransform(s.Scale, s.Scale);
        TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
        return root;
    }

    private FrameworkElement Style(IReadOnlyList<DeviceView> v) => _s.Style switch
    {
        "card" => Box(Stack(v.Select(CardRow), 2), 8, 20),
        "rings" => Box(Stack(v.Select(RingItem), 6), 10, 32),
        "pill" => Box(Stack(v.Select(PillItem), 4), 8, 24),
        "cells" => Box(Stack(v.Select(CellRow), 8), 12, 16),
        "text" => Stack(v.Select(TextRow), 5),
        "aqua" => Box(Stack(v.Select(Tank), 10), 12, 28),
        "tiles" => Box(Tiles(v), 6, 26),
        "panel" => Box(Panel(v), 18, 28),
        _ => Stack(v.Select(MiniItem), 4)
    };

    // ───── цеглинки ─────

    private static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(c.A * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);
    private static Brush Gradient((Color Main, Color Second) c, bool horizontal) =>
        new LinearGradientBrush(horizontal ? c.Second : c.Main, horizontal ? c.Main : c.Second, horizontal ? 0 : 90);

    private CornerRadius Radius(double r) => new(r * _s.Rounding);

    private Border Box(UIElement child, double padding, double radius)
    {
        var bg = _p.Background.Clone();
        bg.Opacity = _s.Background;
        // Фон окремим шаром під вмістом, щоб тінь не розмивала текст.
        var back = new Border { Background = bg, CornerRadius = Radius(radius), BorderThickness = new Thickness(1), BorderBrush = Solid(Alpha(_p.Line, _s.Background)) };
        if (_p.Glow && _s.Background > 0) back.Effect = new DropShadowEffect { Color = _p.Good2, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.55 };
        var grid = new Grid();
        grid.Children.Add(back);
        grid.Children.Add(new Border { Padding = new Thickness(padding), Child = child });
        return new Border { Padding = new Thickness(_p.Glow ? 12 : 0), Child = grid };
    }

    private StackPanel Stack(IEnumerable<FrameworkElement> items, double gap)
    {
        var panel = new StackPanel { Orientation = _s.Vertical ? Orientation.Vertical : Orientation.Horizontal };
        var half = gap * _s.Spacing / 2;
        foreach (var item in items)
        {
            item.Margin = _s.Vertical ? new Thickness(0, half, 0, half) : new Thickness(half, 0, half, 0);
            panel.Children.Add(item);
        }
        return panel;
    }

    private TextBlock Label(string text, double size, Color color, bool bold = false) => new()
    {
        Text = text, FontFamily = Font, FontSize = size, Foreground = Solid(color),
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
    };

    private TextBlock Name(DeviceView v, double size, Color color) => Label(v.Title, size * _s.NameScale, color);
    private TextBlock Percent(DeviceView v, double size, Color color) => Label(v.Text(_s.ShowSign), size * _s.PercentScale, color, bold: true);

    private FrameworkElement Icon(DeviceView v, double size, Color color)
    {
        var e = Icons.Make(v.Icon, size * _s.IconScale, Solid(color));
        e.VerticalAlignment = VerticalAlignment.Center;
        e.HorizontalAlignment = HorizontalAlignment.Center;
        if (_animate && v.Level == Level.Low)
        {
            var pulse = new DoubleAnimation(1, 0.3, TimeSpan.FromSeconds(0.7)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(pulse, 10);
            e.BeginAnimation(UIElement.OpacityProperty, pulse);
        }
        return e;
    }

    private static FrameworkElement Bolt(Color color) => new Path
    {
        Data = Geometry.Parse("M7,0 L2,7 H5 L4,12 L10,4 H7 Z"), Fill = Solid(color), Width = 10, Height = 12,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0)
    };

    private static StackPanel Line(params FrameworkElement?[] parts)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var part in parts) if (part is not null) line.Children.Add(part);
        return line;
    }

    private static T Left<T>(T e, double m) where T : FrameworkElement { e.Margin = new Thickness(m, 0, 0, 0); return e; }

    private FrameworkElement Bar(DeviceView v, double width, double height)
    {
        var frac = Math.Clamp((v.Percent ?? 0) / 100.0, 0, 1);
        var grid = new Grid { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left };
        grid.Children.Add(new Border { Background = Solid(_p.Track), CornerRadius = new CornerRadius(height / 2) });
        grid.Children.Add(new Border { Width = width * frac, HorizontalAlignment = HorizontalAlignment.Left, Background = Gradient(_p.Of(v.Level), true), CornerRadius = new CornerRadius(height / 2) });
        return grid;
    }

    private FrameworkElement Ring(DeviceView v, double size, double thick, FrameworkElement? inner)
    {
        var grid = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        if (_s.ShowBars)
        {
            grid.Children.Add(new Ellipse { Stroke = Solid(_p.Track), StrokeThickness = thick });
            var frac = Math.Clamp((v.Percent ?? 0) / 100.0, 0, 0.9999);
            if (frac > 0)
            {
                var r = (size - thick) / 2;
                var a = frac * 2 * Math.PI;
                var figure = new PathFigure { StartPoint = new Point(size / 2, size / 2 - r) };
                figure.Segments.Add(new ArcSegment(new Point(size / 2 + r * Math.Sin(a), size / 2 - r * Math.Cos(a)), new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true));
                grid.Children.Add(new Path { Data = new PathGeometry(new[] { figure }), Stroke = Gradient(_p.Of(v.Level), false), StrokeThickness = thick, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
        }
        if (inner is not null)
        {
            inner.HorizontalAlignment = HorizontalAlignment.Center;
            inner.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(inner);
        }
        return grid;
    }

    private static FrameworkElement Dim(FrameworkElement e, DeviceView v) { e.Opacity = v.Dim ? 0.5 : 1; return e; }

    // ───── стилі ─────

    // Міні — той самий вигляд, що й індикатор батареї сервера на сайтах.
    private FrameworkElement MiniItem(DeviceView v)
    {
        var bg = v.Level == Level.Low && !v.Charging ? Color.FromArgb(0xE6, 200, 30, 30)
            : v.Level == Level.Mid && !v.Charging ? Color.FromArgb(0xA6, 200, 130, 0)
            : Color.FromArgb(0x8C, 0, 0, 0);
        var line = Line(
            _s.ShowIcons ? Icon(v, 13, Colors.White) : null,
            _s.ShowNames ? Left(Name(v, 11, Colors.White), 4) : null,
            _s.ShowPercent ? Left(Percent(v, 11, Colors.White), 4) : null,
            v.Charging ? Bolt(Colors.White) : null);
        return Dim(new Border { Background = Solid(Alpha(bg, _s.Background)), CornerRadius = Radius(9), Padding = new Thickness(7, 3, 7, 3), Child = line, HorizontalAlignment = HorizontalAlignment.Right }, v);
    }

    private FrameworkElement CardRow(DeviceView v)
    {
        var color = _p.Of(v.Level).Main;
        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MinWidth = _s.ShowNames || _s.ShowBars ? 140 : 0, Margin = new Thickness(10, 0, 0, 0) };
        if (_s.ShowNames)
        {
            var name = Line(Name(v, 13, _p.Fg), v.Charging ? Bolt(color) : null);
            name.HorizontalAlignment = HorizontalAlignment.Left;
            mid.Children.Add(name);
        }
        if (_s.ShowBars) { var bar = Bar(v, 140, 5); bar.Margin = new Thickness(0, 5, 0, 0); mid.Children.Add(bar); }

        var row = new DockPanel();
        if (_s.ShowIcons)
        {
            var tile = new Border { Width = 38 * Math.Max(1, _s.IconScale), Height = 38 * Math.Max(1, _s.IconScale), CornerRadius = Radius(12), Background = Solid(Alpha(color, 0.16)), Child = Icon(v, 20, color) };
            DockPanel.SetDock(tile, Dock.Left);
            row.Children.Add(tile);
        }
        if (_s.ShowPercent)
        {
            var pct = Percent(v, 18, _p.Fg);
            pct.MinWidth = 48;
            pct.TextAlignment = TextAlignment.Right;
            pct.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(pct, Dock.Right);
            row.Children.Add(pct);
        }
        row.Children.Add(mid);
        var background = v.Level == Level.Low ? Alpha(_p.Low, 0.13) : Colors.Transparent;
        return Dim(new Border { Padding = new Thickness(8), CornerRadius = Radius(13), Background = Solid(background), Child = row }, v);
    }

    private FrameworkElement RingItem(DeviceView v)
    {
        var item = new StackPanel { MinWidth = 62 };
        item.Children.Add(Ring(v, 52 * Math.Max(1, _s.IconScale), 4, _s.ShowIcons ? Icon(v, 21, _p.Of(v.Level).Main) : null));
        if (_s.ShowPercent) item.Children.Add(Line(Percent(v, 12, _p.Fg), v.Charging ? Bolt(_p.Of(v.Level).Main) : null));
        if (_s.ShowNames) item.Children.Add(Name(v, 10, _p.Muted));
        return Dim(item, v);
    }

    private FrameworkElement PillItem(DeviceView v)
    {
        var color = _p.Of(v.Level).Main;
        var line = Line(
            _s.ShowIcons ? Icon(v, 18, color) : null,
            _s.ShowNames ? Left(Name(v, 12, _p.Muted), 7) : null,
            _s.ShowPercent ? Left(Percent(v, 14, _p.Fg), 7) : null,
            v.Charging ? Bolt(color) : null);
        var item = new StackPanel { Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        item.Children.Add(line);
        if (_s.ShowBars) { var bar = Bar(v, 36, 3); bar.HorizontalAlignment = HorizontalAlignment.Center; bar.Margin = new Thickness(0, 4, 0, 0); item.Children.Add(bar); }
        return Dim(new Border { Padding = new Thickness(10, 2, 10, 2), Child = item }, v);
    }

    private FrameworkElement CellRow(DeviceView v)
    {
        var color = _p.Of(v.Level);
        var cells = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < 5; i++)
        {
            var filled = v.Percent is int p && p > i * 20;
            cells.Children.Add(new Border { Width = 9, Height = 12, Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(2), Background = filled ? Gradient(color, false) : Solid(_p.Track) });
        }
        var battery = Line(
            new Border { BorderBrush = Solid(_p.Muted), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(5), Padding = new Thickness(2), Child = cells },
            new Border { Width = 3, Height = 8, Background = Solid(_p.Muted), CornerRadius = new CornerRadius(0, 2, 2, 0), VerticalAlignment = VerticalAlignment.Center });
        TextBlock? pct = null;
        if (_s.ShowPercent) { pct = Left(Percent(v, 14, _p.Fg), 10); pct.MinWidth = 42; pct.TextAlignment = TextAlignment.Right; }
        TextBlock? name = null;
        if (_s.ShowNames) { name = Left(Name(v, 12, _p.Muted), 10); name.MinWidth = 100; name.TextAlignment = TextAlignment.Left; }
        return Dim(Line(
            _s.ShowIcons ? Icon(v, 20, color.Main) : null,
            name,
            _s.ShowBars ? Left(battery, 10) : null,
            pct,
            v.Charging ? Bolt(color.Main) : null), v);
    }

    private FrameworkElement TextRow(DeviceView v)
    {
        var color = v.Level == Level.Unknown ? Colors.White : _p.Of(v.Level).Main;
        TextBlock? pct = null;
        if (_s.ShowPercent) { pct = Left(Percent(v, 15, color), 8); pct.MinWidth = 44; pct.TextAlignment = TextAlignment.Right; }
        var line = Line(
            _s.ShowNames ? Name(v, 15, Colors.White) : null,
            _s.ShowIcons ? Left(Icon(v, 18, Colors.White), 8) : null,
            pct,
            v.Charging ? Bolt(color) : null);
        line.HorizontalAlignment = HorizontalAlignment.Right;
        line.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Opacity = 0.95 };
        return Dim(line, v);
    }

    private FrameworkElement Tank(DeviceView v)
    {
        var width = 96 * Math.Max(1, _s.IconScale);
        var height = 176 * Math.Max(1, _s.IconScale);
        var color = _p.Of(v.Level);
        var radius = 20 * _s.Rounding;
        var tank = new Grid { Width = width, Height = height, Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius) };
        tank.Children.Add(new Border { Background = Solid(_p.Tile) });

        if (_s.ShowBars && v.Percent is int percent && percent > 0)
        {
            var level = height * 0.92 * percent / 100;
            var liquid = new Canvas { Opacity = 0.6, VerticalAlignment = VerticalAlignment.Bottom, Height = level + 5 };
            // Хвиля вдвічі ширша за посудину: зсуваємо на одну ширину — і виходить безшовний рух.
            var wave = FormattableString.Invariant(
                $"M0,5 Q{width / 4},0 {width / 2},5 T{width},5 T{width * 1.5},5 T{width * 2},5 V{level + 5} H0 Z");
            var path = new Path { Data = Geometry.Parse(wave), Fill = Gradient(color, false) };
            liquid.Children.Add(path);
            tank.Children.Add(liquid);
            if (_animate)
            {
                var move = new TranslateTransform();
                path.RenderTransform = move;
                var anim = new DoubleAnimation(0, -width, TimeSpan.FromSeconds(3.2)) { RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(anim, 15);   // хвиля повільна — 15 кадрів досить і не гріє ноутбук
                move.BeginAnimation(TranslateTransform.XProperty, anim);
            }
        }

        var content = new DockPanel { Margin = new Thickness(6, 12, 6, 10), LastChildFill = true };
        if (_s.ShowIcons) { var icon = Icon(v, 26, _p.Fg); DockPanel.SetDock(icon, Dock.Top); content.Children.Add(icon); }
        if (_s.ShowNames)
        {
            var name = Name(v, 10.5, _p.Fg);
            name.TextWrapping = TextWrapping.Wrap;
            name.TextAlignment = TextAlignment.Center;
            DockPanel.SetDock(name, Dock.Bottom);
            content.Children.Add(name);
        }
        content.Children.Add(_s.ShowPercent ? Line(Percent(v, 24, _p.Fg), v.Charging ? Bolt(_p.Fg) : null) : new Border());
        tank.Children.Add(content);

        var outline = new Border { BorderBrush = Solid(_p.Line), BorderThickness = new Thickness(1), CornerRadius = Radius(20) };
        var holder = new Grid();
        holder.Children.Add(tank);
        holder.Children.Add(outline);
        return Dim(holder, v);
    }

    private FrameworkElement Tiles(IReadOnlyList<DeviceView> views)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Min(_s.Columns, views.Count) };
        foreach (var v in views)
        {
            var item = new StackPanel();
            item.Children.Add(Ring(v, 72 * Math.Max(1, _s.IconScale), 7, _s.ShowIcons ? Icon(v, 26, _p.Of(v.Level).Main) : null));
            if (_s.ShowPercent) item.Children.Add(Line(Percent(v, 22, _p.Fg), v.Charging ? Bolt(_p.Of(v.Level).Main) : null));
            if (_s.ShowNames)
            {
                var name = Name(v, 11, _p.Muted);
                name.MaxWidth = 112;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                item.Children.Add(name);
            }
            grid.Children.Add(Dim(new Border { Margin = new Thickness(4 * _s.Spacing), MinWidth = 116, Padding = new Thickness(8, 14, 8, 10), CornerRadius = Radius(18), Background = Solid(_p.Tile), Child = item }, v));
        }
        return grid;
    }

    /// <summary>Велике кільце — пристрій із найменшим зарядом, решта списком.</summary>
    private FrameworkElement Panel(IReadOnlyList<DeviceView> views)
    {
        var main = views.Where(v => v.Connected && v.Percent is not null).OrderBy(v => v.Percent).FirstOrDefault() ?? views[0];
        var panel = new StackPanel { Width = 262 };
        var center = new StackPanel();
        if (_s.ShowIcons) center.Children.Add(Icon(main, 24, _p.Of(main.Level).Main));
        if (_s.ShowPercent) center.Children.Add(Percent(main, 38, _p.Fg));
        panel.Children.Add(Dim(Ring(main, 150, 11, center), main));
        if (_s.ShowNames) { var n = Name(main, 12, _p.Muted); n.Margin = new Thickness(0, 8, 0, 6); panel.Children.Add(n); }
        foreach (var v in views.Where(v => v != main))
        {
            var color = _p.Of(v.Level).Main;
            var row = new DockPanel();
            if (_s.ShowIcons) { var icon = Icon(v, 18, color); DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon); }
            if (_s.ShowPercent)
            {
                var pct = Line(v.Charging ? Bolt(color) : null, Left(Percent(v, 13, color), 6));
                DockPanel.SetDock(pct, Dock.Right);
                row.Children.Add(pct);
            }
            var name = Name(v, 12.5, _p.Fg);
            name.HorizontalAlignment = HorizontalAlignment.Left;
            name.Margin = new Thickness(10, 0, 0, 0);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            row.Children.Add(_s.ShowNames ? name : new Border());
            panel.Children.Add(Dim(new Border { Margin = new Thickness(0, 3 * _s.Spacing, 0, 3 * _s.Spacing), Padding = new Thickness(10, 8, 10, 8), CornerRadius = Radius(12), Background = Solid(_p.Tile), Child = row }, v));
        }
        return panel;
    }
}
