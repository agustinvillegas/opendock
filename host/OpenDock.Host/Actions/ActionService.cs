using System.Text.Json;
using OpenDock.Host.Data;

namespace OpenDock.Host.Actions;

public sealed class ActionService(ILogger<ActionService> logger)
{
    private readonly Dictionary<string, IActionExecutor> _executors = new(StringComparer.Ordinal)
    {
        ["system.lock"] = new SystemLockAction(),
        ["volume.set"] = new VolumeSetAction(),
        ["application.launch"] = new ApplicationLaunchAction(),
        ["folder.open"] = new FolderOpenAction(),
        ["process.run"] = new ProcessRunAction()
    };

    public IReadOnlyCollection<string> Types => _executors.Keys;

    public bool TryValidateWidgetConfig(JsonElement config, out string? error)
    {
        error = null;
        if (config.ValueKind != JsonValueKind.Object)
        {
            error = "config must be an object";
            return false;
        }

        if (!config.TryGetProperty("label", out var label) || label.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(label.GetString()))
        {
            error = "config.label is required";
            return false;
        }

        if (label.GetString()!.Length > 40)
        {
            error = "config.label must be at most 40 characters";
            return false;
        }

        if (config.TryGetProperty("icon", out var icon) && icon.ValueKind != JsonValueKind.Null
            && (icon.ValueKind != JsonValueKind.String || icon.GetString()!.Length > 32))
        {
            error = "config.icon must be a string of at most 32 characters";
            return false;
        }

        if (!config.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.Object)
        {
            error = "config.action must be an object";
            return false;
        }

        return TryValidateAction(action, out error);
    }

    private bool TryValidateAction(JsonElement action, out string? error)
    {
        error = null;
        if (!action.TryGetProperty("type", out var typeElement) || typeElement.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(typeElement.GetString()))
        {
            error = "config.action.type is required";
            return false;
        }

        var type = typeElement.GetString()!;
        if (!_executors.TryGetValue(type, out var executor))
        {
            error = $"Unknown action type: {type}";
            return false;
        }

        JsonElement? parameters = null;
        if (action.TryGetProperty("params", out var paramsElement) && paramsElement.ValueKind != JsonValueKind.Null)
        {
            if (paramsElement.ValueKind != JsonValueKind.Object)
            {
                error = "config.action.params must be an object";
                return false;
            }

            parameters = paramsElement;
        }

        return executor.TryValidateParameters(parameters, out error);
    }

    public async Task<ActionOutcome> ExecuteWidgetAsync(Widget widget, CancellationToken cancellationToken = default)
    {
        string? type = null;
        JsonElement? parameters = null;

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(widget.ConfigJson) ? "{}" : widget.ConfigJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("action", out var action)
                && action.ValueKind == JsonValueKind.Object)
            {
                if (action.TryGetProperty("type", out var typeElement) && typeElement.ValueKind == JsonValueKind.String)
                {
                    type = typeElement.GetString();
                }

                if (action.TryGetProperty("params", out var paramsElement))
                {
                    parameters = paramsElement.Clone();
                }
            }
        }
        catch (JsonException ex)
        {
            return ActionOutcome.Failure($"Invalid widget config: {ex.Message}");
        }

        if (string.IsNullOrWhiteSpace(type))
        {
            return ActionOutcome.Failure("Widget has no action type");
        }

        if (!_executors.TryGetValue(type, out var executor))
        {
            return ActionOutcome.Failure($"Unknown action type: {type}");
        }

        try
        {
            var outcome = await executor.ExecuteAsync(parameters, cancellationToken);
            logger.LogInformation("Action {Type} => {Status} {Message}", type, outcome.Ok ? "success" : "error", outcome.Message);
            return outcome;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Action {Type} failed", type);
            return ActionOutcome.Failure(ex.Message);
        }
    }
}
