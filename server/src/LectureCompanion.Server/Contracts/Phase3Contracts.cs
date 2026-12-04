using System.Text.Json;
using System.Text.Json.Serialization;

namespace LectureCompanion.Server.Contracts;

public sealed record CreatePairingCodeRequest(string? Label, int? ExpiresInSeconds);

public sealed record DeviceInfoRequest(string? Name, string? Platform, string? AppVersion, string? PublicKey);

public sealed record RedeemPairingRequest(string? Code, DeviceInfoRequest? Device);

public sealed record ApprovePairingRequest(string[]? Scopes);

public sealed record CreateBlobUploadRequest(string? Sha256, long SizeBytes, string? MimeType, string? Filename);

public sealed record PushOperation(
    string? OpId,
    string? EntityType,
    string? EntityId,
    string? Op,
    long BaseRev,
    JsonElement? Payload);

public sealed record PushRequest(string? BatchId, DateTimeOffset? ClientTime, List<PushOperation>? Ops);

public sealed record PairingCodeResponse(
    string PairingId,
    string Code,
    DateTimeOffset ExpiresAt,
    string QrPayload);

public sealed record RedeemPairingResponse(
    string PairingId,
    string PairingSecret,
    string Status,
    DateTimeOffset ExpiresAt);

public sealed record PairingTokenResponse(
    string? Status,
    string? DeviceId,
    string? Token,
    string[]? Scopes,
    DateTimeOffset ServerTime);

public sealed record ApprovePairingResponse(
    string PairingId,
    string Status,
    string[] Scopes,
    DateTimeOffset ExpiresAt);

public sealed record PairingCodeSummary(
    string PairingId,
    string Label,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string? DeviceName,
    string? DevicePlatform);

public sealed record DeviceSummary(
    string Id,
    string Name,
    string Platform,
    string AppVersion,
    string[] Scopes,
    string Status,
    DateTimeOffset? PairedAt,
    DateTimeOffset? LastSeenAt,
    DateTimeOffset? RevokedAt);

public sealed record DevicesResponse(IReadOnlyList<DeviceSummary> Devices);

public sealed record RotateTokenResponse(
    string DeviceId,
    string Token,
    string[] Scopes,
    DateTimeOffset ServerTime);

public sealed record SyncStatusResponse(
    int ProtocolVersion,
    DateTimeOffset ServerTime,
    string DeviceId,
    long LatestChangeSeq,
    BlobStorageDto BlobStorage,
    LimitsDto Limits);

public sealed record BlobStorageDto(long FreeBytes, long UsedBytes);

public sealed record LimitsDto(long MaxChunkBytes, int MaxPushOps, long MaxBlobBytes);

public sealed record ChangeDto(
    long ChangeSeq,
    string EntityType,
    string EntityId,
    string Op,
    long Rev,
    bool Deleted,
    JsonElement? Payload);

public sealed record ChangesResponse(
    int ProtocolVersion,
    long NextSince,
    bool HasMore,
    IReadOnlyList<ChangeDto> Changes);

public sealed record PushResultDto(
    string OpId,
    string Status,
    long? Rev,
    long? ChangeSeq,
    JsonElement? Current,
    string? Detail,
    bool? CurrentDeleted = null);

public sealed record PushResponse(
    DateTimeOffset ServerTime,
    IReadOnlyList<PushResultDto> Results);

public sealed record UploadSessionResponse(
    string UploadId,
    long Offset,
    long ChunkSize,
    DateTimeOffset ExpiresAt);

public sealed record BlobPresentResponse(string Status, string BlobId);

public sealed record ChunkAcceptedResponse(long Offset);

public sealed record BlobCompleteResponse(string BlobId, bool Verified, long SizeBytes);

public sealed record BlobMetaResponse(
    string BlobId,
    long SizeBytes,
    string MimeType,
    DateTimeOffset CreatedAt);

public sealed record AdminStatusResponse(
    string Status,
    string Version,
    string Database,
    string BlobStorage,
    long LatestChangeSeq,
    long BlobUsedBytes,
    long BlobFreeBytes,
    long UptimeSeconds);

public static class ServerJson
{
    /// <summary>
    /// Shared options for code that must produce exactly the same JSON as the
    /// HTTP pipeline (used by the idempotency cache).
    /// </summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
