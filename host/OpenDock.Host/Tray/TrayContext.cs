using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using OpenDock.Host.Hosting;

namespace OpenDock.Host.Tray;

internal sealed class TrayContext : ApplicationContext
{
    private readonly NotifyIcon _icon;

    public TrayContext(WebApplication app)
    {
        var adminUrl = HostApp.AdminUrl(app);
        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "OpenDock"
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir admin", null, (_, _) => OpenBrowser(adminUrl));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) =>
        {
            _icon.Visible = false;
            ExitThread();
        });

        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => OpenBrowser(adminUrl);
        _icon.Visible = true;
    }

    private static void OpenBrowser(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _icon.Dispose();
        }

        base.Dispose(disposing);
    }
}
