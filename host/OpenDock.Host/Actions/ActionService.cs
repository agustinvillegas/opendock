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
