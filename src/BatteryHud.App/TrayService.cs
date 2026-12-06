using System.Drawing;
using System.Windows.Forms;

namespace BatteryHud.App;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _showItem;

    public TrayService(Action openSettings, Action<bool> setVisible, Func<bool> getVisible, Action scanNow, Action exit)
    {
        _showItem = new ToolStripMenuItem("Показувати плашку") { CheckOnClick = true };
        _showItem.Click += (_, _) => setVisible(_showItem.Checked);
        var menu = new ContextMenuStrip();
        menu.Items.Add(_showItem);
        menu.Items.Add("Налаштування…", null, (_, _) => openSettings());
        menu.Items.Add("Оновити зараз", null, (_, _) => scanNow());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Вийти", null, (_, _) => exit());
        menu.Opening += (_, _) => _showItem.Checked = getVisible();

        _icon = new NotifyIcon { Icon = MakeIcon(), Text = "Заряд пристроїв", Visible = true, ContextMenuStrip = menu };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) setVisible(!getVisible()); };
        _icon.DoubleClick += (_, _) => openSettings();
    }

    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var body = new Pen(Color.White, 2.5f);
            g.DrawRectangle(body, 3, 9, 22, 14);
            g.FillRectangle(Brushes.White, 26, 13, 3, 6);
            using var fill = new SolidBrush(Color.FromArgb(76, 209, 122));
            g.FillRectangle(fill, 6, 12, 14, 8);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose() { _icon.Visible = false; _icon.Dispose(); }
}
