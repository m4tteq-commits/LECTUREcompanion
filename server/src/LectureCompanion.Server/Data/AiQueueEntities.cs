using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Data;

public sealed class AiCourseGrant
{
    public string DeviceId { get; set; } = "";
    public string CourseId { get; set; } = "";
}

public sealed class AiJob
{
    public Guid Id { get; set; }
    public string RequesterId { get; set; } = "";
    public Guid RequestId { get; set; }
    public string CourseId { get; set; } = "";
    public string LectureId { get; set; } = "";
    public string RequestJson { get; set; } = "";
    public string State { get; set; } = "queued";
    public int Attempt { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long AvailableAt { get; set; }
    public string? HostId { get; set; }
    public Guid? Generation { get; set; }
    public long? LeaseUntil { get; set; }
    public int Progress { get; set; }
    public string? FailureCode { get; set; }
    public string? ResultSha256 { get; set; }
    public long? ResultSizeBytes { get; set; }
}

internal static class AiQueueModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<AiCourseGrant>(grant =>
        {
            grant.ToTable("ai_course_grants");
            grant.HasKey(row => new { row.DeviceId, row.CourseId });
            grant.Property(row => row.DeviceId).HasMaxLength(64);
            grant.Property(row => row.CourseId).HasMaxLength(64);
            grant.HasOne<DeviceEntity>().WithMany().HasForeignKey(row => row.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AiJob>(job =>
        {
            job.ToTable("ai_jobs", table => table.HasCheckConstraint("CK_ai_jobs_state",
                """
                "State" IN ('queued', 'leased', 'running', 'uploading', 'completed', 'failed', 'cancelled')
                """));
            job.HasKey(row => row.Id);
            job.Property(row => row.RequesterId).HasMaxLength(64);
            job.Property(row => row.CourseId).HasMaxLength(64);
            job.Property(row => row.LectureId).HasMaxLength(64);
            job.Property(row => row.HostId).HasMaxLength(64);
            job.Property(row => row.State).HasMaxLength(16);
            job.Property(row => row.FailureCode).HasMaxLength(48);
            job.Property(row => row.ResultSha256).HasMaxLength(64);
            job.HasOne<DeviceEntity>().WithMany().HasForeignKey(row => row.RequesterId).OnDelete(DeleteBehavior.Restrict);
            job.HasIndex(row => new { row.RequesterId, row.RequestId }).IsUnique();
            job.HasIndex(row => new { row.State, row.AvailableAt, row.CreatedAt });
            job.HasIndex(row => new { row.HostId, row.LeaseUntil });
            job.HasIndex(row => row.LeaseUntil);
        });
    }
}
