using OpenDock.Host.Planner;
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

        api.MapGet("/tasks", async (PlannerService planner) => Results.Json(await planner.GetTasksAsync()));

        api.MapPost("/tasks", async (TaskRequest request, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.CreateTaskAsync(request), hub.BroadcastTasksAsync));

        api.MapPut("/tasks/{taskId}", async (string taskId, TaskRequest request, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.UpdateTaskAsync(taskId, request), hub.BroadcastTasksAsync));

        api.MapPost("/tasks/{taskId}/done", async (string taskId, TaskDoneRequest request, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.SetTaskDoneAsync(taskId, request.Done), hub.BroadcastTasksAsync));

        api.MapDelete("/tasks/{taskId}", async (string taskId, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.DeleteTaskAsync(taskId), hub.BroadcastTasksAsync));

        api.MapGet("/calendar", async (PlannerService planner) => Results.Json(await planner.GetCalendarAsync()));

        api.MapPost("/calendar", async (EventRequest request, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.CreateEventAsync(request), hub.BroadcastCalendarAsync));

        api.MapPut("/calendar/{eventId}", async (string eventId, EventRequest request, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.UpdateEventAsync(eventId, request), hub.BroadcastCalendarAsync));

        api.MapDelete("/calendar/{eventId}", async (string eventId, PlannerService planner, DockHub hub) =>
            await FinishPlannerAsync(await planner.DeleteEventAsync(eventId), hub.BroadcastCalendarAsync));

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

    private static async Task<IResult> FinishPlannerAsync(PlannerMutation result, Func<Task> broadcast)
    {
        if (result.Error is not null)
        {
            return result.NotFound
                ? Results.NotFound(new { error = result.Error })
                : Results.BadRequest(new { error = result.Error });
        }

        await broadcast();
        return Results.Json(result.State);
    }
}
