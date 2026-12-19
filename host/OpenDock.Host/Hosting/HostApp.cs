using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using OpenDock.Host.Actions;
using OpenDock.Host.Data;
using OpenDock.Host.Discovery;
using OpenDock.Host.Endpoints;
using OpenDock.Host.Logging;
using OpenDock.Host.Planner;
using OpenDock.Host.Realtime;
using OpenDock.Host.Workspaces;

namespace OpenDock.Host.Hosting;

public static class HostApp
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        var dataDir = DataDirectory();
        Directory.CreateDirectory(dataDir);
        var logsDir = Path.Combine(dataDir, "logs");
        Directory.CreateDirectory(logsDir);

        builder.Logging.AddProvider(new FileLoggerProvider(Path.Combine(logsDir, "dock.log")));

        var port = builder.Configuration.GetValue("Server:Port", 5123);
        var bindAddress = builder.Configuration.GetValue("Server:BindAddress", "127.0.0.1")!;
        builder.WebHost.UseUrls($"http://{bindAddress}:{port}");

        var dbPath = Path.Combine(dataDir, "dock.db");
        builder.Services.AddDbContext<DockDbContext>(options => options.UseSqlite($"Data Source={dbPath}"));
        builder.Services.AddSingleton<DockHub>();
        builder.Services.AddSingleton<WorkspaceService>();
        builder.Services.AddSingleton<ActionService>();
        builder.Services.AddSingleton<PlannerService>();
        builder.Services.AddHostedService<DiscoveryResponder>();

        var app = builder.Build();

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
            DatabaseInitializer.Initialize(db, app.Logger);
        }

        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

        app.Use(async (context, next) =>
        {
            var remoteIp = context.Connection.RemoteIpAddress;
            var isLoopback = remoteIp is null || IPAddress.IsLoopback(remoteIp);
            if (isLoopback || context.Request.Path.StartsWithSegments("/ws"))
            {
                await next();
                return;
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        });

        app.Map("/ws", (HttpContext context, DockHub hub) => hub.HandleAsync(context));

        var adminDist = FindAdminDist();
        if (adminDist is not null)
        {
            var provider = new PhysicalFileProvider(adminDist);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = provider });
            app.Logger.LogInformation("Serving admin UI from {AdminDist}", adminDist);
        }
        else
        {
            app.Logger.LogInformation("Admin UI build not found; skipping static files");
        }

        app.MapGet("/health", () => Results.Json(new
        {
            status = "ok",
            name = "opendock",
            version = typeof(HostApp).Assembly.GetName().Version?.ToString() ?? "0.0.0",
            time = DateTimeOffset.UtcNow
        }));

        app.MapAdminEndpoints();

        return app;
    }

    public static string AdminUrl(WebApplication app)
    {
        var port = app.Configuration.GetValue("Server:Port", 5123);
        return $"http://localhost:{port}/";
    }

    public static string DataDirectory()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenDock");
    }

    private static string? FindAdminDist()
    {
        var configured = Environment.GetEnvironmentVariable("OPENDOCK_ADMIN_DIST");
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
        {
            return Path.GetFullPath(configured);
        }

        var bundled = Path.Combine(AppContext.BaseDirectory, "admin", "dist");
        if (File.Exists(Path.Combine(bundled, "index.html")))
        {
            return bundled;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "admin", "dist");
            if (File.Exists(Path.Combine(candidate, "index.html")))
            {
                return candidate;
            }
        }

        return null;
    }
}
