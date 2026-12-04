using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Data;

public static class DatabaseInitializer
{
    /// <summary>
    /// Applies all pending migrations. Never uses EnsureCreated or destructive
    /// fallbacks: local notes must survive upgrades.
    /// </summary>
    public static async Task InitializeAsync(LectureCompanionDbContext db, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);
    }

    public static bool HasPendingModelChanges(LectureCompanionDbContext db) =>
        db.Database.HasPendingModelChanges();
}
