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

        api.MapPost("/workspaces", async (WorkspaceRequest request, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.CreateWorkspaceAsync(request), hub));

        api.MapPut("/workspaces/{workspaceId}", async (string workspaceId, WorkspaceRequest request, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.UpdateWorkspaceAsync(workspaceId, request), hub));

        api.MapDelete("/workspaces/{workspaceId}", async (string workspaceId, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.DeleteWorkspaceAsync(workspaceId), hub));

        api.MapPost("/workspaces/{workspaceId}/move", async (string workspaceId, MoveWorkspaceRequest request, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.MoveWorkspaceAsync(workspaceId, request.Direction), hub));

        api.MapPost("/workspaces/{workspaceId}/widgets", async (string workspaceId, WidgetRequest request, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.CreateWidgetAsync(workspaceId, request), hub));

        api.MapPut("/widgets/{widgetId}", async (string widgetId, WidgetRequest request, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.UpdateWidgetAsync(widgetId, request), hub));

        api.MapDelete("/widgets/{widgetId}", async (string widgetId, WorkspaceService workspaces, DockHub hub) =>
            await FinishAsync(await workspaces.DeleteWidgetAsync(widgetId), hub));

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

    private static async Task<IResult> FinishAsync(WorkspaceMutation result, DockHub hub)
    {
        if (result.Error is not null)
        {
            return result.NotFound
                ? Results.NotFound(new { error = result.Error })
                : Results.BadRequest(new { error = result.Error });
        }

        await hub.BroadcastSyncAsync();
        return Results.Json(result.State);
    }
}
