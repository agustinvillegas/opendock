using OpenDock.Host.Realtime;
using OpenDock.Host.Workspaces;

namespace OpenDock.Host.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/status", (IConfiguration configuration, DockHub hub) =>
        {
            var port = configuration.GetValue("Server:Port", 5123);
            var configuredName = configuration["Server:Name"];
            var name = string.IsNullOrWhiteSpace(configuredName) ? Environment.MachineName : configuredName.Trim();
            return Results.Json(new
            {
                name,
                hub.ServerName,
                port,
                version = typeof(AdminEndpoints).Assembly.GetName().Version?.ToString() ?? "0.0.0"
            });
        });

        api.MapGet("/devices", async (DockHub hub) => Results.Json(await hub.GetDevicesAsync()));

        api.MapGet("/workspaces", async (WorkspaceService workspaces) => Results.Json(await workspaces.GetSyncStateAsync()));

        api.MapGet("/pairing/pending", (DockHub hub) => Results.Json(hub.GetPending()));

        api.MapPost("/pairing/pending/{requestId}/approve", async (string requestId, DockHub hub) =>
            await hub.ApprovePendingAsync(requestId)
                ? Results.Json(new { ok = true })
                : Results.NotFound(new { error = "not_pending" }));

        api.MapPost("/pairing/pending/{requestId}/reject", async (string requestId, DockHub hub) =>
            await hub.RejectPendingAsync(requestId)
                ? Results.Json(new { ok = true })
                : Results.NotFound(new { error = "not_pending" }));

        api.MapPost("/devices/{deviceId}/revoke", async (string deviceId, DockHub hub) =>
            await hub.RevokeDeviceAsync(deviceId)
                ? Results.Json(new { ok = true })
                : Results.NotFound(new { error = "not_found" }));
    }
}
