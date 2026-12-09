using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BatteryHud.Core;
using Forms = System.Windows.Forms;

namespace BatteryHud.App;

/// <summary>Те, що вікну налаштувань потрібно від програми.</summary>
public interface ISettingsHost
{
    AppConfig Config { get; }
    string Version { get; }
    void Changed();
    void Scan();
    string TimeLeft(string key);
    void SetMoveMode(bool desktop, bool on);
    Task<string> DiagnoseAsync();
}

public sealed class SettingsWindow : Window
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    private static readonly (string Id, string Title)[] Pages =
        { ("overlay", "Плашка"), ("widget", "Віджет"), ("devices", "Пристрої"), ("colors", "Кольори"), ("general", "Загальне") };

    private static readonly string[] Swatches = { "#4FF0A8", "#12B76A", "#19C6D8", "#4D8DFF", "#A77BFF", "#FF4FD8", "#FF6B7D", "#FF3D54", "#FF9F45", "#FFD166", "#FFFFFF" };

    private readonly ISettingsHost _host;
    private readonly StackPanel _nav = new() { Margin = new Thickness(10, 14, 10, 10) };
    private readonly StackPanel _page = new() { Margin = new Thickness(22, 18, 22, 22) };
    private readonly ScrollViewer _scroll;
    private string _current = "overlay";
    private string? _editing;
    private bool _moving;

    public SettingsWindow(ISettingsHost host)
    {
        _host = host;
        Title = "Voltglance";
        Width = 760; Height = 640; MinWidth = 640; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brush("#12141C");
        Foreground = Brush("#ECEEF5");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/app.ico")); } catch { }
        SourceInitialized += (_, _) =>
        {
            var dark = 1;   // темний заголовок вікна у Windows 11
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
        };
        Closing += (_, e) => { e.Cancel = true; StopMoving(); Hide(); };   // програма лишається біля годинника

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var side = new Border { Background = Brush("#0D0F15"), Child = _nav };
        grid.Children.Add(side);
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _page };
        Grid.SetColumn(_scroll, 1);
        grid.Children.Add(_scroll);
        Content = grid;
        Show(_current);
    }

    private AppConfig Cfg => _host.Config;

    private static SolidColorBrush Brush(string hex) => new(Palette.Hex(hex));

    private Style S(string key) => (Style)Application.Current.Resources[key];

    /// <summary>Перемальовує поточний розділ (після зміни стилю чи списку пристроїв).</summary>
    public void Refresh()
    {
        var offset = _scroll.VerticalOffset;
        Show(_current);
        _scroll.ScrollToVerticalOffset(offset);
    }

    /// <summary>Після нового сканування: не чіпаємо вікно, якщо користувач саме щось набирає.</summary>
    public void DevicesChanged()
    {
        if (_current == "devices" && _editing is null) Refresh();
    }

    private void Show(string page)
    {
        _current = page;
        _nav.Children.Clear();
        _nav.Children.Add(new TextBlock { Text = "Voltglance", FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(8, 0, 0, 14) });
        foreach (var (id, title) in Pages)
        {
            var b = new Button { Content = title, Style = S("Nav"), Tag = id == page ? "on" : null };
            b.Click += (_, _) => { StopMoving(); _editing = null; Show(id); _scroll.ScrollToTop(); };
            _nav.Children.Add(b);
        }
        _nav.Children.Add(new TextBlock { Text = "Версія " + _host.Version, Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(8, 16, 0, 0) });
        var gh = new Button { Content = "GitHub ↗", Style = S("Nav") };
        gh.Click += (_, _) => UpdateService.OpenGitHub();
        _nav.Children.Add(gh);

        _page.Children.Clear();
        switch (page)
        {
            case "overlay": SurfacePage(Cfg.Overlay, false); break;
            case "widget": SurfacePage(Cfg.Widget, true); break;
            case "devices": DevicesPage(); break;
            case "colors": ColorsPage(); break;
            default: GeneralPage(); break;
        }
    }

    // ───── сторінки ─────

    private void SurfacePage(Surface s, bool desktop)
    {
        _look = s;
        Title_(desktop ? "Віджет на робочому столі" : "Плашка поверх вікон");
        Toggle(desktop ? "Показувати віджет" : "Показувати плашку", s.Enabled, v => s.Enabled = v,
            desktop ? "Лежить на робочому столі, вікна його закривають" : "Завжди зверху всіх вікон");

        Section("Стиль");
        Chips(Styles.All, s.Style, id => { s.UseStyle(id); Apply(); Refresh(); }, id => Gallery(("", Picture(Styled(s, id)))));
        Section("Тема");
        Chips(Styles.Themes, s.Theme, id => { s.Theme = id; Apply(); Refresh(); }, id => Gallery(("", Picture(Themed(s, id)))));

        Section("Що показувати");
        Toggle("Значки", s.ShowIcons, v => s.ShowIcons = v, null, (c, v) => c.ShowIcons = v);
        Toggle("Назви пристроїв", s.ShowNames, v => s.ShowNames = v, null, (c, v) => c.ShowNames = v);
        Toggle("Цифри заряду", s.ShowPercent, v => s.ShowPercent = v, null, (c, v) => c.ShowPercent = v);
        Toggle("Знак %", s.ShowSign, v => s.ShowSign = v, null, (c, v) => c.ShowSign = v);
        Toggle("Смужка / кільце / рівень", s.ShowBars, v => s.ShowBars = v, null, (c, v) => c.ShowBars = v);
        Toggle("Розташувати стовпчиком", s.Vertical, v => s.Vertical = v, null, (c, v) => c.Vertical = v);

        Section("Розміри");
        Slider("Загальний розмір", 0.5, 3, s.Scale, v => s.Scale = v, null, 0.05, (c, v) => c.Scale = v);
        Slider("Значки", 0.5, 2.5, s.IconScale, v => s.IconScale = v, null, 0.05, (c, v) => c.IconScale = v);
        Slider("Назви", 0.5, 2.5, s.NameScale, v => s.NameScale = v, null, 0.05, (c, v) => c.NameScale = v);
        Slider("Цифри", 0.5, 2.5, s.PercentScale, v => s.PercentScale = v, null, 0.05, (c, v) => c.PercentScale = v);
        Slider("Відстані", 0, 3, s.Spacing, v => s.Spacing = v, null, 0.05, (c, v) => c.Spacing = v);
        Slider("Заокруглення", 0, 2, s.Rounding, v => s.Rounding = v, null, 0.05, (c, v) => c.Rounding = v);
        if (s.Style == "tiles") Slider("Плиток у ряду", 1, 6, s.Columns, v => s.Columns = (int)Math.Round(v), v => $"{Math.Round(v):0}", 1, (c, v) => c.Columns = (int)Math.Round(v));

        Section("Прозорість");
        Slider("Усе разом", 0.15, 1, s.Opacity, v => s.Opacity = v, null, 0.05, (c, v) => c.Opacity = v);
        Slider("Тільки фон (0 — без фону)", 0, 1, s.Background, v => s.Background = v, null, 0.05, (c, v) => c.Background = v);

        Section("Положення й миша");
        var corners = new[] { ("0", "Зверху ліворуч"), ("1", "Зверху праворуч"), ("2", "Знизу ліворуч"), ("3", "Знизу праворуч") };
        Chips(corners, s.X is null ? ((int)s.Corner).ToString() : "", id => { s.Corner = (Corner)int.Parse(id); s.X = s.Y = null; Apply(); Refresh(); }, id => CornerMock((Corner)int.Parse(id)));
        var move = Button(_moving ? "Готово" : "Перемістити мишею", () =>
        {
            _moving = !_moving;
            _host.SetMoveMode(desktop, _moving);
            Refresh();
        });
        move.Tag = _moving ? "on" : null;
        move.HorizontalAlignment = HorizontalAlignment.Left;
        _page.Children.Add(move);
        Toggle("Кліки проходять крізь", s.ClickThrough, v => s.ClickThrough = v, "Не заважає мишці, але тоді перетягувати тільки кнопкою вище");
        Toggle("Закріпити (не перетягувати випадково)", s.Locked, v => s.Locked = v);

        var copy = Button(desktop ? "Взяти вигляд як у плашки" : "Взяти вигляд як у віджета", () =>
        {
            var from = desktop ? Cfg.Overlay : Cfg.Widget;
            s.UseStyle(from.Style);
            (s.Theme, s.Scale, s.Opacity, s.Background) = (from.Theme, from.Scale, from.Opacity, from.Background);
            (s.IconScale, s.NameScale, s.PercentScale, s.Spacing, s.Rounding) = (from.IconScale, from.NameScale, from.PercentScale, from.Spacing, from.Rounding);
            (s.ShowIcons, s.ShowNames, s.ShowPercent, s.ShowSign, s.ShowBars, s.Vertical, s.Columns) = (from.ShowIcons, from.ShowNames, from.ShowPercent, from.ShowSign, from.ShowBars, from.Vertical, from.Columns);
            Apply(); Refresh();
        });
        var reset = Button("Скинути розміри", () =>
        {
            s.Scale = s.Opacity = s.Background = s.IconScale = s.NameScale = s.PercentScale = s.Spacing = s.Rounding = 1;
            Apply(); Refresh();
        });
        Section("");
        var row = new WrapPanel();
        row.Children.Add(copy);
        row.Children.Add(reset);
        _page.Children.Add(row);
    }

    private void DevicesPage()
    {
        Title_("Пристрої");
        Hint("Перемикач — показувати чи ні. Стрілки міняють порядок. «Змінити» — своя назва й значок.");
        var list = Cfg.Devices.OrderBy(d => d.Value.Order).ThenBy(d => d.Key).ToList();
        if (list.Count == 0) Hint("Поки нічого не знайдено. Увімкни пристрій і натисни «Оновити зараз».");
        for (var i = 0; i < list.Count; i++) DeviceRow(list, i);
        var refresh = Button("Оновити зараз", _host.Scan);
        refresh.HorizontalAlignment = HorizontalAlignment.Left;
        refresh.Margin = new Thickness(0, 8, 0, 8);
        _page.Children.Add(refresh);
        Section("Відключені пристрої");
        Hint("Що показувати, коли пристрій вимкнений або далеко. Наведи мишку на варіант — побачиш, як це виглядає.");
        var modes = new[] { ("hide", "Не показувати"), ("gray", "Сірим"), ("same", "Як звичайні") };
        var mode = !Cfg.ShowDisconnected ? "hide" : Cfg.DimDisconnected ? "gray" : "same";
        Chips(modes, mode, id =>
        {
            (Cfg.ShowDisconnected, Cfg.DimDisconnected) = (id != "hide", id != "same");
            Apply(); Refresh();
        }, id => Gallery(("", Picture(Cfg.Overlay.Clone(), null, id == "hide" ? SampleViews() : SampleViews(true, id == "gray")))));
    }

    private void DeviceRow(List<KeyValuePair<string, DeviceSetting>> list, int index)
    {
        var (key, d) = list[index];
        var icon = string.IsNullOrWhiteSpace(d.CustomIcon) ? DeviceIcons.Guess(key) : d.CustomIcon;

        var row = new DockPanel();
        var image = Icons.Make(icon, 22, Foreground);
        image.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(image, Dock.Left);
        row.Children.Add(image);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Button Small(string text, Action a)
        {
            var b = Button(text, a);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.Padding = new Thickness(9, 3, 9, 3);
            right.Children.Add(b);
            return b;
        }
        void Swap(int other)
        {
            if (other < 0 || other >= list.Count) return;
            for (var i = 0; i < list.Count; i++) list[i].Value.Order = i + 1;
            (list[index].Value.Order, list[other].Value.Order) = (list[other].Value.Order, list[index].Value.Order);
            Apply(); Refresh();
        }
        Small("↑", () => Swap(index - 1));
        Small("↓", () => Swap(index + 1));
        Small(_editing == key ? "Готово" : "Змінити", () => { _editing = _editing == key ? null : key; Refresh(); });
        var on = new CheckBox { Style = S("Switch"), IsChecked = !d.Hidden, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        on.Click += (_, _) => { d.Hidden = on.IsChecked != true; Apply(); };
        right.Children.Add(on);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);

        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = d.CustomName ?? key, TextTrimming = TextTrimming.CharacterEllipsis });
        var info = d.LastPercent is int p ? $"останній заряд {p}%" : "заряд ще не читався";
        if (_host.TimeLeft(key) is { Length: > 0 } left) info += $" · вистачить {left}";
        names.Children.Add(new TextBlock { Text = d.CustomName is null ? info : $"{key} · {info}", Foreground = Brushes.Gray, FontSize = 11 });
        row.Children.Add(names);

        var content = new StackPanel();
        content.Children.Add(row);
        if (_editing == key) content.Children.Add(Editor(key, d));
        _page.Children.Add(Card(content));
    }

    private UIElement Editor(string key, DeviceSetting d)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var name = new TextBox { Text = d.CustomName ?? key };
        name.TextChanged += (_, _) =>
        {
            d.CustomName = string.IsNullOrWhiteSpace(name.Text) || name.Text.Trim() == key ? null : name.Text.Trim();
            Apply();
        };
        panel.Children.Add(name);

        var icons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var kind in DeviceIcons.Kinds)
        {
            var b = new Button { Style = S("Flat"), Content = Icons.Make(kind, 20, Foreground), Padding = new Thickness(8), Tag = (d.CustomIcon ?? DeviceIcons.Guess(key)) == kind ? "on" : null };
            b.Click += (_, _) => { d.CustomIcon = kind; Apply(); Refresh(); };
            icons.Children.Add(b);
        }
        panel.Children.Add(icons);

        var own = new TextBox { Width = 80, Text = d.CustomIcon is { } c && !DeviceIcons.Kinds.Contains(c) ? c : "" };
        own.TextChanged += (_, _) => { d.CustomIcon = string.IsNullOrWhiteSpace(own.Text) ? null : own.Text.Trim(); Apply(); };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock { Text = "Або свій емодзі (Win + крапка):", Foreground = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        line.Children.Add(own);
        var forget = Button("Забути пристрій", () => { Cfg.Devices.Remove(key); _editing = null; Apply(); Refresh(); });
        forget.Margin = new Thickness(16, 0, 0, 0);
        line.Children.Add(forget);
        panel.Children.Add(line);
        return panel;
    }

    private void ColorsPage()
    {
        Title_("Кольори заряду");
        Hint("«Тема» — кольори з вибраної теми. Інакше свій колір для всіх стилів.");
        ColorRow("Заряду багато", Cfg.ColorGood, (c, v) => c.ColorGood = v);
        ColorRow("Середньо", Cfg.ColorMid, (c, v) => c.ColorMid = v);
        ColorRow("Мало", Cfg.ColorLow, (c, v) => c.ColorLow = v);
        Section("Межі");
        Slider("«Мало» — від заряду й нижче", 5, 50, Cfg.LowPercent, v => Cfg.LowPercent = (int)Math.Round(v), v => $"{v:0}%", 1);
        Slider("«Середньо» — від заряду й нижче", 20, 90, Cfg.MidPercent, v => Cfg.MidPercent = (int)Math.Round(v), v => $"{v:0}%", 1);
    }

    private void ColorRow(string title, string? current, Action<AppConfig, string?> assign)
    {
        Action<string?> set = v => assign(Cfg, v);
        void Preview(FrameworkElement button, string? value, string name)
            => Hover(button, () => { var c = Cfg.Shallow(); assign(c, value); return Compare(Cfg.Overlay, _ => { }, "", c); }, name);
        Section(title);
        var row = new WrapPanel();
        var theme = Button("Тема", () => { set(null); Apply(); Refresh(); });
        theme.Tag = current is null ? "on" : null;
        Preview(theme, null, "Кольори з теми");
        row.Children.Add(theme);
        foreach (var hex in Swatches)
        {
            var b = new Button { Style = S("Flat"), Padding = new Thickness(5), Tag = hex.Equals(current, StringComparison.OrdinalIgnoreCase) ? "on" : null, Content = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = Brush(hex) } };
            b.Click += (_, _) => { set(hex); Apply(); Refresh(); };
            Preview(b, hex, hex);
            row.Children.Add(b);
        }
        row.Children.Add(Button("Інший…", () =>
        {
            using var dialog = new Forms.ColorDialog { FullOpen = true };
            if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
            var c = dialog.Color;
            set($"#{c.R:X2}{c.G:X2}{c.B:X2}");
            Apply(); Refresh();
        }));
        _page.Children.Add(row);
    }

    private void GeneralPage()
    {
        Title_("Загальне");
        Toggle("Запускати разом із Windows", Cfg.Autostart, v => { Cfg.Autostart = v; try { Autostart.Apply(v); } catch { } });
        Toggle("Сповіщати про низький заряд", Cfg.Notify, v => Cfg.Notify = v);
        Toggle("Сповіщати, коли ноутбук зарядився", Cfg.NotifyFull, v => Cfg.NotifyFull = v, "Щоб вчасно відключити зарядку");
        Slider("Вважати зарядженим від", 50, 100, Cfg.FullPercent, v => Cfg.FullPercent = (int)Math.Round(v), v => $"{v:0}%", 5);
        Toggle("Читати AirPods", Cfg.AirPods, v => Cfg.AirPods = v, "Заряд кроком 10%, тільки коли вони підключені");
        Toggle("Ховати плашку в повноекранних іграх і відео", Cfg.HideInFullscreen, v => Cfg.HideInFullscreen = v);
        Toggle("Гаряча клавіша Ctrl + Alt + B", Cfg.Hotkey, v => Cfg.Hotkey = v, "Показати або сховати плашку");
        Toggle("Анімації", Cfg.Animations, v => Cfg.Animations = v, "Хвиля в «Акваріумі», блимання при низькому заряді");
        Toggle("Вимикати анімації від батареї", Cfg.PauseAnimationsOnBattery, v => Cfg.PauseAnimationsOnBattery = v, "Економить заряд ноутбука");
        Slider("Перевіряти заряд раз на", 10, 600, Cfg.IntervalSeconds, v => Cfg.IntervalSeconds = (int)Math.Round(v), v => $"{v:0} с", 10);

        Section("Оновлення");
        Toggle("Шукати оновлення на GitHub", Cfg.CheckUpdates, v => Cfg.CheckUpdates = v, "Раз на добу; про нову версію скаже сповіщення");
        UpdateBlock();

        Section("Щось не показується?");
        var diag = Button("Діагностика", ShowDiagnostics);
        diag.HorizontalAlignment = HorizontalAlignment.Left;
        _page.Children.Add(diag);
    }

    private void UpdateBlock()
    {
        var status = new TextBlock { Foreground = Brush("#8E94A6"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Text = "Установлена версія " + _host.Version + "." };
        var panel = new WrapPanel();
        var check = Button("Перевірити оновлення", () => { });
        var install = Button("Встановити", () => { });
        install.Visibility = Visibility.Collapsed;
        var page = Button("Що нового ↗", () => { });
        page.Visibility = Visibility.Collapsed;
        ReleaseInfo? found = null;

        check.Click += async (_, _) =>
        {
            check.IsEnabled = false; status.Text = "Перевіряю…";
            var r = await UpdateService.LatestAsync();
            check.IsEnabled = true;
            if (r is null) { status.Text = "Не вдалося зв'язатися з GitHub. Перевір інтернет."; return; }
            if (!UpdateCheck.TryParseVersion(_host.Version, out var cur) || !UpdateCheck.IsNewer(r.Version, cur)) { status.Text = $"У тебе остання версія ({_host.Version})."; return; }
            found = r;
            var notes = r.Notes.Length > 600 ? r.Notes[..600] + "…" : r.Notes;
            status.Text = $"Є нова версія {r.Version.ToString(3)}.\n{notes}";
            install.Visibility = r.AssetUrl is null ? Visibility.Collapsed : Visibility.Visible;
            page.Visibility = Visibility.Visible;
        };
        install.Click += async (_, _) =>
        {
            if (found is null) return;
            install.IsEnabled = false; status.Text = "Завантажую оновлення…";
            var error = await UpdateService.InstallAsync(found);
            if (error is not null) { status.Text = error; install.IsEnabled = true; }
            else status.Text = "Встановлюю. Програма сама перезапуститься за кілька секунд.";
        };
        page.Click += (_, _) => { if (found is not null) UpdateService.OpenGitHub(found.PageUrl); };

        _page.Children.Add(status);
        panel.Children.Add(check); panel.Children.Add(install); panel.Children.Add(page);
        _page.Children.Add(panel);
        Hint("Налаштування під час оновлення зберігаються. Історія версій і вихідний код — на GitHub.");
    }

    private async void ShowDiagnostics()
    {
        var text = await _host.DiagnoseAsync();
        try { Clipboard.SetText(text); } catch { }
        var head = text.Length > 1500 ? text[..1500] + "\n…" : text;
        MessageBox.Show(this, head + "\n\n(Увесь текст скопійовано в буфер обміну.)", "Діагностика", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public void StopMoving()
    {
        if (!_moving) return;
        _moving = false;
        _host.SetMoveMode(false, false);
        _host.SetMoveMode(true, false);
    }

    // ───── цеглинки ─────

    private void Apply() => _host.Changed();

    private void Title_(string text) => _page.Children.Add(new TextBlock { Text = text, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 12) });

    private void Section(string text) => _page.Children.Add(new TextBlock { Text = text, Foreground = Brush("#8E94A6"), Margin = new Thickness(2, 14, 0, 8) });

    private void Hint(string text) => _page.Children.Add(new TextBlock { Text = text, Foreground = Brush("#8E94A6"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

    private static Border Card(UIElement child) => new()
    {
        Background = Brush("#191C27"), BorderBrush = Brush("#262A38"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 6), Child = child
    };

    private Button Button(string text, Action click)
    {
        var b = new Button { Content = text, Style = S("Flat") };
        b.Click += (_, _) => click();
        return b;
    }

    private void Chips((string Id, string Title)[] items, string selected, Action<string> pick, Func<string, UIElement?>? preview = null)
    {
        var panel = new WrapPanel();
        foreach (var (id, title) in items)
        {
            var b = Button(title, () => pick(id));
            b.Tag = id == selected ? "on" : null;
            if (preview is not null) Hover(b, () => preview(id), title);
            panel.Children.Add(b);
        }
        _page.Children.Add(panel);
    }

    // ───── підказка при наведенні: картинка «зараз / буде» і текст ─────

    private static List<DeviceView> SampleViews(bool disconnected = false, bool dim = true)
    {
        var views = new List<DeviceView>
        {
            new("Sony WH-1000XM5", "Навушники", "headphones", 82, true, false, Level.Good),
            new("Attack Shark X11", "Миша", "mouse", 34, true, true, Level.Mid),
            new("AirPods Pro", "AirPods", "earbuds", 12, true, false, Level.Low),
        };
        if (disconnected) views.Add(new DeviceView("Телефон", "Телефон", "phone", 56, false, false, Level.Unknown, dim));
        return views;
    }

    /// <summary>Малює пробні пристрої тим самим кодом, що й справжня плашка.</summary>
    private FrameworkElement Picture(Surface s, AppConfig? cfg = null, List<DeviceView>? views = null)
    {
        var p = Renderer.Build(s, cfg ?? Cfg, views ?? SampleViews(), false);
        p.Opacity = s.Opacity;   // «Усе разом» робить саме вікно, у підказці повторюємо
        return p;
    }

    private static TextBlock Words(string text) => new() { Text = text, Foreground = Brush("#B8BDD0"), FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, Margin = new Thickness(0, 8, 0, 0) };

    private static UIElement Together(UIElement picture, string text)
    {
        var box = new StackPanel();
        box.Children.Add(picture);
        if (text.Length > 0) box.Children.Add(Words(text));
        return box;
    }

    /// <summary>Кілька картинок поруч на «шпалерах». Спільне зменшення, щоб різниця в розмірі була видна.</summary>
    private static UIElement Gallery(params (string Caption, FrameworkElement Picture)[] items)
    {
        const double W = 240, H = 150;
        foreach (var (_, p) in items) p.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var factor = Math.Min(1, items.Min(i => Math.Min(W / Math.Max(1, i.Picture.DesiredSize.Width), H / Math.Max(1, i.Picture.DesiredSize.Height))));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (caption, p) in items)
        {
            var size = p.DesiredSize;
            var stage = new Border
            {
                Width = W + 24, Height = H + 24, CornerRadius = new CornerRadius(10), ClipToBounds = true,
                Background = new LinearGradientBrush(Palette.Hex("#3A5A8C"), Palette.Hex("#1B2338"), 60),
                Child = new Viewbox { Width = size.Width * factor, Height = size.Height * factor, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = p }
            };
            var item = new StackPanel { Margin = new Thickness(0, 0, items.Length > 1 ? 10 : 0, 0) };
            item.Children.Add(stage);
            if (caption.Length > 0) item.Children.Add(new TextBlock { Text = caption, Foreground = Brushes.Gray, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            row.Children.Add(item);
        }
        return row;
    }

    /// <summary>Зараз і після зміни.</summary>
    private UIElement Compare(Surface s, Action<Surface> change, string text = "", AppConfig? after = null)
    {
        var next = s.Clone();
        change(next);
        return Together(Gallery(("Зараз", Picture(s.Clone())), ("Буде", Picture(next, after))), text);
    }

    /// <summary>Мінімум, зараз і максимум повзунка.</summary>
    private UIElement Range(Surface s, double min, double max, Action<Surface, double> set, string text)
    {
        Surface With(double v) { var c = s.Clone(); set(c, v); return c; }
        return Together(Gallery(("Мінімум", Picture(With(min))), ("Зараз", Picture(s.Clone())), ("Максимум", Picture(With(max)))), text);
    }

    private static UIElement CornerMock(Corner corner)
    {
        var screen = new Grid { Width = 200, Height = 112 };
        screen.Children.Add(new Border { Background = Brush("#2A3550"), BorderBrush = Brush("#5A6890"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6) });
        screen.Children.Add(new Border
        {
            Width = 56, Height = 22, Margin = new Thickness(8), CornerRadius = new CornerRadius(6), Background = Brush("#4FF0A8"),
            HorizontalAlignment = corner is Corner.TopLeft or Corner.BottomLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            VerticalAlignment = corner is Corner.TopLeft or Corner.TopRight ? VerticalAlignment.Top : VerticalAlignment.Bottom
        });
        return screen;
    }

    /// <summary>Підказка будується лише коли її відкрили, тож вікно налаштувань не гальмує.</summary>
    private void Hover(FrameworkElement target, Func<UIElement?> make, string title)
    {
        var tip = new ToolTip { Background = Brush("#1A1D29"), BorderBrush = Brush("#3A3F55"), Foreground = Brush("#ECEEF5"), Padding = new Thickness(12), HasDropShadow = true };
        ToolTipService.SetInitialShowDelay(target, 150);
        ToolTipService.SetShowDuration(target, 20000);
        tip.Opened += (_, _) =>
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
            if (make() is { } body) content.Children.Add(body);
            tip.Content = content;
        };
        tip.Content = title;
        target.ToolTip = tip;
    }

    private Surface Styled(Surface s, string style) { var c = new Surface { Corner = s.Corner, Theme = s.Theme }; c.UseStyle(style); return c; }
    private Surface Themed(Surface s, string theme) { var c = s.Clone(); c.Theme = theme; return c; }

    private Surface? _look;   // поверхня, яку зараз налаштовує сторінка: за нею малюються підказки

    private void Toggle(string text, bool value, Action<bool> set, string? note = null, Action<Surface, bool>? look = null)
    {
        var row = new DockPanel { Background = Brushes.Transparent };
        var box = new CheckBox { Style = S("Switch"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        box.Click += (_, _) => { set(box.IsChecked == true); Apply(); };
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        if (note is not null) label.Children.Add(new TextBlock { Text = note, Foreground = Brushes.Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap });
        row.Children.Add(label);
        // Де видно на вигляді — картинка «зараз / буде» і текст; де ні — лише текст «було → буде»
        Hover(row, () =>
        {
            var now = box.IsChecked == true;
            var words = $"Зараз: {(now ? "увімкнено" : "вимкнено")}. Після натискання: {(now ? "вимкнено" : "увімкнено")}." + (note is null ? "" : "\n" + note);
            return look is not null && _look is { } surface ? Compare(surface, c => look(c, !now), words) : Words(words);
        }, text);
        _page.Children.Add(Card(row));
    }

    private void Slider(string text, double min, double max, double value, Action<double> set, Func<double, string>? format = null, double step = 0.05, Action<Surface, double>? look = null)
    {
        format ??= v => $"{v * 100:0}%";
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        grid.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), TickFrequency = step, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = format(slider.Value), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, e) => { set(e.NewValue); label.Text = format(e.NewValue); Apply(); };
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(label, 2);
        grid.Children.Add(slider);
        grid.Children.Add(label);
        grid.Background = Brushes.Transparent;
        Hover(grid, () =>
        {
            var words = $"Зараз: {format(slider.Value)}. Межі: від {format(min)} до {format(max)}.";
            return look is not null && _look is { } surface ? Range(surface, min, max, look, words) : Words(words);
        }, text);
        _page.Children.Add(Card(grid));
    }
}
