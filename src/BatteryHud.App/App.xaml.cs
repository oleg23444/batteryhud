using System.Windows;
using System.Windows.Threading;
using BatteryHud.Core;

namespace BatteryHud.App;

public partial class App : Application
{
    private const string MutexName = "BatteryHud.SingleInstance";
    private const string ShowEventName = "BatteryHud.ShowSettings";
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private AppConfig _cfg = null!;
    private ConfigStore _store = null!;
    private OverlayWindow _overlay = null!;
    private SettingsWindow? _settings;
    private TrayService _tray = null!;
    private readonly Scanner _scanner = new();
    private List<DeviceReading> _readings = new();
    private DispatcherTimer _timer = null!;
    private bool _scanning;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _mutex = new Mutex(true, MutexName, out bool first);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!first) { _showEvent.Set(); Shutdown(); return; }

        DispatcherUnhandledException += (_, ex) => ex.Handled = true;   // плашка не має падати через дрібницю

        _store = new ConfigStore(ConfigStore.DefaultPath);
        _cfg = _store.Load();
        _overlay = new OverlayWindow(_cfg, Save);
        _tray = new TrayService(OpenSettings, SetVisible, () => _cfg.OverlayVisible, () => _ = ScanAsync(), () => Shutdown());
        if (_cfg.Autostart) { try { Autostart.Apply(true); } catch { } }

        new Thread(() => { while (_showEvent.WaitOne()) Dispatcher.BeginInvoke(OpenSettings); }) { IsBackground = true }.Start();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_cfg.IntervalSeconds) };
        _timer.Tick += (_, _) => _ = ScanAsync();
        _timer.Start();

        _overlay.Render(OverlayModel.Build(_cfg, _readings, DateTime.Now));   // одразу показати збережене, не чекаючи сканування
        if (_cfg.OverlayVisible) _overlay.Show();
        _ = ScanAsync();
        if (_cfg.Devices.Count == 0 && !e.Args.Contains("--minimized")) OpenSettings();
    }

    private void Save() { try { _store.Save(_cfg); } catch { } }

    private void SetVisible(bool on)
    {
        _cfg.OverlayVisible = on;
        Changed();
    }

    /// <summary>Будь-яка зміна налаштувань: зберегти, перемалювати, застосувати.</summary>
    private void Changed()
    {
        _cfg.Normalize();
        Save();
        _timer.Interval = TimeSpan.FromSeconds(_cfg.IntervalSeconds);
        _overlay.ApplyStyles();
        _overlay.Render(OverlayModel.Build(_cfg, _readings, DateTime.Now));
        if (_cfg.OverlayVisible) { if (!_overlay.IsVisible) _overlay.Show(); _overlay.Raise(); }
        else if (_overlay.IsVisible) _overlay.Hide();
    }

    private async Task ScanAsync()
    {
        if (_scanning) return;
        _scanning = true;
        try
        {
            _readings = await _scanner.ScanAsync();
            Changed();
            _settings?.RebuildDevices();
        }
        finally { _scanning = false; }
    }

    private void OpenSettings()
    {
        _settings ??= new SettingsWindow(_cfg, Changed, () => _ = ScanAsync(), DiagnosticsAsync,
            () => _overlay.ResetPosition(), on => _overlay.SetDragMode(on));
        _settings.RebuildDevices();
        _settings.Show();
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    private async Task<string> DiagnosticsAsync()
    {
        var devices = await _scanner.DiagnoseAsync();
        return "Знайдено пристроїв із зарядом: " + _readings.Count +
            "\n" + string.Join("\n", _readings.Select(r => $"  {r.Name}: {(r.Percent is int p ? p + "%" : "заряд невідомий")}, {(r.Connected ? "підключено" : "не підключено")}")) +
            (_scanner.LastError.Length > 0 ? "\nПомилка: " + _scanner.LastError : "") +
            "\n\nСирий вивід сканера:\n" + (_scanner.LastRaw.Length > 0 ? _scanner.LastRaw : "(порожньо)") +
            "\n\nУсі пристрої (клас | назва | виробник | ID):\n" + (devices.Length > 0 ? devices : "(порожньо)");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { Save(); _tray?.Dispose(); } catch { }
        try { _mutex?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
