using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenDock.Host.Protocol;

public static class ProtocolJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public sealed record Envelope(string? Type, string? Id, JsonElement? Payload);

public sealed record PendingPairingDto(
    string RequestId,
    string DeviceName,
    string DeviceModel,
    string AndroidVersion,
    string AppVersion,
    string Ip,
    DateTimeOffset RequestedAt,
    string State);

public sealed record DeviceDto(
    string Id,
    string Name,
    string? Model,
    string? AndroidVersion,
    string? LastIp,
    bool Revoked,
    bool Connected,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSeenAt);
