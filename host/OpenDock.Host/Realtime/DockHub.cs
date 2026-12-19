using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using OpenDock.Host.Actions;
using OpenDock.Host.Data;
using OpenDock.Host.Planner;
using OpenDock.Host.Protocol;
using OpenDock.Host.Workspaces;

namespace OpenDock.Host.Realtime;

public sealed class DockHub
{
    private const int MaxMessageBytes = 64 * 1024;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkspaceService _workspaceService;
    private readonly ActionService _actionService;
    private readonly PlannerService _plannerService;
    private readonly ILogger<DockHub> _logger;
    private readonly string _serverName;
    private readonly ConcurrentDictionary<string, Session> _sessions = new();
    private readonly ConcurrentDictionary<string, PendingPairing> _pending = new();
    private readonly ConcurrentDictionary<string, string> _deviceConnections = new();

    public DockHub(
        IServiceScopeFactory scopeFactory,
        WorkspaceService workspaceService,
        ActionService actionService,
        PlannerService plannerService,
        IConfiguration configuration,
        ILogger<DockHub> logger)
    {
        _scopeFactory = scopeFactory;
        _workspaceService = workspaceService;
        _actionService = actionService;
        _plannerService = plannerService;
        _logger = logger;
        var configuredName = configuration["Server:Name"];
        _serverName = string.IsNullOrWhiteSpace(configuredName) ? Environment.MachineName : configuredName.Trim();
    }

    public string ServerName => _serverName;

    public async Task HandleAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var session = new Session
        {
            ConnectionId = Guid.NewGuid().ToString("N"),
            Socket = socket,
            RemoteIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown"
        };

        _sessions[session.ConnectionId] = session;
        _logger.LogInformation("Socket connected {ConnectionId} from {Ip}", session.ConnectionId, session.RemoteIp);

        try
        {
            await ReceiveLoopAsync(session);
        }
        finally
        {
            _sessions.TryRemove(session.ConnectionId, out _);
            Cleanup(session);
            _logger.LogInformation("Socket disconnected {ConnectionId}", session.ConnectionId);
        }
    }

    public IReadOnlyList<PendingPairingDto> GetPending()
    {
        return _pending.Values
            .OrderBy(p => p.RequestedAt)
            .Select(p => new PendingPairingDto(
                p.RequestId,
                p.DeviceName,
                p.DeviceModel,
                p.AndroidVersion,
                p.AppVersion,
                p.Ip,
                p.RequestedAt,
                p.State))
            .ToList();
    }

    public async Task<IReadOnlyList<DeviceDto>> GetDevicesAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var devices = await db.Devices.AsNoTracking().ToListAsync();
        return devices.OrderByDescending(d => d.CreatedAt).Select(d => new DeviceDto(
            d.Id,
            d.Name,
            d.Model,
            d.AndroidVersion,
            d.LastIp,
            d.Revoked,
            _deviceConnections.ContainsKey(d.Id),
            d.CreatedAt,
            d.LastSeenAt)).ToList();
    }

    public Task BroadcastSyncAsync() => BroadcastToAuthenticatedAsync("sync_state", _workspaceService.GetSyncStateAsync);

    public Task BroadcastTasksAsync() => BroadcastToAuthenticatedAsync("tasks_state", _plannerService.GetTasksAsync);

    public Task BroadcastCalendarAsync() => BroadcastToAuthenticatedAsync("calendar_state", _plannerService.GetCalendarAsync);

    private async Task BroadcastToAuthenticatedAsync(string type, Func<Task<object>> getPayload)
    {
        var targets = _sessions.Values
            .Where(s => s.Authenticated && s.Socket.State == WebSocketState.Open)
            .ToList();
        if (targets.Count == 0)
        {
            return;
        }

        var payload = await getPayload();
        foreach (var session in targets)
        {
            await SendAsync(session, type, null, payload);
        }

        _logger.LogInformation("Broadcast {Type} to {Count} device(s)", type, targets.Count);
    }

    public async Task<bool> ApprovePendingAsync(string requestId)
    {
        if (!_pending.TryGetValue(requestId, out var pending) || pending.State != "requested")
        {
            return false;
        }

        if (!_sessions.TryGetValue(pending.ConnectionId, out var session) || session.Socket.State != WebSocketState.Open)
        {
            _pending.TryRemove(requestId, out _);
            return false;
        }

        pending.State = "awaiting_tablet";
        await SendAsync(session, "pairing_prompt", null, new { requestId, serverName = _serverName });
        _logger.LogInformation("Pairing {RequestId} approved on PC; waiting for tablet confirmation", requestId);
        return true;
    }

    public async Task<bool> RejectPendingAsync(string requestId)
    {
        if (!_pending.TryRemove(requestId, out var pending))
        {
            return false;
        }

        if (_sessions.TryGetValue(pending.ConnectionId, out var session))
        {
            session.PendingRequestId = null;
            await SendAsync(session, "pairing_rejected", null, new { reason = "rejected_by_pc" });
        }

        _logger.LogInformation("Pairing {RequestId} rejected on PC", requestId);
        return true;
    }

    public async Task<bool> RevokeDeviceAsync(string deviceId)
    {
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
            var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId);
            if (device is null)
            {
                return false;
            }

            device.Revoked = true;
            await db.SaveChangesAsync();
        }

        if (_deviceConnections.TryGetValue(deviceId, out var connectionId) && _sessions.TryGetValue(connectionId, out var session))
        {
            await SendAsync(session, "revoked", null, new { });
            try
            {
                if (session.Socket.State == WebSocketState.Open)
                {
                    await session.Socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "revoked", CancellationToken.None);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Error closing revoked socket");
            }
        }

        _logger.LogInformation("Device {DeviceId} revoked", deviceId);
        return true;
    }

    private async Task ReceiveLoopAsync(Session session)
    {
        var buffer = new byte[8192];
        using var message = new MemoryStream();

        while (session.Socket.State == WebSocketState.Open)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await session.Socket.ReceiveAsync(buffer, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Receive failed {ConnectionId}", session.ConnectionId);
                break;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                try
                {
                    await session.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                }
                catch (Exception)
                {
                }

                break;
            }

            if (result.MessageType != WebSocketMessageType.Text)
            {
                continue;
            }

            message.Write(buffer, 0, result.Count);
            if (message.Length > MaxMessageBytes)
            {
                try
                {
                    await session.Socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "message too big", CancellationToken.None);
                }
                catch (Exception)
                {
                }

                break;
            }

            if (!result.EndOfMessage)
            {
                continue;
            }

            var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            message.SetLength(0);
            await HandleMessageAsync(session, text);
        }
    }

    private async Task HandleMessageAsync(Session session, string text)
    {
        Envelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<Envelope>(text, ProtocolJson.Options);
        }
        catch (JsonException)
        {
            await SendErrorAsync(session, null, "bad_json", "Invalid JSON");
            return;
        }

        if (envelope?.Type is null)
        {
            await SendErrorAsync(session, envelope?.Id, "bad_request", "Missing message type");
            return;
        }

        switch (envelope.Type)
        {
            case "ping":
                await HandlePingAsync(session, envelope);
                break;
            case "pairing_request":
                await HandlePairingRequestAsync(session, envelope);
                break;
            case "pairing_confirm":
                await HandlePairingConfirmAsync(session, envelope);
                break;
            case "auth":
                await HandleAuthAsync(session, envelope);
                break;
            case "sync_request":
                await HandleSyncRequestAsync(session, envelope);
                break;
            case "execute_action":
                await HandleExecuteActionAsync(session, envelope);
                break;
            case "tasks_request":
                await HandleTasksRequestAsync(session, envelope);
                break;
            case "calendar_request":
                await HandleCalendarRequestAsync(session, envelope);
                break;
            case "task_set_done":
                await HandleTaskSetDoneAsync(session, envelope);
                break;
            case "task_delete":
                await HandleTaskDeleteAsync(session, envelope);
                break;
            case "event_delete":
                await HandleEventDeleteAsync(session, envelope);
                break;
            default:
                if (!session.Authenticated)
                {
                    await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
                }
                else
                {
                    await SendErrorAsync(session, envelope.Id, "unknown_type", $"Unknown message type: {envelope.Type}");
                }

                break;
        }
    }

    private async Task HandlePingAsync(Session session, Envelope envelope)
    {
        long ts = 0;
        var payload = envelope.Payload;
        if (payload is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("ts", out var value) && value.TryGetInt64(out var parsed))
        {
            ts = parsed;
        }

        await SendAsync(session, "pong", envelope.Id, new { ts });
    }

    private async Task HandlePairingRequestAsync(Session session, Envelope envelope)
    {
        if (session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "already_authenticated", "Already authenticated");
            return;
        }

        var installId = GetString(envelope.Payload, "installId")?.Trim();
        var deviceName = GetString(envelope.Payload, "deviceName")?.Trim();
        if (string.IsNullOrWhiteSpace(installId) || string.IsNullOrWhiteSpace(deviceName) || installId.Length > 128 || deviceName.Length > 64)
        {
            await SendErrorAsync(session, envelope.Id, "invalid_pairing_request", "installId and deviceName are required");
            return;
        }

        if (session.PendingRequestId is { } previous)
        {
            _pending.TryRemove(previous, out _);
        }

        var requestId = Guid.NewGuid().ToString("N");
        var pending = new PendingPairing(
            requestId,
            session.ConnectionId,
            installId,
            deviceName,
            Clip(GetString(envelope.Payload, "deviceModel"), 64),
            Clip(GetString(envelope.Payload, "androidVersion"), 32),
            Clip(GetString(envelope.Payload, "appVersion"), 32),
            session.RemoteIp,
            DateTimeOffset.UtcNow);

        _pending[requestId] = pending;
        session.PendingRequestId = requestId;
        await SendAsync(session, "pairing_pending", envelope.Id, new { requestId });
        _logger.LogInformation("Pairing requested by {Device} from {Ip}: {RequestId}", deviceName, session.RemoteIp, requestId);
    }

    private async Task HandlePairingConfirmAsync(Session session, Envelope envelope)
    {
        var requestId = GetString(envelope.Payload, "requestId");
        var accept = GetBool(envelope.Payload, "accept");
        if (string.IsNullOrWhiteSpace(requestId) || !_pending.TryGetValue(requestId, out var pending) || pending.ConnectionId != session.ConnectionId)
        {
            await SendErrorAsync(session, envelope.Id, "unknown_pairing", "Pairing request not found");
            return;
        }

        if (!accept)
        {
            _pending.TryRemove(requestId, out _);
            session.PendingRequestId = null;
            await SendAsync(session, "pairing_rejected", envelope.Id, new { reason = "rejected_by_tablet" });
            _logger.LogInformation("Pairing {RequestId} rejected on tablet", requestId);
            return;
        }

        if (pending.State != "awaiting_tablet")
        {
            await SendErrorAsync(session, envelope.Id, "not_approved", "Pairing must be approved on the PC first");
            return;
        }

        string token;
        string deviceId;
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
            var device = await db.Devices.FirstOrDefaultAsync(d => d.InstallId == pending.InstallId);
            var now = DateTimeOffset.UtcNow;
            token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

            if (device is null)
            {
                device = new Device
                {
                    Id = Guid.NewGuid().ToString("N"),
                    InstallId = pending.InstallId,
                    CreatedAt = now
                };
                db.Devices.Add(device);
            }

            device.Name = pending.DeviceName;
            device.Model = pending.DeviceModel;
            device.AndroidVersion = pending.AndroidVersion;
            device.LastIp = pending.Ip;
            device.TokenHash = HashToken(token);
            device.Revoked = false;
            device.LastSeenAt = now;
            await db.SaveChangesAsync();
            deviceId = device.Id;
        }

        _pending.TryRemove(requestId, out _);
        session.PendingRequestId = null;
        session.DeviceId = deviceId;
        _deviceConnections[deviceId] = session.ConnectionId;

        await SendAsync(session, "pairing_accepted", envelope.Id, new
        {
            deviceId,
            token,
            serverName = _serverName,
            protocol = 1
        });

        _logger.LogInformation("Device paired: {Device} ({DeviceId})", pending.DeviceName, deviceId);
    }

    private async Task HandleAuthAsync(Session session, Envelope envelope)
    {
        var token = GetString(envelope.Payload, "token");
        if (string.IsNullOrWhiteSpace(token))
        {
            await SendAsync(session, "auth_error", envelope.Id, new { reason = "invalid_token" });
            return;
        }

        var hash = HashToken(token);
        Device? device;
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
            device = await db.Devices.FirstOrDefaultAsync(d => d.TokenHash == hash);
            if (device is not null && !device.Revoked)
            {
                device.LastSeenAt = DateTimeOffset.UtcNow;
                device.LastIp = session.RemoteIp;
                await db.SaveChangesAsync();
            }
        }

        if (device is null)
        {
            await SendAsync(session, "auth_error", envelope.Id, new { reason = "invalid_token" });
            return;
        }

        if (device.Revoked)
        {
            await SendAsync(session, "auth_error", envelope.Id, new { reason = "revoked" });
            return;
        }

        if (session.DeviceId is { } previousDevice && previousDevice != device.Id
            && _deviceConnections.TryGetValue(previousDevice, out var previousConnection) && previousConnection == session.ConnectionId)
        {
            _deviceConnections.TryRemove(previousDevice, out _);
        }

        session.DeviceId = device.Id;
        _deviceConnections[device.Id] = session.ConnectionId;
        await SendAsync(session, "auth_ok", envelope.Id, new
        {
            deviceId = device.Id,
            serverName = _serverName,
            protocol = 1
        });

        _logger.LogInformation("Device authenticated: {Device} ({DeviceId}) from {Ip}", device.Name, device.Id, session.RemoteIp);
    }

    private async Task HandleSyncRequestAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        var state = await _workspaceService.GetSyncStateAsync();
        await SendAsync(session, "sync_state", envelope.Id, state);
    }

    private async Task HandleExecuteActionAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        var widgetId = GetString(envelope.Payload, "widgetId");
        if (string.IsNullOrWhiteSpace(widgetId))
        {
            await SendErrorAsync(session, envelope.Id, "bad_request", "widgetId is required");
            return;
        }

        var widget = await _workspaceService.GetWidgetAsync(widgetId);
        if (widget is null)
        {
            await SendAsync(session, "action_result", envelope.Id, new
            {
                widgetId,
                status = "error",
                message = "Widget not found"
            });
            return;
        }

        if (widget.Type != "command_button")
        {
            await SendAsync(session, "action_result", envelope.Id, new
            {
                widgetId,
                status = "error",
                message = $"Widget type '{widget.Type}' cannot execute actions"
            });
            return;
        }

        var messageId = envelope.Id;
        _ = Task.Run(async () =>
        {
            try
            {
                var outcome = await _actionService.ExecuteWidgetAsync(widget);
                await SendAsync(session, "action_result", messageId, new
                {
                    widgetId,
                    status = outcome.Ok ? "success" : "error",
                    message = outcome.Message,
                    output = outcome.Output,
                    exitCode = outcome.ExitCode
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Action execution crashed for widget {WidgetId}", widgetId);
                await SendAsync(session, "action_result", messageId, new
                {
                    widgetId,
                    status = "error",
                    message = "Action execution failed"
                });
            }
        });
    }

    private async Task HandleTasksRequestAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        await SendAsync(session, "tasks_state", envelope.Id, await _plannerService.GetTasksAsync());
    }

    private async Task HandleCalendarRequestAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        await SendAsync(session, "calendar_state", envelope.Id, await _plannerService.GetCalendarAsync());
    }

    private async Task HandleTaskSetDoneAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        var taskId = GetString(envelope.Payload, "taskId");
        if (string.IsNullOrWhiteSpace(taskId))
        {
            await SendErrorAsync(session, envelope.Id, "bad_request", "taskId is required");
            return;
        }

        var result = await _plannerService.SetTaskDoneAsync(taskId, GetBool(envelope.Payload, "done"));
        if (result.Error is not null)
        {
            await SendErrorAsync(session, envelope.Id, result.NotFound ? "not_found" : "bad_request", result.Error);
            return;
        }

        await BroadcastTasksAsync();
    }

    private async Task HandleTaskDeleteAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        var taskId = GetString(envelope.Payload, "taskId");
        if (string.IsNullOrWhiteSpace(taskId))
        {
            await SendErrorAsync(session, envelope.Id, "bad_request", "taskId is required");
            return;
        }

        var result = await _plannerService.DeleteTaskAsync(taskId);
        if (result.Error is not null)
        {
            await SendErrorAsync(session, envelope.Id, result.NotFound ? "not_found" : "bad_request", result.Error);
            return;
        }

        await BroadcastTasksAsync();
    }

    private async Task HandleEventDeleteAsync(Session session, Envelope envelope)
    {
        if (!session.Authenticated)
        {
            await SendErrorAsync(session, envelope.Id, "unauthenticated", "Authenticate first");
            return;
        }

        var eventId = GetString(envelope.Payload, "eventId");
        if (string.IsNullOrWhiteSpace(eventId))
        {
            await SendErrorAsync(session, envelope.Id, "bad_request", "eventId is required");
            return;
        }

        var result = await _plannerService.DeleteEventAsync(eventId);
        if (result.Error is not null)
        {
            await SendErrorAsync(session, envelope.Id, result.NotFound ? "not_found" : "bad_request", result.Error);
            return;
        }

        await BroadcastCalendarAsync();
    }

    private void Cleanup(Session session)
    {
        if (session.PendingRequestId is { } requestId
            && _pending.TryGetValue(requestId, out var pending)
            && pending.ConnectionId == session.ConnectionId)
        {
            _pending.TryRemove(requestId, out _);
        }

        if (session.DeviceId is { } deviceId
            && _deviceConnections.TryGetValue(deviceId, out var connectionId)
            && connectionId == session.ConnectionId)
        {
            _deviceConnections.TryRemove(deviceId, out _);
        }
    }

    private Task SendErrorAsync(Session session, string? id, string code, string message)
    {
        return SendAsync(session, "error", id, new { code, message });
    }

    private async Task SendAsync(Session session, string type, string? id, object? payload)
    {
        if (session.Socket.State != WebSocketState.Open)
        {
            return;
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { type, id, payload }, ProtocolJson.Options);
        await session.SendLock.WaitAsync();
        try
        {
            if (session.Socket.State == WebSocketState.Open)
            {
                await session.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Send failed {ConnectionId}", session.ConnectionId);
        }
        finally
        {
            session.SendLock.Release();
        }
    }

    private static string? GetString(JsonElement? payload, string name)
    {
        if (payload is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }

    private static bool GetBool(JsonElement? payload, string name)
    {
        if (payload is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var value)
            && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False))
        {
            return value.GetBoolean();
        }

        return false;
    }

    private static string Clip(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private sealed class Session
    {
        public required string ConnectionId { get; init; }
        public required WebSocket Socket { get; init; }
        public required string RemoteIp { get; init; }
        public SemaphoreSlim SendLock { get; } = new(1, 1);
        public string? DeviceId { get; set; }
        public string? PendingRequestId { get; set; }
        public bool Authenticated => DeviceId is not null;
    }
}

public sealed class PendingPairing(
    string requestId,
    string connectionId,
    string installId,
    string deviceName,
    string deviceModel,
    string androidVersion,
    string appVersion,
    string ip,
    DateTimeOffset requestedAt)
{
    public string RequestId { get; } = requestId;
    public string ConnectionId { get; } = connectionId;
    public string InstallId { get; } = installId;
    public string DeviceName { get; } = deviceName;
    public string DeviceModel { get; } = deviceModel;
    public string AndroidVersion { get; } = androidVersion;
    public string AppVersion { get; } = appVersion;
    public string Ip { get; } = ip;
    public DateTimeOffset RequestedAt { get; } = requestedAt;
    public string State { get; set; } = "requested";
}
