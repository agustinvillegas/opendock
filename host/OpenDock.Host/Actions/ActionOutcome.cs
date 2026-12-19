using System.Text.Json;

namespace OpenDock.Host.Actions;

public sealed record ActionOutcome(bool Ok, string? Message = null, string? Output = null, int? ExitCode = null)
{
    public static ActionOutcome Success(string? message = null, string? output = null, int? exitCode = null) => new(true, message, output, exitCode);

    public static ActionOutcome Failure(string message, string? output = null, int? exitCode = null) => new(false, message, output, exitCode);
}

public interface IActionExecutor
{
    string Type { get; }

    bool TryValidateParameters(JsonElement? parameters, out string? error);

    Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken);
}

internal static class ActionJson
{
    public static string? GetString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    public static bool GetBool(JsonElement obj, string name, bool defaultValue)
    {
        if (obj.TryGetProperty(name, out var value) && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False))
        {
            return value.GetBoolean();
        }

        return defaultValue;
    }

    public static bool TryGetStringArray(JsonElement obj, string name, out string[] values, out string? error)
    {
        values = [];
        error = null;
        if (!obj.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            error = $"Parameter '{name}' must be an array of strings";
            return false;
        }

        var list = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                error = $"Parameter '{name}' must be an array of strings";
                return false;
            }

            list.Add(item.GetString()!);
        }

        values = list.ToArray();
        return true;
    }
}
