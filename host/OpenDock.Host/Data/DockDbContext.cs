using Microsoft.EntityFrameworkCore;

namespace OpenDock.Host.Data;

public sealed class DockDbContext(DbContextOptions<DockDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Device>().HasKey(d => d.Id);
        modelBuilder.Entity<Device>().HasIndex(d => d.InstallId);
        modelBuilder.Entity<Device>().HasIndex(d => d.TokenHash);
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
