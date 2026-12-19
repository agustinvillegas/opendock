using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpenDock.Host.Data;

namespace OpenDock.Host.Workspaces;

public sealed class WorkspaceService(IServiceScopeFactory scopeFactory)
{
    public async Task<object> GetSyncStateAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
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

    public async Task<Widget?> GetWidgetAsync(string widgetId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        return await db.Widgets.AsNoTracking().FirstOrDefaultAsync(w => w.Id == widgetId);
    }

    private static JsonElement ParseConfig(string configJson)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson);
        return document.RootElement.Clone();
    }
}
