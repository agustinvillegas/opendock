using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpenDock.Host.Protocol;

namespace OpenDock.Host.Data;

public static class DatabaseInitializer
{
    public static void Initialize(DockDbContext db, ILogger logger)
    {
        db.Database.EnsureCreated();

        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Workspaces" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Workspaces" PRIMARY KEY,
                "Name" TEXT NOT NULL,
                "Order" INTEGER NOT NULL,
                "Cols" INTEGER NOT NULL,
                "Rows" INTEGER NOT NULL
            )
            """);
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Widgets" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Widgets" PRIMARY KEY,
                "WorkspaceId" TEXT NOT NULL,
                "Type" TEXT NOT NULL,
                "Col" INTEGER NOT NULL,
                "Row" INTEGER NOT NULL,
                "ColSpan" INTEGER NOT NULL,
                "RowSpan" INTEGER NOT NULL,
                "ConfigJson" TEXT NOT NULL
            )
            """);
        db.Database.ExecuteSqlRaw("""CREATE INDEX IF NOT EXISTS "IX_Widgets_WorkspaceId" ON "Widgets" ("WorkspaceId")""");
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Tasks" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Tasks" PRIMARY KEY,
                "Title" TEXT NOT NULL,
                "Notes" TEXT NULL,
                "DueDate" TEXT NULL,
                "Category" TEXT NULL,
                "Done" INTEGER NOT NULL,
                "CreatedAt" TEXT NOT NULL,
                "CompletedAt" TEXT NULL
            )
            """);
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "CalendarEvents" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_CalendarEvents" PRIMARY KEY,
                "Title" TEXT NOT NULL,
                "Date" TEXT NOT NULL,
                "StartTime" TEXT NULL,
                "EndTime" TEXT NULL,
                "Notes" TEXT NULL,
                "CreatedAt" TEXT NOT NULL
            )
            """);

        var hasTaskPriority = db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM pragma_table_info('Tasks') WHERE name = 'Priority'")
            .AsEnumerable()
            .FirstOrDefault();
        if (hasTaskPriority > 0)
        {
            db.Database.ExecuteSqlRaw("""ALTER TABLE "Tasks" DROP COLUMN "Priority" """);
            logger.LogInformation("Migrated Tasks table: dropped Priority column");
        }

        if (!db.Workspaces.Any())
        {
            Seed(db);
            logger.LogInformation("Seeded default workspace");
        }
    }

    private static void Seed(DockDbContext db)
    {
        var workspaceId = Guid.NewGuid().ToString("N");
        db.Workspaces.Add(new Workspace { Id = workspaceId, Name = "Principal", Order = 0, Cols = 4, Rows = 4 });

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var hostnameExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "hostname.exe");

        Add(db, workspaceId, 0, 0, 1, 1, new { label = "Lock PC", icon = "lock", action = new { type = "system.lock", @params = new { } } });
        Add(db, workspaceId, 1, 0, 1, 1, new { label = "Volumen 30", icon = "volume_down", action = new { type = "volume.set", @params = new { value = 30 } } });
        Add(db, workspaceId, 2, 0, 1, 1, new { label = "Volumen 70", icon = "volume_up", action = new { type = "volume.set", @params = new { value = 70 } } });
        Add(db, workspaceId, 3, 0, 1, 1, new { label = "Documentos", icon = "folder", action = new { type = "folder.open", @params = new { path = documents } } });
        Add(db, workspaceId, 0, 1, 2, 1, new { label = "Hostname", icon = "terminal", action = new { type = "process.run", @params = new { file = hostnameExe } } });

        db.SaveChanges();
    }

    private static void Add(DockDbContext db, string workspaceId, int col, int row, int colSpan, int rowSpan, object config)
    {
        db.Widgets.Add(new Widget
        {
            Id = Guid.NewGuid().ToString("N"),
            WorkspaceId = workspaceId,
            Type = "command_button",
            Col = col,
            Row = row,
            ColSpan = colSpan,
            RowSpan = rowSpan,
            ConfigJson = JsonSerializer.Serialize(config, ProtocolJson.Options)
        });
    }
}
