using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpenDock.Host.Actions;
using OpenDock.Host.Data;
using OpenDock.Host.Protocol;

namespace OpenDock.Host.Workspaces;

public sealed class WorkspaceRequest
{
    public string? Name { get; set; }
    public int Cols { get; set; } = 4;
    public int Rows { get; set; } = 4;
}

public sealed class WidgetRequest
{
    public string? Type { get; set; }
    public int Col { get; set; }
    public int Row { get; set; }
    public int ColSpan { get; set; } = 1;
    public int RowSpan { get; set; } = 1;
    public JsonElement? Config { get; set; }
}

public sealed class MoveWorkspaceRequest
{
    public string? Direction { get; set; }
}

public sealed record WorkspaceMutation(object? State, string? Error = null, bool NotFound = false)
{
    public static WorkspaceMutation Success(object state) => new(state);

    public static WorkspaceMutation Invalid(string error) => new(null, error);

    public static WorkspaceMutation Missing(string error) => new(null, error, true);
}

public sealed class WorkspaceService(IServiceScopeFactory scopeFactory, ActionService actions)
{
    private const int MinGrid = 1;
    private const int MaxGrid = 8;

    public async Task<object> GetSyncStateAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        return await BuildStateAsync(db);
    }

    public async Task<Widget?> GetWidgetAsync(string widgetId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        return await db.Widgets.AsNoTracking().FirstOrDefaultAsync(w => w.Id == widgetId);
    }

    public async Task<WorkspaceMutation> CreateWorkspaceAsync(WorkspaceRequest request)
    {
        var error = ValidateWorkspaceFields(request.Name, request.Cols, request.Rows, out var name);
        if (error is not null)
        {
            return WorkspaceMutation.Invalid(error);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var maxOrder = await db.Workspaces.Select(w => (int?)w.Order).MaxAsync() ?? -1;
        db.Workspaces.Add(new Workspace
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name!,
            Order = maxOrder + 1,
            Cols = request.Cols,
            Rows = request.Rows
        });
        await db.SaveChangesAsync();
        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    public async Task<WorkspaceMutation> UpdateWorkspaceAsync(string workspaceId, WorkspaceRequest request)
    {
        var error = ValidateWorkspaceFields(request.Name, request.Cols, request.Rows, out var name);
        if (error is not null)
        {
            return WorkspaceMutation.Invalid(error);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.Id == workspaceId);
        if (workspace is null)
        {
            return WorkspaceMutation.Missing("Workspace not found");
        }

        var widgets = await db.Widgets.Where(w => w.WorkspaceId == workspaceId).AsNoTracking().ToListAsync();
        if (widgets.Any(w => w.Col + w.ColSpan > request.Cols || w.Row + w.RowSpan > request.Rows))
        {
            return WorkspaceMutation.Invalid("Grid size is smaller than an existing widget; move or delete widgets first");
        }

        workspace.Name = name!;
        workspace.Cols = request.Cols;
        workspace.Rows = request.Rows;
        await db.SaveChangesAsync();
        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    public async Task<WorkspaceMutation> DeleteWorkspaceAsync(string workspaceId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var workspace = await db.Workspaces.FirstOrDefaultAsync(w => w.Id == workspaceId);
        if (workspace is null)
        {
            return WorkspaceMutation.Missing("Workspace not found");
        }

        var widgets = await db.Widgets.Where(w => w.WorkspaceId == workspaceId).ToListAsync();
        db.Widgets.RemoveRange(widgets);
        db.Workspaces.Remove(workspace);
        await db.SaveChangesAsync();

        var remaining = await db.Workspaces.OrderBy(w => w.Order).ToListAsync();
        for (var i = 0; i < remaining.Count; i++)
        {
            remaining[i].Order = i;
        }

        await db.SaveChangesAsync();
        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    public async Task<WorkspaceMutation> MoveWorkspaceAsync(string workspaceId, string? direction)
    {
        if (direction != "up" && direction != "down")
        {
            return WorkspaceMutation.Invalid("direction must be 'up' or 'down'");
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var ordered = await db.Workspaces.OrderBy(w => w.Order).ToListAsync();
        var index = ordered.FindIndex(w => w.Id == workspaceId);
        if (index < 0)
        {
            return WorkspaceMutation.Missing("Workspace not found");
        }

        var target = direction == "up" ? index - 1 : index + 1;
        if (target >= 0 && target < ordered.Count)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i].Order = i;
            }

            (ordered[index].Order, ordered[target].Order) = (ordered[target].Order, ordered[index].Order);
            await db.SaveChangesAsync();
        }

        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    public async Task<WorkspaceMutation> CreateWidgetAsync(string workspaceId, WidgetRequest request)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var workspace = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workspaceId);
        if (workspace is null)
        {
            return WorkspaceMutation.Missing("Workspace not found");
        }

        var siblings = await db.Widgets.Where(w => w.WorkspaceId == workspaceId).AsNoTracking().ToListAsync();
        var error = ValidateWidget(request, workspace, siblings, out var configJson);
        if (error is not null)
        {
            return WorkspaceMutation.Invalid(error);
        }

        db.Widgets.Add(new Widget
        {
            Id = Guid.NewGuid().ToString("N"),
            WorkspaceId = workspaceId,
            Type = request.Type!,
            Col = request.Col,
            Row = request.Row,
            ColSpan = request.ColSpan,
            RowSpan = request.RowSpan,
            ConfigJson = configJson!
        });
        await db.SaveChangesAsync();
        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    public async Task<WorkspaceMutation> UpdateWidgetAsync(string widgetId, WidgetRequest request)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var widget = await db.Widgets.FirstOrDefaultAsync(w => w.Id == widgetId);
        if (widget is null)
        {
            return WorkspaceMutation.Missing("Widget not found");
        }

        var workspace = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(w => w.Id == widget.WorkspaceId);
        if (workspace is null)
        {
            return WorkspaceMutation.Missing("Workspace not found");
        }

        var siblings = await db.Widgets.Where(w => w.WorkspaceId == widget.WorkspaceId && w.Id != widgetId).AsNoTracking().ToListAsync();
        var error = ValidateWidget(request, workspace, siblings, out var configJson);
        if (error is not null)
        {
            return WorkspaceMutation.Invalid(error);
        }

        widget.Type = request.Type!;
        widget.Col = request.Col;
        widget.Row = request.Row;
        widget.ColSpan = request.ColSpan;
        widget.RowSpan = request.RowSpan;
        widget.ConfigJson = configJson!;
        await db.SaveChangesAsync();
        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    public async Task<WorkspaceMutation> DeleteWidgetAsync(string widgetId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var widget = await db.Widgets.FirstOrDefaultAsync(w => w.Id == widgetId);
        if (widget is null)
        {
            return WorkspaceMutation.Missing("Widget not found");
        }

        db.Widgets.Remove(widget);
        await db.SaveChangesAsync();
        return WorkspaceMutation.Success(await BuildStateAsync(db));
    }

    private static string? ValidateWorkspaceFields(string? rawName, int cols, int rows, out string? name)
    {
        name = null;
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return "Name is required";
        }

        name = rawName.Trim();
        if (name.Length > 40)
        {
            return "Name must be at most 40 characters";
        }

        if (cols < MinGrid || cols > MaxGrid)
        {
            return $"Cols must be between {MinGrid} and {MaxGrid}";
        }

        if (rows < MinGrid || rows > MaxGrid)
        {
            return $"Rows must be between {MinGrid} and {MaxGrid}";
        }

        return null;
    }

    private string? ValidateWidget(WidgetRequest request, Workspace workspace, IReadOnlyList<Widget> others, out string? configJson)
    {
        configJson = null;
        if (request.Type is not ("command_button" or "tasks" or "calendar" or "timer"))
        {
            return "Type must be one of: command_button, tasks, calendar, timer";
        }

        if (request.Col < 0 || request.Row < 0)
        {
            return "col and row must be >= 0";
        }

        if (request.ColSpan < 1 || request.RowSpan < 1)
        {
            return "colSpan and rowSpan must be >= 1";
        }

        if (request.Col + request.ColSpan > workspace.Cols)
        {
            return $"Widget exceeds grid width ({workspace.Cols} columns)";
        }

        if (request.Row + request.RowSpan > workspace.Rows)
        {
            return $"Widget exceeds grid height ({workspace.Rows} rows)";
        }

        if (request.Config is not { ValueKind: JsonValueKind.Object } config)
        {
            return "config must be an object";
        }

        if (others.Any(w => RectsOverlap(request.Col, request.Row, request.ColSpan, request.RowSpan, w.Col, w.Row, w.ColSpan, w.RowSpan)))
        {
            return "Widget overlaps another widget";
        }

        if (request.Type == "command_button")
        {
            if (!actions.TryValidateWidgetConfig(config, out var actionError))
            {
                return actionError;
            }
        }
        else
        {
            var plannerError = ValidatePlannerWidgetConfig(request.Type, config);
            if (plannerError is not null)
            {
                return plannerError;
            }
        }

        configJson = JsonSerializer.Serialize(config, ProtocolJson.Options);
        return null;
    }

    private static string? ValidatePlannerWidgetConfig(string type, JsonElement config)
    {
        if (config.TryGetProperty("title", out var title) && title.ValueKind != JsonValueKind.Null
            && (title.ValueKind != JsonValueKind.String || title.GetString()!.Length > 40))
        {
            return "config.title must be a string of at most 40 characters";
        }

        switch (type)
        {
            case "tasks":
                if (config.TryGetProperty("filter", out var filter) && filter.ValueKind != JsonValueKind.Null)
                {
                    var value = filter.ValueKind == JsonValueKind.String ? filter.GetString() : null;
                    if (value is not ("pending" or "all"))
                    {
                        return "config.filter must be 'pending' or 'all'";
                    }
                }

                if (config.TryGetProperty("category", out var category) && category.ValueKind != JsonValueKind.Null
                    && (category.ValueKind != JsonValueKind.String || category.GetString()!.Length > 40))
                {
                    return "config.category must be a string of at most 40 characters";
                }

                return null;
            case "calendar":
                return null;
            case "timer":
                if (!config.TryGetProperty("seconds", out var secondsElement)
                    || secondsElement.ValueKind != JsonValueKind.Number
                    || !secondsElement.TryGetInt32(out var seconds)
                    || seconds < 1
                    || seconds > 86400)
                {
                    return "config.seconds must be an integer between 1 and 86400";
                }

                return null;
            default:
                return "Unsupported widget type";
        }
    }

    private static bool RectsOverlap(int colA, int rowA, int colSpanA, int rowSpanA, int colB, int rowB, int colSpanB, int rowSpanB)
    {
        return colA < colB + colSpanB && colA + colSpanA > colB
            && rowA < rowB + rowSpanB && rowA + rowSpanA > rowB;
    }

    private static async Task<object> BuildStateAsync(DockDbContext db)
    {
        var workspaces = await db.Workspaces.AsNoTracking().ToListAsync();
        var widgets = await db.Widgets.AsNoTracking().ToListAsync();

        var result = workspaces
            .OrderBy(w => w.Order)
            .Select(w => new
            {
                id = w.Id,
                name = w.Name,
                order = w.Order,
                cols = w.Cols,
                rows = w.Rows,
                widgets = widgets
                    .Where(x => x.WorkspaceId == w.Id)
                    .OrderBy(x => x.Row)
                    .ThenBy(x => x.Col)
                    .Select(x => new
                    {
                        id = x.Id,
                        type = x.Type,
                        col = x.Col,
                        row = x.Row,
                        colSpan = x.ColSpan,
                        rowSpan = x.RowSpan,
                        config = ParseConfig(x.ConfigJson)
                    })
                    .ToList()
            })
            .ToList();

        return new { workspaces = result };
    }

    private static JsonElement ParseConfig(string configJson)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson);
        return document.RootElement.Clone();
    }
}
