using Microsoft.EntityFrameworkCore;

namespace OpenDock.Host.Data;

public sealed class DockDbContext(DbContextOptions<DockDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Widget> Widgets => Set<Widget>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Device>().HasKey(d => d.Id);
        modelBuilder.Entity<Device>().HasIndex(d => d.InstallId);
        modelBuilder.Entity<Device>().HasIndex(d => d.TokenHash);

        modelBuilder.Entity<Workspace>().HasKey(w => w.Id);
        modelBuilder.Entity<Widget>().HasKey(w => w.Id);
        modelBuilder.Entity<Widget>().HasIndex(w => w.WorkspaceId);

        modelBuilder.Entity<TaskItem>().ToTable("Tasks");
        modelBuilder.Entity<TaskItem>().HasKey(t => t.Id);
        modelBuilder.Entity<CalendarEvent>().ToTable("CalendarEvents");
        modelBuilder.Entity<CalendarEvent>().HasKey(e => e.Id);
    }
}

public sealed class Device
{
    public string Id { get; set; } = string.Empty;
    public string InstallId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string AndroidVersion { get; set; } = string.Empty;
    public string? LastIp { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public bool Revoked { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
}

public sealed class Workspace
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Order { get; set; }
    public int Cols { get; set; } = 4;
    public int Rows { get; set; } = 4;
}

public sealed class Widget
{
    public string Id { get; set; } = string.Empty;
    public string WorkspaceId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public int Col { get; set; }
    public int Row { get; set; }
    public int ColSpan { get; set; } = 1;
    public int RowSpan { get; set; } = 1;
    public string ConfigJson { get; set; } = "{}";
}

public sealed class TaskItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? DueDate { get; set; }
    public string Priority { get; set; } = "normal";
    public string? Category { get; set; }
    public bool Done { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class CalendarEvent
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
