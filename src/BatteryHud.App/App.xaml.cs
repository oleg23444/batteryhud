using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using BatteryHud.Core;
using Microsoft.Win32;

namespace BatteryHud.App;

public partial class App : Application, ISettingsHost
{
    private const string MutexName = "BatteryHud.SingleInstance";
    private const string ShowEventName = "BatteryHud.ShowSettings";
    private const string QuitEventName = "BatteryHud.Quit";
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private AppConfig _cfg = null!;
    private ConfigStore _store = null!;
    private SurfaceWindow? _overlay, _widget;
    private SettingsWindow? _settings;
    private TrayService _tray = null!;
    private readonly Scanner _scanner = new();
    private readonly LowNotifier _notifier = new();
    private List<DeviceReading> _readings = new();
    private List<DeviceView> _views = new();
    private DispatcherTimer _scanTimer = null!, _saveTimer = null!, _keepTimer = null!;
    private bool _scanning, _animating, _exiting, _hotkeyOn;
    private bool _searching = true;   // перше сканування ще не закінчилось: плашка про це каже
    private readonly DrainEstimator _drain = new();
    private HwndSource? _messages;

    private const int WM_HOTKEY = 0x0312, HotkeyId = 1;
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    public string TimeLeft(string key) => DrainEstimator.Describe(_drain.HoursLeft(key));

    public AppConfig Config => _cfg;
    public string Version => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _mutex = new Mutex(true, MutexName, out var first);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        if (!first)
        {
            // «--quit» від установника: працюючу копію просимо закритись самій, щоб вона встигла зберегти налаштування.
            (e.Args.Contains("--quit") ? quit : _showEvent).Set();
            Shutdown();
            return;
        }
        if (e.Args.Contains("--quit")) { Shutdown(); return; }

        DispatcherUnhandledException += (_, ex) => ex.Handled = true;   // плашка не має падати через дрібницю

        _store = new ConfigStore(ConfigStore.DefaultPath);
        var firstRun = !File.Exists(ConfigStore.DefaultPath);
        _cfg = _store.Load();
        AppTheme.Apply(_cfg.AppTheme);
        if (_cfg.Autostart) { try { Autostart.Apply(true); } catch { } }   // оновлює шлях після встановлення

        _tray = new TrayService(this, page => OpenSettings(page), () => Shutdown());

        // Налаштування пишемо на диск із затримкою, щоб повзунки не смикали його на кожному кроці.
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Save(); };
        _scanTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_cfg.IntervalSeconds) };
        _scanTimer.Tick += (_, _) => Scan();
        _scanTimer.Start();
        _keepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _keepTimer.Tick += (_, _) => Keep();
        _keepTimer.Start();

        SystemEvents.PowerModeChanged += OnPowerChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        new Thread(() => { while (_showEvent.WaitOne()) Dispatcher.BeginInvoke(() => OpenSettings()); }) { IsBackground = true }.Start();
        new Thread(() => { quit.WaitOne(); Dispatcher.BeginInvoke(() => Shutdown()); }) { IsBackground = true }.Start();

        // Невидиме вікно лише для гарячої клавіші Ctrl+Alt+B (показати/сховати плашку).
        _messages = new HwndSource(new HwndSourceParameters("BatteryHudKeys") { Width = 0, Height = 0, WindowStyle = 0 });
        _messages.AddHook(OnMessage);
        ApplyHotkey();

        Refresh();
        Scan();
        if (firstRun || e.Args.Contains("--settings")) OpenSettings();

        // Раз на добу (перша перевірка через хвилину після старту) питаємо GitHub, чи є нова версія.
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(24);
            if (_cfg.CheckUpdates) await CheckForUpdateAsync();
        };
        _updateTimer.Start();
    }

    private DispatcherTimer _updateTimer = null!;
    private Version? _announced;

    private async Task CheckForUpdateAsync()
    {
        var r = await UpdateService.LatestAsync();
        if (r is null || !UpdateCheck.TryParseVersion(Version, out var cur) || !UpdateCheck.IsNewer(r.Version, cur) || r.Version == _announced) return;
        _announced = r.Version;
        _tray.Notify("Є оновлення Voltglance", $"Версія {r.Version.ToString(3)}. Натисни, щоб відкрити налаштування → Програма → Оновлення.");
    }

    private void Save() { try { _store.Save(_cfg); } catch { } }

    private bool ShouldAnimate() => _cfg.Animations &&
        !(_cfg.PauseAnimationsOnBattery && System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline);

    /// <summary>Будь-яка зміна налаштувань: перемалювати й (трохи згодом) зберегти.</summary>
    public void Changed()
    {
        _cfg.Normalize();
        _saveTimer.Stop();
        _saveTimer.Start();
        _scanTimer.Interval = TimeSpan.FromSeconds(_cfg.IntervalSeconds);
        ApplyHotkey();
        Refresh();
    }

    private void ApplyHotkey()
    {
        if (_messages is null || _cfg.Hotkey == _hotkeyOn) return;
        const uint alt = 1, control = 2, noRepeat = 0x4000;
        if (_cfg.Hotkey) _hotkeyOn = RegisterHotKey(_messages.Handle, HotkeyId, alt | control | noRepeat, 'B');
        else { UnregisterHotKey(_messages.Handle, HotkeyId); _hotkeyOn = false; }
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_HOTKEY && w == HotkeyId)
        {
            _cfg.Overlay.Enabled = !_cfg.Overlay.Enabled;
            ChangedFromMenu();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void SurfaceCommand(bool desktop, string command)
    {
        var s = desktop ? _cfg.Widget : _cfg.Overlay;
        switch (command)
        {
            case "pin": s.Locked = !s.Locked; break;
            case "bigger": s.Scale += 0.1; break;
            case "smaller": s.Scale -= 0.1; break;
            case "style":
                var i = Array.FindIndex(Styles.All, x => x.Id == s.Style);
                s.UseStyle(Styles.All[(i + 1) % Styles.All.Length].Id);
                break;
            case "settings": OpenSettings(); return;
        }
        // Перемальовуємо після того, як натиснута кнопка відпрацює.
        Dispatcher.BeginInvoke(ChangedFromMenu);
    }

    public void ChangedFromMenu()
    {
        Changed();
        _settings?.Refresh();
    }

    private void Refresh()
    {
        _views = DeviceViews.Build(_cfg, _readings, DateTime.Now);
        _animating = ShouldAnimate();
        _overlay = Draw(_overlay, _cfg.Overlay, desktop: false);
        _widget = Draw(_widget, _cfg.Widget, desktop: true);
    }

    private SurfaceWindow? Draw(SurfaceWindow? window, Surface s, bool desktop)
    {
        var moving = window?.MoveMode == true;
        if (!s.Enabled && !moving) { window?.Close(); return null; }
        if (window is null)
        {
            window = new SurfaceWindow(desktop, () => desktop ? _cfg.Widget : _cfg.Overlay, () => { Save(); _settings?.DevicesChanged(); },
                command => SurfaceCommand(desktop, command));
            window.MouseRightButtonUp += (_, _) => _tray.ShowMenu();
            var created = window;
            // Провідник перезапустився й забрав віджет із собою — створимо знову при наступній перевірці.
            window.Closed += (_, _) =>
            {
                if (_overlay == created) _overlay = null;
                if (_widget == created) _widget = null;
            };
        }
        window.Show(Renderer.Build(s, _cfg, _views, _animating, _searching));
        return window;
    }

    private void Keep()
    {
        if (_exiting) return;
        if (_cfg.Overlay.Enabled && _overlay is null || _cfg.Widget.Enabled && _widget is null) Refresh();
        if (_overlay is not null)
        {
            // 2 — повноекранна програма, 3 — повноекранна гра, 4 — презентація.
            _overlay.Suppressed = _cfg.HideInFullscreen && SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4;
            if (!_overlay.Suppressed) _overlay.Raise();
        }
    }

    public async void Scan()
    {
        if (_scanning || _exiting) return;
        _scanning = true;
        try
        {
            _readings = await _scanner.ScanAsync(_cfg.AirPods);
            var first = _searching;
            _searching = false;
            var views = DeviceViews.Build(_cfg, _readings, DateTime.Now);
            foreach (var v in views.Where(v => v.Connected && v.Percent is not null))
                _drain.Add(v.Key, v.Percent!.Value, v.Charging, DateTime.Now);
            _tray.SetTooltip(views.Where(v => v.Connected).Select(v => $"{v.Title}: {v.Text(true)} {TimeLeft(v.Key)}".TrimEnd()));
            // Перемальовуємо тільки коли щось змінилось — не гріємо процесор даремно.
            if (first || !views.SequenceEqual(_views) || ShouldAnimate() != _animating)
            {
                Refresh();
                Save();
                _settings?.DevicesChanged();
            }
            if (_cfg.Notify)
                foreach (var v in _notifier.Check(views, _cfg.LowPercent)) _tray.Notify("Низький заряд", $"{v.Title}: {v.Percent}%");
            if (_cfg.NotifyFull)
                foreach (var v in _notifier.CheckFull(views, _cfg.FullPercent)) _tray.Notify("Заряджено", $"{v.Title}: {v.Percent}% — можна відключати");
        }
        finally
        {
            _scanning = false;
            if (_searching) { _searching = false; Refresh(); }   // сканування не вдалось — не лишаємо напис «Шукаю»
        }
    }

    private void OnPowerChanged(object? sender, PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(() => { Refresh(); Scan(); });
    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { _overlay?.Reposition(); _widget?.Reposition(); });

    public void SetMoveMode(bool desktop, bool on)
    {
        var window = desktop ? _widget : _overlay;
        if (window is null)
        {
            if (!on) return;
            (desktop ? _cfg.Widget : _cfg.Overlay).Enabled = true;
            Changed();
            window = desktop ? _widget : _overlay;
        }
        window!.SetMoveMode(on);
        if (!on) Save();
        Refresh();
    }

    public void OpenSettings(string? page = null)
    {
        _settings ??= new SettingsWindow(this);
        if (page is not null) _settings.GoTo(page);
        else _settings.Refresh();
        _settings.Show();
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    public string OsText => $"Windows {Environment.OSVersion.Version}";

    /// <summary>Звіт для форми відгуку: без адрес Bluetooth, серійників і імені користувача.</summary>
    public (string Short, string Full) FeedbackReport()
    {
        var shown = _readings.ToList();
        var short_ = new System.Text.StringBuilder();
        short_.AppendLine($"Voltglance {Version}, {OsText}");
        short_.AppendLine("Показано: " + (shown.Count == 0 ? "нічого" : string.Join("; ", shown.Select(r => $"{Feedback.Redact(r.Name)} {(r.Percent is int p ? p + "%" : "?")}"))));
        var missing = Undetected.Find(_scanner.LastNodes, shown);
        if (missing.Count > 0) short_.AppendLine("Windows бачить, але без заряду:\n  " + string.Join("\n  ", missing));
        if (_scanner.LastError.Length > 0) short_.AppendLine("Помилка сканування: " + _scanner.LastError);
        short_.AppendLine("Миша-приймач: " + First(_scanner.MouseLog));
        short_.AppendLine("Bluetooth LE: " + First(_scanner.GattLog));
        short_.AppendLine("Геймпад: " + First(_scanner.GamepadLog));
        short_.AppendLine("AirPods: " + First(_scanner.AirPodsLog));
        var full = short_ + "\n--- Повний журнал ---\n" + Feedback.Redact(_scanner.MouseLog + "\n" + _scanner.GattLog + "\n" + _scanner.GamepadLog + "\n" + _scanner.AirPodsLog);
        return (short_.ToString().TrimEnd(), full);

        static string First(string log) => Feedback.Redact(log.Split('\n').FirstOrDefault() ?? "");
    }

    public Task<string> DiagnoseAsync()
    {
        var text = $"Voltglance {Version}, {DateTime.Now:dd.MM.yyyy HH:mm}\n" +
            string.Join("\n", _readings.Select(r => $"  {r.Name}: {(r.Percent is int p ? p + "%" : "заряд невідомий")}, {(r.Connected ? "підключено" : "не підключено")}")) +
            (_scanner.LastError.Length > 0 ? "\nПомилка: " + _scanner.LastError : "") +
            "\n\nМиша Attack Shark:\n" + _scanner.MouseLog +
            "\n\nAirPods:\n" + _scanner.AirPodsLog +
            "\n\nBluetooth LE (служба Battery):\n" + _scanner.GattLog +
            "\n\nГеймпади:\n" + _scanner.GamepadLog +
            "\n\nПристрої (назва | батарея | підключено | ID):\n" +
            string.Join("\n", _scanner.LastNodes.OrderBy(n => n.Name).Select(n => $"{n.Name} | {n.Battery} | {n.Connected} | {n.Id}"));
        var saved = ReportFile.Save(text, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        return Task.FromResult(saved is null ? text : $"Збережено у файл: {saved}\n\n{text}");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        _saveTimer?.Stop();
        if (_tray is not null)
        {
            SystemEvents.PowerModeChanged -= OnPowerChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            Save();
            _tray.Dispose();
            if (_hotkeyOn) UnregisterHotKey(_messages!.Handle, HotkeyId);
            _messages?.Dispose();
        }
        try { _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
