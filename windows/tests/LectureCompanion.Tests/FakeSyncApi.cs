using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Sync;
using LectureCompanion.Services;

namespace LectureCompanion.Tests;

/// <summary>
/// In-memory server used to exercise the Windows sync engine without a
/// network. It implements the same rev/change_seq semantics as the ZimaOS API.
/// </summary>
internal sealed class FakeSyncApi : ISyncApi
{
    private sealed record Entity(string Type, string Id, long Rev, string Payload, bool Deleted);

    private readonly Dictionary<string, Entity> _entities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _blobs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MemoryStream> _uploads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _uploadBlob = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Status, long Rev)> _processed = new(StringComparer.Ordinal);
    private readonly List<ChangeItem> _changes = new();
    private long _seq;

    public bool Offline { get; set; }
    public bool WrongDownloadBytes { get; set; }
    public int DownloadCalls { get; private set; }
    public int PushCalls { get; private set; }
    public string? LastPin { get; private set; }

    public IReadOnlyList<ChangeItem> Changes => _changes;

    public (long Rev, bool Deleted) Get(string type, string id) =>
        _entities.TryGetValue(Key(type, id), out var entity)
            ? (entity.Rev, entity.Deleted)
            : (0, false);

    public int Count(string type) => _entities.Values.Count(e => e.Type == type);

    public string? Payload(string type, string id) =>
        _entities.TryGetValue(Key(type, id), out var entity) ? entity.Payload : null;

    public void Seed(string type, string id, string payload, long rev = 1)
    {
        _entities[Key(type, id)] = new Entity(type, id, rev, payload, false);
        AddChange(type, id, "upsert", rev, false, payload);
    }

    public void AddBlob(string sha, byte[] bytes) => _blobs[sha] = bytes;

    public void ApproveAll() { }

    public Task<RedeemResult> RedeemAsync(
        string baseUrl,
        string code,
        string deviceName,
        string appVersion,
        string? pin,
        CancellationToken ct = default)
    {
        LastPin = pin;
        return Task.FromResult(new RedeemResult("pairing-1", "pairing-secret", "pending_approval", null));
    }

    public Task<TokenResult> IssueTokenAsync(
        string baseUrl,
        string pairingId,
        string pairingSecret,
        string? pin,
        CancellationToken ct = default)
    {
        LastPin = pin;
        return Task.FromResult(new TokenResult(
            null,
            "device-1",
            "device-token",
            new[] { "sync:read", "sync:write", "blob:read", "blob:write" },
            null));
    }

    public Task<string> TestConnectionAsync(string baseUrl, string? pin, CancellationToken ct = default) =>
        Task.FromResult("{\"status\":\"ok\"}");

    public Task<SyncStatusDto> StatusAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default) =>
        Task.FromResult(new SyncStatusDto(1, _seq, 8 * 1024 * 1024, 500, 4L * 1024 * 1024 * 1024, 1L << 40, 0));

    public Task<PushResponse> PushAsync(
        string baseUrl,
        string token,
        IReadOnlyList<PushOperation> operations,
        string idempotencyKey,
        string? pin,
        CancellationToken ct = default)
    {
        ThrowIfOffline();
        PushCalls++;
        LastPin = pin;
        var results = new List<PushResult>();
        foreach (var operation in operations)
        {
            if (_processed.TryGetValue(operation.OpId, out var done))
            {
                results.Add(new PushResult(operation.OpId, "duplicate", done.Rev, null, null, null, false));
                continue;
            }

            var key = Key(operation.EntityType, operation.EntityId);
            _entities.TryGetValue(key, out var current);
            if (operation.Op == "delete")
            {
                if (current is null)
                {
                    results.Add(new PushResult(operation.OpId, "not_found", null, null, null, null, false));
                    continue;
                }

                if (current.Rev != operation.BaseRev)
                {
                    results.Add(new PushResult(
                        operation.OpId,
                        "conflict",
                        current.Rev,
                        null,
                        current.Payload,
                        $"base_rev={operation.BaseRev}, server rev={current.Rev}",
                        current.Deleted));
                    continue;
                }

                var deletedRev = current.Rev + 1;
                _entities[key] = current with { Rev = deletedRev, Deleted = true };
                AddChange(operation.EntityType, operation.EntityId, "delete", deletedRev, true, null);
                _processed[operation.OpId] = ("applied", deletedRev);
                results.Add(new PushResult(operation.OpId, "applied", deletedRev, _seq, null, null, false));
                continue;
            }

            if (current is not null && current.Rev != operation.BaseRev)
            {
                results.Add(new PushResult(
                    operation.OpId,
                    "conflict",
                    current.Rev,
                    null,
                    current.Payload,
                    $"base_rev={operation.BaseRev}, server rev={current.Rev}",
                    current.Deleted));
                continue;
            }

            if (current is null && operation.BaseRev != 0)
            {
                results.Add(new PushResult(operation.OpId, "conflict", 0, null, null, "missing", false));
                continue;
            }

            var newRev = current is null ? 1 : current.Rev + 1;
            var payload = operation.PayloadJson ?? "{}";
            _entities[key] = new Entity(operation.EntityType, operation.EntityId, newRev, payload, false);
            AddChange(operation.EntityType, operation.EntityId, "upsert", newRev, false, payload);
            _processed[operation.OpId] = ("applied", newRev);
            results.Add(new PushResult(operation.OpId, "applied", newRev, _seq, null, null, false));
        }

        return Task.FromResult(new PushResponse(null, results));
    }

    public Task<ChangesPage> ChangesAsync(
        string baseUrl,
        string token,
        long since,
        int limit,
        string? pin,
        CancellationToken ct = default)
    {
        ThrowIfOffline();
        LastPin = pin;
        var changes = _changes.Where(c => c.ChangeSeq > since).Take(limit).ToArray();
        var next = changes.Length > 0 ? changes[^1].ChangeSeq : Math.Max(since, _seq);
        var hasMore = _changes.Any(c => c.ChangeSeq > next);
        return Task.FromResult(new ChangesPage(next, hasMore, changes));
    }

    public Task<UploadCreateResult> CreateUploadAsync(
        string baseUrl,
        string token,
        string sha256,
        long sizeBytes,
        string mimeType,
        string filename,
        string? pin,
        CancellationToken ct = default)
    {
        ThrowIfOffline();
        LastPin = pin;
        if (_blobs.ContainsKey(sha256))
        {
            return Task.FromResult(new UploadCreateResult(true, null));
        }

        var id = "upload-" + Guid.NewGuid().ToString("N");
        _uploads[id] = new MemoryStream();
        _uploadBlob[id] = sha256;
        return Task.FromResult(new UploadCreateResult(
            false,
            new UploadSessionDto(id, 0, 64 * 1024, null)));
    }

    public Task<long> UploadChunkAsync(
        string baseUrl,
        string token,
        string uploadId,
        long offset,
        byte[] bytes,
        string? pin,
        CancellationToken ct = default)
    {
        ThrowIfOffline();
        LastPin = pin;
        var stream = _uploads[uploadId];
        if (stream.Length != offset)
        {
            throw new OffsetMismatchException(stream.Length);
        }

        stream.Write(bytes, 0, bytes.Length);
        return Task.FromResult(stream.Length);
    }

    public Task<BlobCompleteDto> CompleteUploadAsync(
        string baseUrl,
        string token,
        string uploadId,
        string? pin,
        CancellationToken ct = default)
    {
        ThrowIfOffline();
        LastPin = pin;
        var stream = _uploads[uploadId];
        var bytes = stream.ToArray();
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(sha, _uploadBlob[uploadId], StringComparison.Ordinal))
        {
            throw new ApiException("blob.checksum_mismatch", "checksum", 422, string.Empty);
        }

        _blobs[sha] = bytes;
        _uploads.Remove(uploadId);
        _uploadBlob.Remove(uploadId);
        return Task.FromResult(new BlobCompleteDto(sha, true, bytes.Length));
    }

    public Task<DownloadResult> DownloadBlobAsync(
        string baseUrl,
        string token,
        string sha256,
        string targetFile,
        long offset,
        string? pin,
        CancellationToken ct = default)
    {
        ThrowIfOffline();
        DownloadCalls++;
        LastPin = pin;
        if (!_blobs.TryGetValue(sha256, out var bytes))
        {
            throw new ApiException("not_found", "blob missing", 404, string.Empty);
        }

        if (WrongDownloadBytes)
        {
            bytes = bytes.Select(b => (byte)(b ^ 0xFF)).ToArray();
        }

        var start = (int)Math.Clamp(offset, 0, bytes.Length);
        Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
        using (var output = new FileStream(targetFile, offset > 0 ? FileMode.Append : FileMode.Create))
        {
            output.Write(bytes, start, bytes.Length - start);
        }

        return Task.FromResult(new DownloadResult(bytes.Length - start, bytes.Length, offset > 0));
    }

    public Task RevokeSelfAsync(string baseUrl, string token, string? pin, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task<TokenResult> RotateTokenAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default) =>
        Task.FromResult(new TokenResult(null, "device-1", "rotated", Array.Empty<string>(), null));

    private void AddChange(
        string type,
        string id,
        string op,
        long rev,
        bool deleted,
        string? payload)
    {
        _seq++;
        _changes.Add(new ChangeItem(_seq, type, id, op, rev, deleted, payload));
    }

    private void ThrowIfOffline()
    {
        if (Offline)
        {
            throw new NetworkException("server offline");
        }
    }

    private static string Key(string type, string id) => type + "|" + id;
}
