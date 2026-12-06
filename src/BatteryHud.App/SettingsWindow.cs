using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BatteryHud.Core;

namespace BatteryHud.App;

public sealed class SettingsWindow : Window
{
    private readonly AppConfig _cfg;
    private readonly Action _changed;
    private readonly Action _scanNow;
    private readonly Func<Task<string>> _diagnostics;
    private readonly Action _resetPos;
    private readonly Action<bool> _moveMode;
    private readonly StackPanel _devices = new();
    private bool _building;

    public SettingsWindow(AppConfig cfg, Action changed, Action scanNow, Func<Task<string>> diagnostics, Action resetPos, Action<bool> moveMode)
    {
        _cfg = cfg; _changed = changed; _scanNow = scanNow; _diagnostics = diagnostics; _resetPos = resetPos; _moveMode = moveMode;
        Title = "Заряд пристроїв — налаштування";
        Width = 560; Height = 700; MinWidth = 480; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1F, 0x22));
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI");
        Closing += (_, e) => { e.Cancel = true; _moveMode(false); Hide(); };   // закриття ховає вікно, програма лишається в трее

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(Header("Плашка"));
        root.Children.Add(Check("Показувати плашку на екрані", _cfg.OverlayVisible, v => _cfg.OverlayVisible = v));
        root.Children.Add(Check("Кліки проходять крізь плашку (як напис «Активація Windows»)", _cfg.ClickThrough, v => _cfg.ClickThrough = v));
        root.Children.Add(Check("Показувати відключені пристрої (з останнім відомим зарядом)", _cfg.ShowDisconnected, v => _cfg.ShowDisconnected = v));
        root.Children.Add(Combo("Куток екрана", new[] { "Зверху ліворуч", "Зверху праворуч", "Знизу ліворуч", "Знизу праворуч" }, (int)_cfg.Corner,
            i => { _cfg.Corner = (Corner)i; _cfg.CustomX = _cfg.CustomY = null; }));
        root.Children.Add(Slide("Розмір", 0.6, 2.5, _cfg.Scale, v => _cfg.Scale = v, v => $"{v:0.00}×"));
        root.Children.Add(Slide("Прозорість (менше — прозоріше)", 0.2, 1.0, _cfg.Opacity, v => _cfg.Opacity = v, v => $"{v * 100:0}%"));
        root.Children.Add(Slide("Червоним, коли заряд ≤", 5, 50, _cfg.LowPercent, v => _cfg.LowPercent = (int)Math.Round(v), v => $"{v:0}%"));
        root.Children.Add(Slide("Оновлювати раз на (секунд)", 10, 600, _cfg.IntervalSeconds, v => _cfg.IntervalSeconds = (int)Math.Round(v), v => $"{v:0} с"));
        root.Children.Add(Check("Запускати разом із Windows", _cfg.Autostart, v => { _cfg.Autostart = v; try { Autostart.Apply(v); } catch { } }));

        var btns = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var move = new ToggleButton2("Перемістити плашку мишею", on => _moveMode(on));
        btns.Children.Add(move.Button);
        btns.Children.Add(Btn("Скинути положення", () => { _resetPos(); }));
        btns.Children.Add(Btn("Оновити зараз", _scanNow));
        btns.Children.Add(Btn("Діагностика", ShowDiagnostics));
        root.Children.Add(btns);

        root.Children.Add(Header("Пристрої"));
        root.Children.Add(new TextBlock { Text = "Назву й значок можна змінити. Прибрані з плашки пристрої не зникають зі списку — просто знімай галочку.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        root.Children.Add(_devices);

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
        RebuildDevices();
    }

    public void RebuildDevices()
    {
        if (_building) return;
        _building = true;
        _devices.Children.Clear();
        if (_cfg.Devices.Count == 0)
            _devices.Children.Add(new TextBlock { Text = "Поки нічого не знайдено. Підключи пристрій і натисни «Оновити зараз».", Foreground = Brushes.Gray });
        foreach (var (key, s) in _cfg.Devices.OrderBy(k => k.Key).ToList())
        {
            var k = key; var set = s;
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var show = new CheckBox { IsChecked = !set.Hidden, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), ToolTip = "Показувати на плашці" };
            show.Click += (_, _) => { set.Hidden = show.IsChecked != true; _changed(); };
            Grid.SetColumn(show, 0); row.Children.Add(show);

            var icon = new ComboBox { IsEditable = true, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 16, ToolTip = "Значок (можна вписати свій емодзі)" };
            foreach (var c in IconGuesser.Choices) icon.Items.Add(c);
            icon.Text = string.IsNullOrWhiteSpace(set.CustomIcon) ? IconGuesser.Guess(k) : set.CustomIcon;
            icon.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) =>
            {
                if (_building) return;
                set.CustomIcon = string.IsNullOrWhiteSpace(icon.Text) ? null : icon.Text.Trim();
                _changed();
            }));
            Grid.SetColumn(icon, 1); row.Children.Add(icon);

            var name = new TextBox { Text = set.CustomName ?? k, Margin = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = $"Справжня назва: {k}" };
            name.TextChanged += (_, _) =>
            {
                if (_building) return;
                set.CustomName = string.IsNullOrWhiteSpace(name.Text) || name.Text.Trim() == k ? null : name.Text.Trim();
                _changed();
            };
            Grid.SetColumn(name, 2); row.Children.Add(name);

            var del = new Button { Content = "Забути", Padding = new Thickness(8, 2, 8, 2), ToolTip = "Прибрати зі списку (з'явиться знову, коли пристрій знайдеться)" };
            del.Click += (_, _) => { _cfg.Devices.Remove(k); _changed(); RebuildDevices(); };
            Grid.SetColumn(del, 3); row.Children.Add(del);
            _devices.Children.Add(row);
        }
        _building = false;
    }

    private async void ShowDiagnostics()
    {
        var text = await _diagnostics();
        try { Clipboard.SetText(text); } catch { }
        MessageBox.Show(this, text + "\n\n(Скопійовано в буфер обміну.)", "Діагностика", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static TextBlock Header(string t) => new() { Text = t, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) };

    private CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = value, Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
        c.Click += (_, _) => { set(c.IsChecked == true); _changed(); };
        return c;
    }

    private UIElement Combo(string label, string[] items, int selected, Action<int> set)
    {
        var p = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        p.Children.Add(new TextBlock { Text = label, Width = 210, VerticalAlignment = VerticalAlignment.Center });
        var cb = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var i in items) cb.Items.Add(i);
        cb.SelectedIndex = Math.Clamp(selected, 0, items.Length - 1);
        cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) { set(cb.SelectedIndex); _changed(); } };
        p.Children.Add(cb);
        return p;
    }

    private UIElement Slide(string label, double min, double max, double value, Action<double> set, Func<double, string> fmt)
    {
        var p = new Grid { Margin = new Thickness(0, 6, 0, 6) };
        p.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        p.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        p.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        p.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var s = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max) };
        var val = new TextBlock { Text = fmt(s.Value), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        s.ValueChanged += (_, e) => { set(e.NewValue); val.Text = fmt(e.NewValue); _changed(); };
        Grid.SetColumn(s, 1); Grid.SetColumn(val, 2);
        p.Children.Add(s); p.Children.Add(val);
        return p;
    }

    private static Button Btn(string text, Action a)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 6) };
        b.Click += (_, _) => a();
        return b;
    }

    private sealed class ToggleButton2
    {
        public Button Button { get; }
        private bool _on;
        public ToggleButton2(string text, Action<bool> set)
        {
            Button = new Button { Content = text, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 6) };
            Button.Click += (_, _) => { _on = !_on; Button.Content = _on ? "Готово (зберегти положення)" : text; set(_on); };
        }
    }
}
