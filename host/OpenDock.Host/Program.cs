using System.Windows.Forms;
using OpenDock.Host.Hosting;
using OpenDock.Host.Tray;

namespace OpenDock.Host;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var headless = args.Contains("--headless");
        var app = HostApp.Build(args);

        if (headless)
        {
            app.Run();
            return 0;
        }

        app.StartAsync().GetAwaiter().GetResult();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var tray = new TrayContext(app);
        Application.Run(tray);
        app.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        return 0;
    }
}
