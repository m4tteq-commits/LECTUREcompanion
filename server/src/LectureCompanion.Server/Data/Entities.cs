namespace LectureCompanion.Server.Data;

/// <summary>
/// A paired client. Only the SHA-256 hash of the opaque device token is stored;
/// the token itself exists on the device only.
/// </summary>
public sealed class DeviceEntity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Platform { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public string TokenPrefix { get; set; } = "";
    public string Scopes { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PairedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>Current state of one synchronised entity.</summary>
public sealed class SyncEntityEntity
{
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public long Rev { get; set; }
    public long ChangeSeq { get; set; }
    public string Payload { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// Append-only ordered change feed. The client's cursor is a ChangeSeq value.
/// </summary>
public sealed class SyncChangeEntity
{
    public long ChangeSeq { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Op { get; set; } = "upsert";
    public long Rev { get; set; }
    public string? Payload { get; set; }
    public bool Deleted { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public string DeviceId { get; set; } = "";
}

/// <summary>An immutable blob, addressed by the SHA-256 of its bytes.</summary>
public sealed class BlobEntity
{
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? ContentType { get; set; }
    public string StoragePath { get; set; } = "";
    public string Filename { get; set; } = "";
    public string CreatedByDeviceId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Resumable, chunked upload session; the partial file is temporary.</summary>
public sealed class BlobUploadEntity
{
    public string Id { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? MimeType { get; set; }
    public string Filename { get; set; } = "";
    public long Offset { get; set; }
    public string TempPath { get; set; } = "";
    public string Status { get; set; } = "open";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>
/// A temporary pairing code and the resulting pairing request. The code and the
/// pairing secret are stored only as hashes.
/// </summary>
public sealed class PairingCodeEntity
{
    public string Id { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public string Label { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string? SecretHash { get; set; }
    public string DeviceName { get; set; } = "";
    public string DevicePlatform { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string Scopes { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RedeemedAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset? DeniedAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public string? DeviceId { get; set; }
}

/// <summary>Per-operation idempotency record. A 30-day cleanup job is future work.</summary>
public sealed class ProcessedOperationEntity
{
    public string OpId { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Status { get; set; } = "applied";
    public long Rev { get; set; }
    public long ChangeSeq { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Full response of a push batch keyed by the optional Idempotency-Key header.
/// Storing it makes retries after a lost response safe.
/// </summary>
public sealed class IdempotencyRecordEntity
{
    public string Id { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string ResponseJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
