using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class DatabaseTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "lc-tests-" + Guid.NewGuid().ToString("N") + ".db");

    [Fact]
    public async Task Migrations_create_all_tables_and_no_pending_migrations()
    {
        await using var db = LectureCompanionDbContext.Create(_dbPath);

        await DatabaseInitializer.InitializeAsync(db);

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(DatabaseInitializer.HasPendingModelChanges(db));

        await db.Database.OpenConnectionAsync();
        try
        {
            var tables = new List<string>();
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }

            Assert.Contains("courses", tables);
            Assert.Contains("lectures", tables);
            Assert.Contains("notes", tables);
            Assert.Contains("bookmarks", tables);
            Assert.Contains("recording_segments", tables);
            Assert.Contains("__EFMigrationsHistory", tables);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    [Fact]
    public async Task Can_insert_course_and_lecture()
    {
        await using var db = LectureCompanionDbContext.Create(_dbPath);
        await DatabaseInitializer.InitializeAsync(db);

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var courseId = Core.Domain.UuidV7.NewId();
        db.Courses.Add(new CourseEntity
        {
            Id = courseId,
            Title = "Arhitectura calculatoarelor",
            CreatedAt = now,
            UpdatedAt = now,
        });
        db.Lectures.Add(new LectureEntity
        {
            Id = Core.Domain.UuidV7.NewId(),
            CourseId = courseId,
            Title = "Curs 1",
            RecordedAt = now,
            State = Core.Domain.LectureState.Draft,
            CreatedAt = now,
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();

        Assert.Equal(1, await db.Courses.CountAsync());
        Assert.Equal(1, await db.Lectures.CountAsync());
    }

    [Fact]
    public async Task Upgrade_from_study_studio_preserves_existing_library()
    {
        const string previousVersion = "20261128225444_Phase6StudyMaterialsAndPdf";
        const string courseId = "phase6-course";
        await using (var oldDatabase = LectureCompanionDbContext.Create(_dbPath))
        {
            await oldDatabase.GetService<IMigrator>().MigrateAsync(previousVersion);
            oldDatabase.Courses.Add(new CourseEntity
            {
                Id = courseId,
                Title = "Logică matematică",
                CreatedAt = 1,
                UpdatedAt = 1,
            });
            await oldDatabase.SaveChangesAsync();
        }

        await using var upgradedDatabase = LectureCompanionDbContext.Create(_dbPath);
        await DatabaseInitializer.InitializeAsync(upgradedDatabase);
        Assert.Empty(await upgradedDatabase.Database.GetPendingMigrationsAsync());
        Assert.Equal("Logică matematică", (await upgradedDatabase.Courses.SingleAsync(x => x.Id == courseId)).Title);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }
}
