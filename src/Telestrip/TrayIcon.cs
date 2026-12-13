using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Telestrip;

/// <summary>The icon by the clock: the way in to everything when the strip is out of sight.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _listen, _strip, _hide, _powerPoint, _source, _startup;

    public TrayIcon(StripWindow strip)
    {
        var menu = new ContextMenuStrip();
        _source = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(_source);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Paste script", "Ctrl+Alt+P", strip.PasteScript));
        menu.Items.Add(Item("Open script file…", null, strip.OpenScriptFile));
        _powerPoint = Item("Follow PowerPoint notes", null, () => strip.FollowPowerPoint = !strip.FollowPowerPoint);
        menu.Items.Add(_powerPoint);
        menu.Items.Add(new ToolStripSeparator());
        _listen = Item("Start listening", "Ctrl+Alt+Space", strip.ToggleListening);
        _strip = Item("Show strip", "Ctrl+Alt+T", strip.ToggleStrip);
        _hide = Item("Hide from screen share", null, () => strip.HideFromCapture = !strip.HideFromCapture);
        menu.Items.Add(_listen);
        menu.Items.Add(_strip);
        menu.Items.Add(_hide);
        menu.Items.Add(new ToolStripSeparator());
        _startup = Item("Start with Windows", null, () => Startup.Enabled = !Startup.Enabled);
        menu.Items.Add(_startup);
        menu.Items.Add(Item("Quit Telestrip", null, strip.Close));
        menu.Opening += (_, _) => Refresh(strip);

        _icon = new NotifyIcon { Icon = AppIcon(), Text = "Telestrip", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) strip.ToggleStrip(); };
    }

    private static ToolStripMenuItem Item(string text, string? keys, Action action)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys };
        item.Click += (_, _) => action();
        return item;
    }

    private void Refresh(StripWindow strip)
    {
        _source.Text = strip.SourceLabel;
        _listen.Text = strip.IsListening ? "Stop listening" : "Start listening";
        _listen.Enabled = strip.VoiceAvailable;
        _strip.Checked = strip.IsVisible;
        _hide.Checked = strip.HideFromCapture;
        _powerPoint.Checked = strip.FollowPowerPoint;
        _startup.Checked = Startup.Enabled;
        _startup.Enabled = Startup.Installed;   // a dev build has nothing sensible to start
    }

    /// <summary>The exe's own icon (assets/telestrip.ico); a drawn fallback if it can't be read.</summary>
    private static Icon AppIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is not null && Icon.ExtractAssociatedIcon(exe) is { } icon) return icon;
        }
        catch (ArgumentException) { }
        return DrawIcon();
    }

    private static Icon DrawIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bar = new GraphicsPath();
            bar.AddArc(1, 6, 12, 12, 90, 180);
            bar.AddArc(19, 6, 12, 12, 270, 180);
            bar.CloseFigure();
            g.FillPath(Brushes.Black, bar);
            using var pen = new Pen(Color.FromArgb(0xE0, 0xE0, 0xE0), 2);
            g.DrawLine(pen, 7, 12, 22, 12);
            using var dot = new SolidBrush(Color.FromArgb(0x3D, 0xDC, 0x84));
            g.FillEllipse(dot, 20, 20, 10, 10);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
