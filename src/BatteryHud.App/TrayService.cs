using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using BatteryHud.Core;

namespace BatteryHud.App;

/// <summary>Значок біля годинника: клік — налаштування, правий клік — швидке меню.</summary>
public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);

    public TrayService(App app, Action<string?> openSettings, Action exit)
    {
        ToolStripMenuItem Check(string text, bool value, Action<bool> set)
        {
            var item = new ToolStripMenuItem(text.Replace("&", "&&")) { CheckOnClick = true, Checked = value };
            item.Click += (_, _) => { set(item.Checked); app.ChangedFromMenu(); };
            return item;
        }

        _menu.Opening += (_, e) =>
        {
            var cfg = app.Config;
            _menu.Items.Clear();
            _menu.Items.Add(Check("Плашка поверх вікон", cfg.Overlay.Enabled, v => cfg.Overlay.Enabled = v));
            _menu.Items.Add(Check("Віджет на робочому столі", cfg.Widget.Enabled, v => cfg.Widget.Enabled = v));
            // Відкріпити = можна тягати: заодно вимикаємо «кліки крізь».
            void Pin(Surface s, bool pinned) { s.Locked = pinned; if (!pinned) s.ClickThrough = false; }
            _menu.Items.Add(Check("Закріпити плашку", cfg.Overlay.Locked, v => Pin(cfg.Overlay, v)));
            _menu.Items.Add(Check("Закріпити віджет", cfg.Widget.Locked, v => Pin(cfg.Widget, v)));
            var devices = new ToolStripMenuItem("Пристрої") { Enabled = cfg.Devices.Count > 0 };
            foreach (var (key, d) in cfg.Devices.OrderBy(x => x.Value.Order))
                devices.DropDownItems.Add(Check(d.CustomName ?? key, !d.Hidden, v => d.Hidden = !v));
            _menu.Items.Add(devices);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("Налаштування…", null, (_, _) => openSettings(null));
            _menu.Items.Add("Оновити зараз", null, (_, _) => app.Scan());
            _menu.Items.Add("Відгук або ідея…", null, (_, _) => openSettings("feedback"));
            _menu.Items.Add("GitHub ↗", null, (_, _) => UpdateService.OpenGitHub());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("Вийти", null, (_, _) => exit());
            e.Cancel = false;
        };
        _menu.Items.Add("Вийти", null, (_, _) => exit());   // щоб меню відкрилось і вперше

        Icon icon;
        try { icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application; }
        catch { icon = SystemIcons.Application; }
        _icon = new NotifyIcon { Icon = icon, Text = "Voltglance", Visible = true, ContextMenuStrip = _menu };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) openSettings(null); };
        _icon.BalloonTipClicked += (_, _) => openSettings(null);
    }

    /// <summary>Те саме меню по правому кліку на плашці чи віджеті.</summary>
    public void ShowMenu()
    {
        _menu.Show(Cursor.Position);
        SetForegroundWindow(_menu.Handle);   // інакше меню не закривається кліком повз нього
    }

    public void SetTooltip(IEnumerable<string> lines)
    {
        var text = string.Join("\n", lines);
        if (text.Length == 0) text = "Voltglance";
        _icon.Text = text.Length > 127 ? text[..126] + "…" : text;
    }

    public void Notify(string title, string text) => _icon.ShowBalloonTip(5000, title, text, ToolTipIcon.Warning);

    public void Dispose() { _icon.Visible = false; _icon.Dispose(); _menu.Dispose(); }
}
