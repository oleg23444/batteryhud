using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using BatteryHud.Core;

namespace BatteryHud.App;

/// <summary>
/// Вікно без рамки: або плашка поверх усіх вікон, або віджет, що лежить на робочому столі під вікнами.
/// Фокус не забирає, у панелі завдань не видно.
/// </summary>
public sealed class SurfaceWindow : Window
{
    private const int GWL_EXSTYLE = -20, GWLP_HWNDPARENT = -8;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_TOPMOST = new(-1), HWND_BOTTOM = new(1);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string? title);

    private readonly bool _desktop;
    private readonly Func<Surface> _settings;
    private readonly Action _save;
    private readonly Action<string> _command;
    private bool _suppressed;
    private POINT _dragStart;
    private Point _dragOrigin;
    private bool _dragging;

    /// <summary>Режим «перемістити мишею»: тимчасово ловить кліки, навіть якщо вони мають проходити крізь.</summary>
    public bool MoveMode { get; private set; }

    /// <summary>Тимчасово сховано (повноекранна гра чи відео).</summary>
    public bool Suppressed
    {
        get => _suppressed;
        set
        {
            if (_suppressed == value) return;
            _suppressed = value;
            Visibility = value ? Visibility.Hidden : Visibility.Visible;
        }
    }

    public SurfaceWindow(bool desktop, Func<Surface> settings, Action save, Action<string> command)
    {
        _desktop = desktop; _settings = settings; _save = save; _command = command;
        Title = desktop ? "Віджет заряду" : "Плашка заряду";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = !desktop;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Focusable = false;
        UseLayoutRounding = true;

        SourceInitialized += (_, _) => Init();
        SizeChanged += (_, _) => { if (!_dragging) Reposition(); };
        MouseLeftButtonDown += StartDrag;
        MouseMove += Drag;
        MouseLeftButtonUp += (_, _) => EndDrag();
        LostMouseCapture += (_, _) => EndDrag();
        MouseWheel += (_, e) => { if (!_settings().Locked) _command(e.Delta > 0 ? "bigger" : "smaller"); };
    }

    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    private void Init()
    {
        if (_desktop)
        {
            // Власник — вікно робочого столу: тоді віджет не ховається по Win+D і лежить під усіма вікнами.
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero) SetWindowLongPtr(Handle, GWLP_HWNDPARENT, progman);
            HwndSource.FromHwnd(Handle)?.AddHook(KeepAtBottom);
        }
        Apply();
        Raise();
        Reposition();
    }

    private IntPtr KeepAtBottom(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(l);
            if ((pos.flags & SWP_NOZORDER) == 0)
            {
                pos.hwndInsertAfter = HWND_BOTTOM;
                Marshal.StructureToPtr(pos, l, false);
            }
        }
        return IntPtr.Zero;
    }

    public void Raise()
    {
        if (Handle != IntPtr.Zero)
            SetWindowPos(Handle, _desktop ? HWND_BOTTOM : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    public void SetMoveMode(bool on)
    {
        MoveMode = on;
        Apply();
    }

    /// <summary>Прозорість і «кліки крізь» з налаштувань.</summary>
    public void Apply()
    {
        var s = _settings();
        Opacity = s.Opacity;
        if (Handle == IntPtr.Zero) return;
        var ex = GetWindowLong(Handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        ex = s.ClickThrough && !MoveMode ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        SetWindowLong(Handle, GWL_EXSTYLE, ex);
        Cursor = MoveMode || !s.Locked ? Cursors.SizeAll : Cursors.Arrow;
    }

    public void Show(FrameworkElement content)
    {
        // Ледь помітна підкладка в режимі переміщення, щоб було за що взятись і на «Напис без фону».
        var frame = new Border
        {
            Child = content,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(MoveMode ? 2 : 0),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x4F, 0xF0, 0xA8)),
            Background = MoveMode ? new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)) : Brushes.Transparent
        };
        Content = WithToolbar(frame);
        Apply();
        if (!IsVisible && !Suppressed) Show();
    }

    /// <summary>Кнопки на самій плашці чи віджеті, з'являються під мишкою: закріпити / відкріпити для редагування.</summary>
    private FrameworkElement WithToolbar(FrameworkElement body)
    {
        var s = _settings();
        var locked = s.Locked;
        var compact = s.Style is "mini" or "pill" or "text";
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        void Add(string glyph, string tip, string command)
        {
            var b = new Button
            {
                Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = compact ? 11 : 13 },
                ToolTip = tip, Style = (Style)Application.Current.Resources["Flat"], Padding = new Thickness(compact ? 4 : 7), Margin = new Thickness(1)
            };
            b.Click += (_, _) => _command(command);
            buttons.Children.Add(b);
        }
        if (locked) Add("\uE77A", "Відкріпити для редагування", "pin");
        else
        {
            Add("\uE738", "Менше", "smaller");
            Add("\uE710", "Більше", "bigger");
            Add("\uE790", "Інший стиль", "style");
            Add("\uE713", "Налаштування", "settings");
            Add("\uE718", "Закріпити", "pin");
        }
        var bar = new Border
        {
            Child = buttons, Padding = new Thickness(compact ? 1 : 3), CornerRadius = new CornerRadius(compact ? 9 : 12), Margin = new Thickness(compact ? 0 : 6),
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0D, 0x0F, 0x15)),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Visibility = IsMouseOver ? Visibility.Visible : Visibility.Hidden   // Hidden, щоб вікно не стрибало
        };
        var outline = new System.Windows.Shapes.Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0x4F, 0xF0, 0xA8)), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
            RadiusX = 14, RadiusY = 14, IsHitTestVisible = false, Visibility = !locked && IsMouseOver ? Visibility.Visible : Visibility.Hidden
        };
        var area = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };   // ледь-ледь, щоб миша не «провалювалась» між елементами
        area.Children.Add(body);
        area.Children.Add(outline);
        FrameworkElement grid;
        if (compact)
        {
            // Дрібну плашку кнопки накрили б повністю, тому ставимо їх поруч: над нею, а у верхніх кутках — під нею.
            var below = s.Y is double y ? y < SystemParameters.WorkArea.Height / 2 : s.Corner is Corner.TopLeft or Corner.TopRight;
            var stack = new StackPanel();
            area.HorizontalAlignment = HorizontalAlignment.Right;
            stack.Children.Add(below ? area : bar);
            stack.Children.Add(below ? bar : area);
            grid = stack;
        }
        else
        {
            area.Children.Add(bar);
            grid = area;
        }
        grid.MouseEnter += (_, _) => { bar.Visibility = Visibility.Visible; if (!locked) outline.Visibility = Visibility.Visible; };
        grid.MouseLeave += (_, _) => bar.Visibility = outline.Visibility = Visibility.Hidden;
        return grid;
    }

    // Власне перетягування: DragMove погано працює з вікнами, які не отримують фокус.
    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        if (_settings().Locked && !MoveMode) return;
        GetCursorPos(out _dragStart);
        _dragOrigin = new Point(Left, Top);
        _dragging = CaptureMouse();
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        GetCursorPos(out var now);
        var toDip = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var delta = toDip.Transform(new Point(now.X - _dragStart.X, now.Y - _dragStart.Y));
        Left = _dragOrigin.X + delta.X;
        Top = _dragOrigin.Y + delta.Y;
    }

    private void EndDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        if (Math.Abs(Left - _dragOrigin.X) < 1 && Math.Abs(Top - _dragOrigin.Y) < 1) return;
        var s = _settings();
        s.X = Left;
        s.Y = Top;
        _save();
    }

    public void Reposition()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var s = _settings();
        var wa = SystemParameters.WorkArea;
        const double m = 12;
        double x, y;
        if (s.X is double cx && s.Y is double cy)
        {
            double left = SystemParameters.VirtualScreenLeft, top = SystemParameters.VirtualScreenTop;
            x = Math.Clamp(cx, left, Math.Max(left, left + SystemParameters.VirtualScreenWidth - w));
            y = Math.Clamp(cy, top, Math.Max(top, top + SystemParameters.VirtualScreenHeight - h));
        }
        else
        {
            x = s.Corner is Corner.TopLeft or Corner.BottomLeft ? wa.Left + m : wa.Right - w - m;
            y = s.Corner is Corner.TopLeft or Corner.TopRight ? wa.Top + m : wa.Bottom - h - m;
        }
        if (Math.Abs(Left - x) > 0.5) Left = x;
        if (Math.Abs(Top - y) > 0.5) Top = y;
    }
}
