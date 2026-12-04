using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LectureCompanion.Data;

/// <summary>Used only by `dotnet ef migrations` / `dotnet ef database update`.</summary>
public sealed class LectureCompanionDbContextFactory : IDesignTimeDbContextFactory<LectureCompanionDbContext>
{
    public LectureCompanionDbContext CreateDbContext(string[] args)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "lecturecompanion-design.db");
        var options = new DbContextOptionsBuilder<LectureCompanionDbContext>()
            .UseSqlite($"Data Source={path}")
            .Options;
        return new LectureCompanionDbContext(options);
    }
}
