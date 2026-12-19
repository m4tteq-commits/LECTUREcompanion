using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Data;

public sealed class ServerDbContext(DbContextOptions<ServerDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Local development default. It intentionally contains no password:
    /// real credentials come from environment/secrets, never from the repository.
    /// </summary>
    public const string DefaultLocalConnectionString =
        "Host=localhost;Port=5432;Database=lecturecompanion;Username=lecturecompanion";

    public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();
    public DbSet<SyncEntityEntity> SyncEntities => Set<SyncEntityEntity>();
    public DbSet<SyncChangeEntity> SyncChanges => Set<SyncChangeEntity>();
    public DbSet<BlobEntity> Blobs => Set<BlobEntity>();
    public DbSet<BlobUploadEntity> BlobUploads => Set<BlobUploadEntity>();
    public DbSet<PairingCodeEntity> PairingCodes => Set<PairingCodeEntity>();
    public DbSet<ProcessedOperationEntity> ProcessedOperations => Set<ProcessedOperationEntity>();
    public DbSet<IdempotencyRecordEntity> IdempotencyRecords => Set<IdempotencyRecordEntity>();

    public DbSet<AiJob> AiJobs => Set<AiJob>();
    public DbSet<StudioDocumentVersion> StudioDocumentVersions => Set<StudioDocumentVersion>();
    public DbSet<StudioDocumentShare> StudioDocumentShares => Set<StudioDocumentShare>();
    public DbSet<StudioDocumentTransfer> StudioDocumentTransfers => Set<StudioDocumentTransfer>();
    public DbSet<AiCourseGrant> AiCourseGrants => Set<AiCourseGrant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        AiQueueModel.Configure(modelBuilder);
        modelBuilder.Entity<StudioDocumentVersion>(version =>
        {
            version.ToTable("ai_studio_document_versions");
            version.HasKey(v => new { v.JobId, v.VersionId });
            version.HasIndex(v => new { v.JobId, v.Revision }).IsUnique();
            version.Property(v => v.Sha256).HasMaxLength(64);
            version.Property(v => v.PdfSha256).HasMaxLength(64);
        });
        modelBuilder.Entity<StudioDocumentShare>().ToTable("ai_studio_document_shares");
        modelBuilder.Entity<StudioDocumentTransfer>(transfer =>
        {
            transfer.ToTable("ai_studio_document_transfers");
            transfer.HasKey(t => new { t.DocumentId, t.Id, t.AuthorId });
            transfer.HasIndex(t => t.ExpiresAt);
            transfer.HasIndex(t => new { t.AuthorId, t.ExpiresAt });
        });

        // PostgreSQL gets native jsonb for payloads. SQLite is used by the
        // integration tests and keeps the same JSON as TEXT.
        var isPostgres = Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        modelBuilder.Entity<DeviceEntity>(entity =>
        {
            entity.ToTable("devices");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(e => e.Platform).HasColumnName("platform").HasMaxLength(32).IsRequired();
            entity.Property(e => e.AppVersion).HasColumnName("app_version").HasMaxLength(32).IsRequired();
            entity.Property(e => e.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.TokenPrefix).HasColumnName("token_prefix").HasMaxLength(16).IsRequired();
            entity.Property(e => e.Scopes).HasColumnName("scopes").HasMaxLength(256).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.PairedAt).HasColumnName("paired_at");
            entity.Property(e => e.LastSeenAt).HasColumnName("last_seen_at");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.HasIndex(e => e.TokenHash).IsUnique();
        });

        modelBuilder.Entity<SyncEntityEntity>(entity =>
        {
            entity.ToTable("sync_entities");
            entity.HasKey(e => new { e.EntityType, e.EntityId });
            entity.Property(e => e.EntityType).HasColumnName("entity_type").HasMaxLength(64);
            entity.Property(e => e.EntityId).HasColumnName("entity_id").HasMaxLength(64);
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.ChangeSeq).HasColumnName("change_seq");
            entity.Property(e => e.Payload).HasColumnName("payload")
                .HasColumnType(isPostgres ? "jsonb" : "TEXT").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.HasIndex(e => e.ChangeSeq);
            entity.HasIndex(e => e.UpdatedAt);
        });

        modelBuilder.Entity<SyncChangeEntity>(entity =>
        {
            entity.ToTable("sync_changes");
            entity.HasKey(e => e.ChangeSeq);
            entity.Property(e => e.ChangeSeq).HasColumnName("change_seq").ValueGeneratedOnAdd();
            entity.Property(e => e.EntityType).HasColumnName("entity_type").HasMaxLength(64).IsRequired();
            entity.Property(e => e.EntityId).HasColumnName("entity_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Op).HasColumnName("op").HasMaxLength(16).IsRequired();
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.Payload).HasColumnName("payload")
                .HasColumnType(isPostgres ? "jsonb" : "TEXT");
            entity.Property(e => e.Deleted).HasColumnName("deleted");
            entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
            entity.Property(e => e.DeviceId).HasColumnName("device_id").HasMaxLength(64).IsRequired();
            entity.HasIndex(e => new { e.EntityType, e.EntityId });
            entity.HasIndex(e => e.ChangedAt);
        });

        modelBuilder.Entity<BlobEntity>(entity =>
        {
            entity.ToTable("blobs");
            entity.HasKey(e => e.Sha256);
            entity.Property(e => e.Sha256).HasColumnName("sha256").HasMaxLength(64);
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.ContentType).HasColumnName("content_type").HasMaxLength(128);
            entity.Property(e => e.StoragePath).HasColumnName("storage_path").HasMaxLength(512).IsRequired();
            entity.Property(e => e.Filename).HasColumnName("filename").HasMaxLength(255).IsRequired();
            entity.Property(e => e.CreatedByDeviceId).HasColumnName("created_by_device_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<BlobUploadEntity>(entity =>
        {
            entity.ToTable("blob_uploads");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(e => e.DeviceId).HasColumnName("device_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Sha256).HasColumnName("sha256").HasMaxLength(64).IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.MimeType).HasColumnName("mime_type").HasMaxLength(128);
            entity.Property(e => e.Filename).HasColumnName("filename").HasMaxLength(255).IsRequired();
            entity.Property(e => e.Offset).HasColumnName("offset");
            entity.Property(e => e.TempPath).HasColumnName("temp_path").HasMaxLength(512).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.HasIndex(e => new { e.DeviceId, e.Sha256, e.Status });
            entity.HasIndex(e => e.ExpiresAt);
        });

        modelBuilder.Entity<PairingCodeEntity>(entity =>
        {
            entity.ToTable("pairing_codes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(e => e.CodeHash).HasColumnName("code_hash").HasMaxLength(128).IsRequired();
            entity.Property(e => e.Label).HasColumnName("label").HasMaxLength(200).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(e => e.SecretHash).HasColumnName("secret_hash").HasMaxLength(128);
            entity.Property(e => e.DeviceName).HasColumnName("device_name").HasMaxLength(200).IsRequired();
            entity.Property(e => e.DevicePlatform).HasColumnName("device_platform").HasMaxLength(32).IsRequired();
            entity.Property(e => e.AppVersion).HasColumnName("app_version").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Scopes).HasColumnName("scopes").HasMaxLength(256).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.RedeemedAt).HasColumnName("redeemed_at");
            entity.Property(e => e.ApprovedAt).HasColumnName("approved_at");
            entity.Property(e => e.DeniedAt).HasColumnName("denied_at");
            entity.Property(e => e.UsedAt).HasColumnName("used_at");
            entity.Property(e => e.DeviceId).HasColumnName("device_id").HasMaxLength(64);
            entity.HasIndex(e => e.CodeHash).IsUnique();
            entity.HasIndex(e => e.Status);
        });

        modelBuilder.Entity<ProcessedOperationEntity>(entity =>
        {
            entity.ToTable("processed_operations");
            entity.HasKey(e => e.OpId);
            entity.Property(e => e.OpId).HasColumnName("op_id").HasMaxLength(64);
            entity.Property(e => e.DeviceId).HasColumnName("device_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.EntityType).HasColumnName("entity_type").HasMaxLength(64).IsRequired();
            entity.Property(e => e.EntityId).HasColumnName("entity_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.ChangeSeq).HasColumnName("change_seq");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(e => e.CreatedAt);
        });

        modelBuilder.Entity<IdempotencyRecordEntity>(entity =>
        {
            entity.ToTable("idempotency_records");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(128);
            entity.Property(e => e.DeviceId).HasColumnName("device_id").HasMaxLength(64).IsRequired();
            entity.Property(e => e.ResponseJson).HasColumnName("response_json").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(e => e.CreatedAt);
        });
    }
}
