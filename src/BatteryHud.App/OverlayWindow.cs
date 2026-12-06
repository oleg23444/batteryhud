using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using BatteryHud.Core;

namespace BatteryHud.App;

/// <summary>Плашка поверх усіх вікон. Не забирає фокус, за замовчуванням кліки проходять крізь неї.</summary>
public sealed class OverlayWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private readonly AppConfig _cfg;
    private readonly Action _save;
    private readonly Border _frame = new();
    private readonly StackPanel _rows = new();
    private bool _dragMode;
    private List<DeviceView> _last = new();

    public bool DragMode => _dragMode;

    public OverlayWindow(AppConfig cfg, Action save)
    {
        _cfg = cfg; _save = save;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Focusable = false;

        _frame.CornerRadius = new CornerRadius(10);
        _frame.Padding = new Thickness(12, 8, 12, 8);
        _frame.Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x14, 0x16, 0x1C));
        _frame.BorderThickness = new Thickness(1);
        _frame.Child = _rows;
        Content = _frame;

        SourceInitialized += (_, _) => { ApplyStyles(); Reposition(); };
        SizeChanged += (_, _) => Reposition();
        MouseLeftButtonDown += (_, e) => { if (_dragMode) { try { DragMove(); } catch { } } };
        LocationChanged += (_, _) => { if (_dragMode && IsLoaded) { _cfg.CustomX = Left; _cfg.CustomY = Top; } };

        var keep = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        keep.Tick += (_, _) => { if (IsVisible) Raise(); };
        keep.Start();
    }

    public void Raise()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    public void SetDragMode(bool on)
    {
        _dragMode = on;
        _frame.BorderBrush = on ? new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)) : Brushes.Transparent;
        ApplyStyles();
        if (!on) { _save(); Reposition(); }
    }

    public void ResetPosition() { _cfg.CustomX = _cfg.CustomY = null; _save(); Reposition(); }

    public void ApplyStyles()
    {
        Opacity = _cfg.Opacity;
        _rows.LayoutTransform = new ScaleTransform(_cfg.Scale, _cfg.Scale);
        var h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        var ex = GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        ex = (_cfg.ClickThrough && !_dragMode) ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        SetWindowLong(h, GWL_EXSTYLE, ex);
        Reposition();
    }

    public void Render(List<DeviceView> views)
    {
        _last = views;
        _rows.Children.Clear();
        if (views.Count == 0)
        {
            _rows.Children.Add(new TextBlock { Text = "Пристроїв із зарядом не знайдено", Foreground = Brushes.Gray, FontSize = 13 });
            return;
        }
        foreach (var v in views) _rows.Children.Add(Row(v));
    }

    private static Brush LevelBrush(Level l) => l switch
    {
        Level.Low => new SolidColorBrush(Color.FromRgb(0xF0, 0x4A, 0x4A)),
        Level.Mid => new SolidColorBrush(Color.FromRgb(0xF2, 0xB1, 0x34)),
        Level.Good => new SolidColorBrush(Color.FromRgb(0x4C, 0xD1, 0x7A)),
        _ => new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x9A))
    };

    private UIElement Row(DeviceView v)
    {
        var dim = v.Connected ? 1.0 : 0.5;
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3), Opacity = dim };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new TextBlock { Text = v.Icon, FontSize = 20, FontFamily = new FontFamily("Segoe UI Emoji"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Foreground = Brushes.White };
        Grid.SetColumn(icon, 0); g.Children.Add(icon);

        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        mid.Children.Add(new TextBlock { Text = v.Title, Foreground = Brushes.White, FontSize = 13, FontFamily = new FontFamily("Segoe UI"), TextTrimming = TextTrimming.CharacterEllipsis });
        var track = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 0) };
        track.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), RadiusX = 2, RadiusY = 2 });
        var frac = Math.Clamp((v.Percent ?? 0) / 100.0, 0, 1);
        var bar = new Rectangle { Fill = LevelBrush(v.Level), RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left };
        track.SizeChanged += (_, e) => bar.Width = e.NewSize.Width * frac;
        track.Children.Add(bar);
        mid.Children.Add(track);
        Grid.SetColumn(mid, 1); g.Children.Add(mid);

        var pct = new TextBlock { Text = v.PercentText, Foreground = LevelBrush(v.Level == Level.Unknown ? Level.Unknown : v.Level), FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), MinWidth = 40, TextAlignment = TextAlignment.Right };
        Grid.SetColumn(pct, 2); g.Children.Add(pct);
        return g;
    }

    public void Reposition()
    {
        if (!IsLoaded && PresentationSource.FromVisual(this) is null) return;
        var wa = SystemParameters.WorkArea;
        const double m = 12;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double x, y;
        if (_cfg.CustomX is double cx && _cfg.CustomY is double cy)
        {
            x = Math.Clamp(cx, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - w);
            y = Math.Clamp(cy, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - h);
        }
        else
        {
            x = _cfg.Corner is Corner.TopLeft or Corner.BottomLeft ? wa.Left + m : wa.Right - w - m;
            y = _cfg.Corner is Corner.TopLeft or Corner.TopRight ? wa.Top + m : wa.Bottom - h - m;
        }
        if (Math.Abs(Left - x) > 0.5) Left = x;
        if (Math.Abs(Top - y) > 0.5) Top = y;
    }
}
