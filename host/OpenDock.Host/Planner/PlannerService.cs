using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OpenDock.Host.Data;

namespace OpenDock.Host.Planner;

public sealed class TaskRequest
{
    public string? Title { get; set; }
    public string? Notes { get; set; }
    public string? DueDate { get; set; }
    public string? Priority { get; set; }
    public string? Category { get; set; }
}

public sealed class TaskDoneRequest
{
    public bool Done { get; set; }
}

public sealed class EventRequest
{
    public string? Title { get; set; }
    public string? Date { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? Notes { get; set; }
}

public sealed record PlannerMutation(object? State, string? Error = null, bool NotFound = false)
{
    public static PlannerMutation Success(object state) => new(state);

    public static PlannerMutation Invalid(string error) => new(null, error);

    public static PlannerMutation Missing(string error) => new(null, error, true);
}

public sealed class PlannerService(IServiceScopeFactory scopeFactory)
{
    private static readonly string[] Priorities = ["low", "normal", "high"];

    public async Task<object> GetTasksAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        return await BuildTasksStateAsync(db);
    }

    public async Task<object> GetCalendarAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        return await BuildCalendarStateAsync(db);
    }

    public async Task<PlannerMutation> CreateTaskAsync(TaskRequest request)
    {
        var error = ValidateTask(request, out var fields);
        if (error is not null)
        {
            return PlannerMutation.Invalid(error);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        db.Tasks.Add(new TaskItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = fields.Title,
            Notes = fields.Notes,
            DueDate = fields.DueDate,
            Priority = fields.Priority,
            Category = fields.Category,
            Done = false,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return PlannerMutation.Success(await BuildTasksStateAsync(db));
    }

    public async Task<PlannerMutation> UpdateTaskAsync(string taskId, TaskRequest request)
    {
        var error = ValidateTask(request, out var fields);
        if (error is not null)
        {
            return PlannerMutation.Invalid(error);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var task = await db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId);
        if (task is null)
        {
            return PlannerMutation.Missing("Task not found");
        }

        task.Title = fields.Title;
        task.Notes = fields.Notes;
        task.DueDate = fields.DueDate;
        task.Priority = fields.Priority;
        task.Category = fields.Category;
        await db.SaveChangesAsync();
        return PlannerMutation.Success(await BuildTasksStateAsync(db));
    }

    public async Task<PlannerMutation> SetTaskDoneAsync(string taskId, bool done)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var task = await db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId);
        if (task is null)
        {
            return PlannerMutation.Missing("Task not found");
        }

        if (task.Done != done)
        {
            task.Done = done;
            task.CompletedAt = done ? DateTimeOffset.UtcNow : null;
            await db.SaveChangesAsync();
        }

        return PlannerMutation.Success(await BuildTasksStateAsync(db));
    }

    public async Task<PlannerMutation> DeleteTaskAsync(string taskId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var task = await db.Tasks.FirstOrDefaultAsync(t => t.Id == taskId);
        if (task is null)
        {
            return PlannerMutation.Missing("Task not found");
        }

        db.Tasks.Remove(task);
        await db.SaveChangesAsync();
        return PlannerMutation.Success(await BuildTasksStateAsync(db));
    }

    public async Task<PlannerMutation> CreateEventAsync(EventRequest request)
    {
        var error = ValidateEvent(request, out var fields);
        if (error is not null)
        {
            return PlannerMutation.Invalid(error);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        db.CalendarEvents.Add(new CalendarEvent
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = fields.Title,
            Date = fields.Date,
            StartTime = fields.StartTime,
            EndTime = fields.EndTime,
            Notes = fields.Notes,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        return PlannerMutation.Success(await BuildCalendarStateAsync(db));
    }

    public async Task<PlannerMutation> UpdateEventAsync(string eventId, EventRequest request)
    {
        var error = ValidateEvent(request, out var fields);
        if (error is not null)
        {
            return PlannerMutation.Invalid(error);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var calendarEvent = await db.CalendarEvents.FirstOrDefaultAsync(e => e.Id == eventId);
        if (calendarEvent is null)
        {
            return PlannerMutation.Missing("Event not found");
        }

        calendarEvent.Title = fields.Title;
        calendarEvent.Date = fields.Date;
        calendarEvent.StartTime = fields.StartTime;
        calendarEvent.EndTime = fields.EndTime;
        calendarEvent.Notes = fields.Notes;
        await db.SaveChangesAsync();
        return PlannerMutation.Success(await BuildCalendarStateAsync(db));
    }

    public async Task<PlannerMutation> DeleteEventAsync(string eventId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DockDbContext>();
        var calendarEvent = await db.CalendarEvents.FirstOrDefaultAsync(e => e.Id == eventId);
        if (calendarEvent is null)
        {
            return PlannerMutation.Missing("Event not found");
        }

        db.CalendarEvents.Remove(calendarEvent);
        await db.SaveChangesAsync();
        return PlannerMutation.Success(await BuildCalendarStateAsync(db));
    }

    private static string? ValidateTask(TaskRequest request, out TaskFields fields)
    {
        fields = default!;
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return "Title is required";
        }

        var title = request.Title.Trim();
        if (title.Length > 80)
        {
            return "Title must be at most 80 characters";
        }

        var notes = Clean(request.Notes);
        if (notes is not null && notes.Length > 500)
        {
            return "Notes must be at most 500 characters";
        }

        var dueDate = Clean(request.DueDate);
        if (dueDate is not null && !DateOnly.TryParseExact(dueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return "dueDate must use yyyy-MM-dd format";
        }

        var priority = Clean(request.Priority)?.ToLowerInvariant() ?? "normal";
        if (!Priorities.Contains(priority))
        {
            return "priority must be low, normal or high";
        }

        var category = Clean(request.Category);
        if (category is not null && category.Length > 40)
        {
            return "Category must be at most 40 characters";
        }

        fields = new TaskFields(title, notes, dueDate, priority, category);
        return null;
    }

    private static string? ValidateEvent(EventRequest request, out EventFields fields)
    {
        fields = default!;
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return "Title is required";
        }

        var title = request.Title.Trim();
        if (title.Length > 80)
        {
            return "Title must be at most 80 characters";
        }

        var date = Clean(request.Date);
        if (date is null || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return "date is required and must use yyyy-MM-dd format";
        }

        var startTime = Clean(request.StartTime);
        if (startTime is not null && !TimeOnly.TryParseExact(startTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return "startTime must use HH:mm format";
        }

        var endTime = Clean(request.EndTime);
        if (endTime is not null && !TimeOnly.TryParseExact(endTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return "endTime must use HH:mm format";
        }

        if (startTime is not null && endTime is not null && string.CompareOrdinal(endTime, startTime) < 0)
        {
            return "endTime must be after startTime";
        }

        var notes = Clean(request.Notes);
        if (notes is not null && notes.Length > 500)
        {
            return "Notes must be at most 500 characters";
        }

        fields = new EventFields(title, date, startTime, endTime, notes);
        return null;
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim();
    }

    private static async Task<object> BuildTasksStateAsync(DockDbContext db)
    {
        var tasks = await db.Tasks.AsNoTracking().ToListAsync();
        var result = tasks
            .OrderBy(t => t.Done)
            .ThenBy(t => t.DueDate is null ? 1 : 0)
            .ThenBy(t => t.DueDate, StringComparer.Ordinal)
            .ThenBy(t => PriorityRank(t.Priority))
            .ThenBy(t => t.CreatedAt)
            .Select(t => new
            {
                id = t.Id,
                title = t.Title,
                notes = t.Notes,
                dueDate = t.DueDate,
                priority = t.Priority,
                category = t.Category,
                done = t.Done,
                createdAt = t.CreatedAt,
                completedAt = t.CompletedAt
            })
            .ToList();
        return new { tasks = result };
    }

    private static async Task<object> BuildCalendarStateAsync(DockDbContext db)
    {
        var events = await db.CalendarEvents.AsNoTracking().ToListAsync();
        var result = events
            .OrderBy(e => e.Date, StringComparer.Ordinal)
            .ThenBy(e => e.StartTime ?? string.Empty, StringComparer.Ordinal)
            .Select(e => new
            {
                id = e.Id,
                title = e.Title,
                date = e.Date,
                startTime = e.StartTime,
                endTime = e.EndTime,
                notes = e.Notes,
                createdAt = e.CreatedAt
            })
            .ToList();
        return new { events = result };
    }

    private static int PriorityRank(string priority) => priority switch
    {
        "high" => 0,
        "normal" => 1,
        "low" => 2,
        _ => 3
    };

    private sealed record TaskFields(string Title, string? Notes, string? DueDate, string Priority, string? Category);

    private sealed record EventFields(string Title, string Date, string? StartTime, string? EndTime, string? Notes);
}
