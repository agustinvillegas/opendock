using Microsoft.EntityFrameworkCore;

namespace OpenDock.Host.Data;

public sealed class DockDbContext(DbContextOptions<DockDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Widget> Widgets => Set<Widget>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Device>().HasKey(d => d.Id);
        modelBuilder.Entity<Device>().HasIndex(d => d.InstallId);
        modelBuilder.Entity<Device>().HasIndex(d => d.TokenHash);

        modelBuilder.Entity<Workspace>().HasKey(w => w.Id);
        modelBuilder.Entity<Widget>().HasKey(w => w.Id);
        modelBuilder.Entity<Widget>().HasIndex(w => w.WorkspaceId);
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
