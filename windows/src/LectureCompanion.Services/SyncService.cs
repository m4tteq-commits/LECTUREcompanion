using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Data.Sync;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public abstract record PairingReport
{
    public sealed record Pending(string PairingId, long? ExpiresAt) : PairingReport;

    public sealed record Paired(string DeviceId, IReadOnlyList<string> Scopes) : PairingReport;

    public sealed record Failed(string? Code, string Message) : PairingReport;
}

public sealed record SyncReport(
    string Status,
    string? Message = null,
    int Pushed = 0,
    int Uploaded = 0,
    int Downloaded = 0,
    int Pulled = 0,
    int PendingOps = 0,
    int PendingBlobs = 0,
    int Conflicts = 0)
{
    public bool Ok => Status == SyncStates.Success;
}

public sealed record SyncOverview(
    bool Paired,
    string? DeviceId,
    string? DeviceName,
    IReadOnlyList<string> Scopes,
    bool PairingPending,
    long? PairingExpiresAt,
    int PendingOps,
    int RejectedOps,
    int PendingBlobs,
    int PendingDownloads,
    int Conflicts,
    long? LastSyncAt,
    string LastStatus,
    string? LastError,
    long Cursor);

public sealed record ConflictInfo(
    string EntityType,
    string EntityId,
    string Title,
    string LocalPayload,
    string? ServerPayload,
    long ServerRev,
    bool ServerDeleted,
    long CreatedAt);

public interface INetworkStatus
{
    bool IsWifiOrLan();
}

public sealed class AlwaysOnNetworkStatus : INetworkStatus
{
    public bool IsWifiOrLan() => true;
}

public interface ISyncService
{
    Task<PairingReport> PairAsync(
        string baseUrl,
        string? pin,
        string code,
        CancellationToken ct = default);
    Task<PairingReport> CheckPairingAsync(CancellationToken ct = default);
    Task<bool> UnpairAsync(CancellationToken ct = default);
    Task<Result> RotateTokenAsync(CancellationToken ct = default);
    Task<Result> TestConnectionAsync(CancellationToken ct = default);
    Task<SyncReport> SyncNowAsync(bool manual = false, CancellationToken ct = default);
    Task<SyncOverview> GetOverviewAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ConflictInfo>> GetConflictsAsync(CancellationToken ct = default);
    Task<bool> ResolveConflictAsync(
        string entityType,
        string entityId,
        bool keepLocal,
        CancellationToken ct = default);
    Task<IReadOnlyList<SyncEventInfo>> GetRecentEventsAsync(
        int limit = 100,
        CancellationToken ct = default);
    string? BaseUrlForDisplay(AppSettings settings);
}

/// <summary>
/// Offline-first Windows sync engine. Local edits stay in SQLite until the
/// server acknowledges them; a network failure never rolls back a note, a
/// recording or a downloaded file.
/// </summary>
public sealed class SyncService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    IMediaLibrary media,
    ISettingsService settings,
    ISecretStore secrets,
    ISyncApi api,
    INetworkStatus? network = null,
    Func<long>? clock = null) : ISyncService, IDisposable
{
    private const string DeviceTokenSecret = "device-token";
    private const string PairingSecretName = "pairing-secret";
    private const string KeyDeviceId = "device_id";
    private const string KeyDeviceName = "device_name";
    private const string KeyScopes = "scopes";
    private const string KeyPairingId = "pairing_id";
    private const string KeyPairingExpires = "pairing_expires";
    private const string KeyCursor = "cursor";
    private const string KeyLastSyncAt = "last_sync_at";
    private const string KeyLastStatus = "last_status";
    private const string KeyLastError = "last_error";

    private const int MaxOpsPerBatch = 100;
    private const int MaxPushRounds = 10;
    private const int MaxPullPages = 50;
    private const int MaxUploadRounds = 4;
    private const int MaxDownloadRounds = 5;
    private const int MaxChecksumAttempts = 5;
    private const long MinFreeMargin = 16L * 1024 * 1024;

    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private readonly INetworkStatus _network = network ?? new AlwaysOnNetworkStatus();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<PairingReport> PairAsync(
        string baseUrl,
        string? pin,
        string code,
        CancellationToken ct = default)
    {
        var cleanCode = code.Trim();
        if (cleanCode.Length < 6)
        {
            return new PairingReport.Failed(null, "Codul de asociere este prea scurt.");
        }

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return new PairingReport.Failed(null, "Setează adresa serverului.");
        }

        try
        {
            var deviceName = DefaultDeviceName();
            var response = await api.RedeemAsync(
                NormalizeBaseUrl(baseUrl),
                cleanCode,
                deviceName,
                "0.4.0",
                pin,
                ct);
            await secrets.SaveAsync(PairingSecretName, response.PairingSecret, ct);
            await using var db = await factory.CreateDbContextAsync(ct);
            await PutMetaAsync(db, KeyPairingId, response.PairingId, ct);
            await PutMetaAsync(
                db,
                KeyPairingExpires,
                (SyncPayloadMapper.ParseTimestamp(response.ExpiresAt) ?? (_clock() + 10 * 60 * 1000))
                .ToString(System.Globalization.CultureInfo.InvariantCulture),
                ct);
            await PutMetaAsync(db, KeyDeviceName, deviceName, ct);
            await PutMetaAsync(db, KeyLastStatus, SyncStates.PendingApproval, ct);
            await PutMetaAsync(db, KeyLastError, string.Empty, ct);
            await db.SaveChangesAsync(ct);
            return new PairingReport.Pending(
                response.PairingId,
                SyncPayloadMapper.ParseTimestamp(response.ExpiresAt));
        }
        catch (ApiException error)
        {
            return new PairingReport.Failed(error.Code, error.Detail ?? error.Message);
        }
        catch (NetworkException error)
        {
            return new PairingReport.Failed(null, error.Message);
        }
        catch (ArgumentException error)
        {
            return new PairingReport.Failed(null, error.Message);
        }
    }

    public async Task<PairingReport> CheckPairingAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        var baseUrl = BaseUrl(current);
        if (baseUrl is null)
        {
            return new PairingReport.Failed(null, "Serverul nu este configurat.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var pairingId = await GetMetaAsync(db, KeyPairingId, ct);
        var secret = await secrets.LoadAsync(PairingSecretName, ct);
        if (string.IsNullOrWhiteSpace(pairingId) || string.IsNullOrWhiteSpace(secret))
        {
            return new PairingReport.Failed(null, "Nu există o asociere în așteptare.");
        }

        try
        {
            var response = await api.IssueTokenAsync(baseUrl, pairingId, secret, current.TlsCaPin, ct);
            if (response.Status == "pending_approval" || string.IsNullOrWhiteSpace(response.Token))
            {
                await PutMetaAsync(db, KeyLastStatus, SyncStates.PendingApproval, ct);
                await db.SaveChangesAsync(ct);
                var expires = await GetMetaAsync(db, KeyPairingExpires, ct);
                return new PairingReport.Pending(
                    pairingId,
                    long.TryParse(expires, out var value) ? value : null);
            }

            await secrets.SaveAsync(DeviceTokenSecret, response.Token, ct);
            await secrets.DeleteAsync(PairingSecretName, ct);
            await PutMetaAsync(db, KeyDeviceId, response.DeviceId ?? string.Empty, ct);
            await PutMetaAsync(db, KeyScopes, string.Join(',', response.Scopes), ct);
            await RemoveMetaAsync(db, KeyPairingId, ct);
            await RemoveMetaAsync(db, KeyPairingExpires, ct);
            await PutMetaAsync(db, KeyLastStatus, SyncStates.Idle, ct);
            await PutMetaAsync(db, KeyLastError, string.Empty, ct);
            await db.SaveChangesAsync(ct);
            return new PairingReport.Paired(response.DeviceId ?? string.Empty, response.Scopes);
        }
        catch (ApiException error)
        {
            if (error.Code is "pairing.denied" or "pairing.expired" or "pairing.used")
            {
                await RemoveMetaAsync(db, KeyPairingId, ct);
                await RemoveMetaAsync(db, KeyPairingExpires, ct);
                await secrets.DeleteAsync(PairingSecretName, ct);
                await db.SaveChangesAsync(ct);
            }

            return new PairingReport.Failed(error.Code, error.Detail ?? error.Message);
        }
        catch (NetworkException error)
        {
            return new PairingReport.Failed(null, error.Message);
        }
    }

    public async Task<bool> UnpairAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        var baseUrl = BaseUrl(current);
        var token = await secrets.LoadAsync(DeviceTokenSecret, ct);
        if (baseUrl is not null && token is not null)
        {
            try
            {
                await api.RevokeSelfAsync(baseUrl, token, current.TlsCaPin, ct);
            }
            catch (Exception ex) when (ex is ApiException or NetworkException)
            {
                // Local unpair proceeds even if the server is offline; the
                // admin can revoke the orphaned token manually.
            }
        }

        await secrets.DeleteAsync(DeviceTokenSecret, ct);
        await secrets.DeleteAsync(PairingSecretName, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        foreach (var key in new[]
                 {
                     KeyDeviceId, KeyDeviceName, KeyScopes, KeyPairingId,
                     KeyPairingExpires, KeyCursor, KeyLastSyncAt, KeyLastError,
                 })
        {
            await RemoveMetaAsync(db, key, ct);
        }

        await PutMetaAsync(db, KeyLastStatus, SyncStates.Idle, ct);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Result> RotateTokenAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        var baseUrl = BaseUrl(current);
        var token = await secrets.LoadAsync(DeviceTokenSecret, ct);
        if (baseUrl is null || token is null)
        {
            return Result.Failure("Serverul nu este configurat sau dispozitivul nu este asociat.");
        }

        try
        {
            var response = await api.RotateTokenAsync(baseUrl, token, current.TlsCaPin, ct);
            if (string.IsNullOrWhiteSpace(response.Token))
            {
                return Result.Failure("Serverul nu a returnat un token nou.");
            }

            await secrets.SaveAsync(DeviceTokenSecret, response.Token, ct);
            return Result.Success();
        }
        catch (Exception ex) when (ex is ApiException or NetworkException)
        {
            return Result.Failure(ex.Message);
        }
    }

    public async Task<Result> TestConnectionAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        var baseUrl = BaseUrl(current);
        if (baseUrl is null)
        {
            return Result.Failure("Setează adresa serverului.");
        }

        try
        {
            var body = await api.TestConnectionAsync(baseUrl, current.TlsCaPin, ct);
            return Result.Success(body);
        }
        catch (Exception ex) when (ex is ApiException or NetworkException or ArgumentException)
        {
            return Result.Failure(ex.Message);
        }
    }

    public async Task<SyncReport> SyncNowAsync(bool manual = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var current = await settings.LoadAsync(ct);
            if (current.OfflineOnly)
            {
                return await ReportAsync(SyncStates.Disabled, "Sincronizarea este dezactivată (doar offline).", ct);
            }

            var baseUrl = BaseUrl(current);
            if (baseUrl is null)
            {
                return await ReportAsync(SyncStates.NotConfigured, "Setează adresa serverului.", ct);
            }

            var token = await secrets.LoadAsync(DeviceTokenSecret, ct);
            if (token is null)
            {
                return await ReportAsync(SyncStates.NotPaired, "Dispozitivul nu este asociat.", ct);
            }

            if (!manual && !current.AutomaticSync)
            {
                return await ReportAsync(SyncStates.Disabled, "Sincronizarea automată este oprită.", ct);
            }

            if (current.SyncOnWifiOnly && !_network.IsWifiOrLan())
            {
                await SetMetaAsync(KeyLastStatus, "waiting_for_network", ct);
                return await ReportAsync("waiting_for_network", "Așteaptă rețeaua locală.", ct);
            }

            await SetMetaAsync(KeyLastStatus, SyncStates.Running, ct);
            await SetMetaAsync(KeyLastError, string.Empty, ct);
            try
            {
                await using (var db = await factory.CreateDbContextAsync(ct))
                {
                    await StudyMaterialSync.StageAsync(db, await media.ResolveRootAsync(ct), _clock(), ct);
                }
                await MaterializeMetadataAsync(ct);
                await MaterializeBlobsAsync(ct);
                var pushed = await PushOutboxAsync(baseUrl, token, current, manual, ct);
                var uploaded = await UploadBlobsAsync(baseUrl, token, current, manual, ct);
                var pulled = await PullChangesAsync(baseUrl, token, current, ct);
                var (downloaded, downloadNote) = await DownloadBlobsAsync(baseUrl, token, current, ct);
                downloaded += await DownloadStudyMaterialsAsync(baseUrl, token, current, ct);
                await SetMetaAsync(KeyLastSyncAt, _clock().ToString(System.Globalization.CultureInfo.InvariantCulture), ct);
                await SetMetaAsync(KeyLastStatus, SyncStates.Success, ct);
                await SetMetaAsync(KeyLastError, downloadNote ?? string.Empty, ct);
                return await ReportAsync(
                    SyncStates.Success,
                    downloadNote,
                    pushed,
                    uploaded,
                    downloaded,
                    pulled,
                    ct);
            }
            catch (NetworkException error)
            {
                await SetMetaAsync(KeyLastStatus, SyncStates.Offline, ct);
                await SetMetaAsync(KeyLastError, error.Message, ct);
                return await ReportAsync(SyncStates.Offline, error.Message, ct);
            }
            catch (ApiException error)
            {
                var message = error.Detail ?? error.Code ?? error.Message;
                await SetMetaAsync(KeyLastStatus, SyncStates.Error, ct);
                await SetMetaAsync(KeyLastError, message, ct);
                return await ReportAsync(SyncStates.Error, message, ct);
            }
            catch (OperationCanceledException)
            {
                await SetMetaAsync(KeyLastStatus, SyncStates.Idle, ct);
                throw;
            }
            catch (Exception error)
            {
                await SetMetaAsync(KeyLastStatus, SyncStates.Error, ct);
                await SetMetaAsync(KeyLastError, error.Message, ct);
                return await ReportAsync(SyncStates.Error, error.Message, ct);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<SyncOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var meta = await db.SyncMeta.AsNoTracking().ToDictionaryAsync(m => m.Key, m => m.Value, ct);
        var pending = await db.SyncOutbox.AsNoTracking()
            .CountAsync(o => o.State == SyncOutboxEntity.StatePending ||
                             o.State == SyncOutboxEntity.StateInFlight, ct);
        var rejected = await db.SyncOutbox.AsNoTracking()
            .CountAsync(o => o.State == SyncOutboxEntity.StateRejected, ct);
        var pendingBlobs = await db.BlobUploads.AsNoTracking()
            .CountAsync(b => b.State == BlobUploadEntity.StatePending ||
                             b.State == BlobUploadEntity.StateUploading, ct);
        var pendingDownloads = await db.Lectures.AsNoTracking()
            .CountAsync(l => l.DeletedAt == null && l.AudioSha256 != null && l.PlaybackPath == null, ct);
        var conflicts = await db.SyncConflicts.AsNoTracking().CountAsync(ct);
        var token = await secrets.LoadAsync(DeviceTokenSecret, ct);
        var paired = !string.IsNullOrWhiteSpace(token);
        var pairingId = meta.GetValueOrDefault(KeyPairingId);
        var scopes = meta.GetValueOrDefault(KeyScopes)?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? Array.Empty<string>();
        var lastSync = meta.GetValueOrDefault(KeyLastSyncAt);
        return new SyncOverview(
            paired,
            meta.GetValueOrDefault(KeyDeviceId),
            meta.GetValueOrDefault(KeyDeviceName),
            scopes,
            !paired && !string.IsNullOrWhiteSpace(pairingId),
            long.TryParse(meta.GetValueOrDefault(KeyPairingExpires), out var expires) ? expires : null,
            pending,
            rejected,
            pendingBlobs,
            pendingDownloads,
            conflicts,
            long.TryParse(lastSync, out var last) ? last : null,
            meta.GetValueOrDefault(KeyLastStatus) ?? SyncStates.Idle,
            NullIfBlank(meta.GetValueOrDefault(KeyLastError)),
            long.TryParse(meta.GetValueOrDefault(KeyCursor), out var cursor) ? cursor : 0);
    }

    public async Task<IReadOnlyList<ConflictInfo>> GetConflictsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conflicts = await db.SyncConflicts.AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);
        return conflicts.Select(c => new ConflictInfo(
            c.EntityType,
            c.EntityId,
            TitleFromPayload(c.LocalPayload) ?? TitleFromPayload(c.ServerPayload) ?? c.EntityId,
            c.LocalPayload,
            c.ServerPayload,
            c.ServerRev,
            c.ServerDeleted,
            c.CreatedAt)).ToArray();
    }

    public async Task<bool> ResolveConflictAsync(
        string entityType,
        string entityId,
        bool keepLocal,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conflict = await db.SyncConflicts.FirstOrDefaultAsync(
            c => c.EntityType == entityType && c.EntityId == entityId, ct);
        if (conflict is null)
        {
            return false;
        }

        if (keepLocal)
        {
            var local = await LoadEntityAsync(db, entityType, entityId, ct);
            if (local is null)
            {
                db.SyncConflicts.Remove(conflict);
                await db.SaveChangesAsync(ct);
                return true;
            }

            var deleted = IsDeleted(local);
            var op = deleted ? "delete" : "upsert";
            var localRev = LocalRev(local);
            var existing = await db.SyncOutbox.FirstOrDefaultAsync(
                o => o.EntityType == entityType && o.EntityId == entityId, ct);
            if (existing is not null)
            {
                existing.Op = op;
                existing.BaseRev = conflict.ServerRev;
                existing.LocalRev = localRev;
                existing.State = SyncOutboxEntity.StatePending;
                existing.Attempts = 0;
                existing.NextAttemptAt = 0;
                existing.LastError = null;
            }
            else
            {
                db.SyncOutbox.Add(new SyncOutboxEntity
                {
                    OpId = UuidV7.NewId(_clock()),
                    EntityType = entityType,
                    EntityId = entityId,
                    Op = op,
                    BaseRev = conflict.ServerRev,
                    LocalRev = localRev,
                    State = SyncOutboxEntity.StatePending,
                    CreatedAt = _clock(),
                });
            }
        }
        else
        {
            if (conflict.ServerDeleted)
            {
                await ApplyDeleteAsync(db, entityType, entityId, conflict.ServerRev, ct);
            }
            else if (conflict.ServerPayload is not null)
            {
                await ApplyUpsertAsync(db, entityType, entityId, conflict.ServerRev, conflict.ServerPayload, ct);
            }

            var outbox = await db.SyncOutbox.FirstOrDefaultAsync(
                o => o.EntityType == entityType && o.EntityId == entityId, ct);
            if (outbox is not null)
            {
                db.SyncOutbox.Remove(outbox);
            }
        }

        db.SyncConflicts.Remove(conflict);
        db.SyncEvents.Add(NewEvent(
            entityType,
            entityId,
            keepLocal ? "conflict_keep_local" : "conflict_use_server",
            conflict.ServerRev,
            null));
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<SyncEventInfo>> GetRecentEventsAsync(
        int limit = 100,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var events = await db.SyncEvents.AsNoTracking()
            .OrderByDescending(e => e.OccurredAt)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync(ct);
        return events.Select(e => new SyncEventInfo(
            e.Id,
            e.EntityType,
            e.EntityId,
            e.Status,
            e.Rev,
            e.Detail,
            e.OccurredAt)).ToArray();
    }

    public string? BaseUrlForDisplay(AppSettings current) => BaseUrl(current);

    private async Task<SyncReport> ReportAsync(
        string status,
        string? message,
        CancellationToken ct)
    {
        var overview = await GetOverviewAsync(ct);
        return new SyncReport(
            status,
            message,
            PendingOps: overview.PendingOps,
            PendingBlobs: overview.PendingBlobs,
            Conflicts: overview.Conflicts);
    }

    private async Task<SyncReport> ReportAsync(
        string status,
        string? message,
        int pushed,
        int uploaded,
        int downloaded,
        int pulled,
        CancellationToken ct)
    {
        var overview = await GetOverviewAsync(ct);
        return new SyncReport(
            status,
            message,
            pushed,
            uploaded,
            downloaded,
            pulled,
            overview.PendingOps,
            overview.PendingBlobs,
            overview.Conflicts);
    }

    private async Task MaterializeMetadataAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conflicts = await db.SyncConflicts.AsNoTracking()
            .Select(c => new { c.EntityType, c.EntityId })
            .ToListAsync(ct);
        var conflictKeys = conflicts
            .Select(c => $"{c.EntityType}|{c.EntityId}")
            .ToHashSet(StringComparer.Ordinal);

        var dirty = new List<(string Type, string Id, long Rev, long? SyncedRev, bool Deleted)>();
        dirty.AddRange(await LoadDirtyAsync(
            db.Courses.AsNoTracking(),
            "course",
            c => c.DeletedAt != null || c.SyncedRev == null || c.Rev != c.SyncedRev,
            c => new DirtyRow(c.Id, c.Rev, c.SyncedRev, c.DeletedAt != null),
            ct));
        dirty.AddRange(await LoadDirtyAsync(
            db.Lectures.AsNoTracking(),
            "lecture",
            l => l.DeletedAt != null || l.SyncedRev == null || l.Rev != l.SyncedRev,
            l => new DirtyRow(l.Id, l.Rev, l.SyncedRev, l.DeletedAt != null),
            ct));
        dirty.AddRange(await LoadDirtyAsync(
            db.Notes.AsNoTracking(),
            "note",
            n => n.DeletedAt != null || n.SyncedRev == null || n.Rev != n.SyncedRev,
            n => new DirtyRow(n.Id, n.Rev, n.SyncedRev, n.DeletedAt != null),
            ct));
        dirty.AddRange(await LoadDirtyAsync(
            db.Bookmarks.AsNoTracking(),
            "bookmark",
            b => b.DeletedAt != null || b.SyncedRev == null || b.Rev != b.SyncedRev,
            b => new DirtyRow(b.Id, b.Rev, b.SyncedRev, b.DeletedAt != null),
            ct));
        dirty.AddRange(await LoadDirtyAsync(
            db.RecordingSegments.AsNoTracking(),
            "recording_segment",
            s => s.DeletedAt != null || s.SyncedRev == null || s.Rev != s.SyncedRev,
            s => new DirtyRow(s.Id, s.Rev, s.SyncedRev, s.DeletedAt != null),
            ct));
        dirty.AddRange(await LoadDirtyAsync(
            db.StudyMaterialSync.AsNoTracking(), SyncEntityTypes.StudyMaterial,
            s => s.SyncedRev == null || s.Rev != s.SyncedRev,
            s => new DirtyRow(s.Id, s.Rev, s.SyncedRev, s.Deleted), ct));

        foreach (var row in dirty.OrderBy(d => SyncEntityTypes.Priority(d.Type)))
        {
            if (conflictKeys.Contains($"{row.Type}|{row.Id}"))
            {
                continue;
            }

            var existing = await db.SyncOutbox.FirstOrDefaultAsync(
                o => o.EntityType == row.Type && o.EntityId == row.Id, ct);
            var op = row.Deleted ? "delete" : "upsert";
            if (existing is null)
            {
                db.SyncOutbox.Add(new SyncOutboxEntity
                {
                    OpId = UuidV7.NewId(_clock()),
                    EntityType = row.Type,
                    EntityId = row.Id,
                    Op = op,
                    BaseRev = row.SyncedRev ?? 0,
                    LocalRev = row.Rev,
                    State = SyncOutboxEntity.StatePending,
                    CreatedAt = _clock(),
                });
                continue;
            }

            if (existing.State == SyncOutboxEntity.StatePending)
            {
                existing.Op = op;
                existing.LocalRev = row.Rev;
            }
            else if (existing.State == SyncOutboxEntity.StateRejected && row.Rev > existing.LocalRev)
            {
                existing.Op = op;
                existing.BaseRev = row.SyncedRev ?? existing.BaseRev;
                existing.LocalRev = row.Rev;
                existing.State = SyncOutboxEntity.StatePending;
                existing.Attempts = 0;
                existing.NextAttemptAt = 0;
                existing.LastError = null;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private sealed record DirtyRow(string Id, long Rev, long? SyncedRev, bool Deleted);

    private static async Task<IReadOnlyList<(string Type, string Id, long Rev, long? SyncedRev, bool Deleted)>>
        LoadDirtyAsync<T>(
            IQueryable<T> query,
            string type,
            System.Linq.Expressions.Expression<Func<T, bool>> predicate,
            Func<T, DirtyRow> map,
            CancellationToken ct)
    {
        var rows = await query.Where(predicate).ToListAsync(ct);
        return rows.Select(row =>
        {
            var dirty = map(row);
            return (type, dirty.Id, dirty.Rev, dirty.SyncedRev, dirty.Deleted);
        }).ToArray();
    }


    private async Task MaterializeBlobsAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lectures = await db.Lectures
            .Where(l => l.DeletedAt == null && l.PlaybackPath != null &&
                        (l.SyncedRev == null || l.Rev != l.SyncedRev))
            .ToListAsync(ct);
        foreach (var lecture in lectures)
        {
            if (lecture.PlaybackPath is not { } path || !File.Exists(path))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(lecture.AudioSha256))
            {
                var (sha, size) = await MediaLibrary.ComputeSha256Async(path, ct);
                lecture.AudioSha256 = sha;
                lecture.AudioSizeBytes = size;
                lecture.AudioMimeType ??= "audio/mp4";
                lecture.AudioFilename ??= Path.GetFileName(path);
            }

            if (await db.BlobUploads.AnyAsync(b => b.Sha256 == lecture.AudioSha256, ct))
            {
                continue;
            }

            var now = _clock();
            db.BlobUploads.Add(new BlobUploadEntity
            {
                Sha256 = lecture.AudioSha256!,
                EntityType = SyncEntityTypes.Lecture,
                EntityId = lecture.Id,
                FilePath = path,
                FileName = lecture.AudioFilename ?? Path.GetFileName(path),
                MimeType = lecture.AudioMimeType ?? "audio/mp4",
                SizeBytes = lecture.AudioSizeBytes ?? new FileInfo(path).Length,
                State = BlobUploadEntity.StatePending,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<int> PushOutboxAsync(
        string baseUrl,
        string token,
        AppSettings current,
        bool ignoreBackoff,
        CancellationToken ct)
    {
        var pushed = 0;
        for (var round = 0; round < MaxPushRounds; round++)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var now = _clock();
            var rows = await db.SyncOutbox
                .Where(o => o.State == SyncOutboxEntity.StatePending &&
                            (ignoreBackoff || o.NextAttemptAt <= now))
                .OrderBy(o => o.CreatedAt)
                .Take(MaxOpsPerBatch)
                .ToListAsync(ct);
            if (rows.Count == 0)
            {
                break;
            }

            var operations = new List<PushOperation>();
            var rowsByOp = new Dictionary<string, SyncOutboxEntity>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var payload = row.Op == "delete"
                    ? null
                    : await PayloadForAsync(db, row.EntityType, row.EntityId, ct);
                if (row.Op != "delete" && payload is null)
                {
                    row.State = SyncOutboxEntity.StateRejected;
                    row.Attempts += 1;
                    row.NextAttemptAt = long.MaxValue;
                    row.LastError = "Entitatea nu mai există local.";
                    continue;
                }

                row.State = SyncOutboxEntity.StateInFlight;
                row.Attempts += 1;
                row.NextAttemptAt = 0;
                operations.Add(new PushOperation(
                    row.OpId,
                    row.EntityType,
                    row.EntityId,
                    row.Op,
                    row.BaseRev,
                    payload));
                rowsByOp[row.OpId] = row;
            }

            await db.SaveChangesAsync(ct);
            if (operations.Count == 0)
            {
                continue;
            }

            try
            {
                var response = await api.PushAsync(
                    baseUrl,
                    token,
                    operations,
                    UuidV7.NewId(_clock()),
                    current.TlsCaPin,
                    ct);
                await ApplyPushResultsAsync(operations, rowsByOp, response, ct);
                pushed += operations.Count;
            }
            catch (NetworkException)
            {
                await MarkPushPendingAsync(rowsByOp, "Rețeaua nu răspunde.", ct);
                throw;
            }
            catch (ApiException error)
            {
                if (error.Retryable)
                {
                    await MarkPushPendingAsync(rowsByOp, error.Detail ?? error.Code, ct);
                    throw;
                }

                await using var dbError = await factory.CreateDbContextAsync(ct);
                foreach (var row in rowsByOp.Values)
                {
                    var tracked = await dbError.SyncOutbox.FirstOrDefaultAsync(o => o.OpId == row.OpId, ct);
                    if (tracked is not null)
                    {
                        tracked.State = SyncOutboxEntity.StateRejected;
                        tracked.Attempts += 1;
                        tracked.NextAttemptAt = long.MaxValue;
                        tracked.LastError = error.Detail ?? error.Code ?? "Cerere respinsă.";
                    }
                }

                await dbError.SaveChangesAsync(ct);
                throw;
            }
        }

        return pushed;
    }

    private async Task MarkPushPendingAsync(
        IReadOnlyDictionary<string, SyncOutboxEntity> rows,
        string? error,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        foreach (var row in rows.Values)
        {
            var tracked = await db.SyncOutbox.FirstOrDefaultAsync(o => o.OpId == row.OpId, ct);
            if (tracked is null)
            {
                continue;
            }

            tracked.State = SyncOutboxEntity.StatePending;
            tracked.NextAttemptAt = _clock() + BackoffMs(tracked.Attempts);
            tracked.LastError = error;
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyPushResultsAsync(
        IReadOnlyList<PushOperation> operations,
        IReadOnlyDictionary<string, SyncOutboxEntity> rowsByOp,
        PushResponse response,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        foreach (var operation in operations)
        {
            var snapshot = rowsByOp[operation.OpId];
            var result = response.Results.FirstOrDefault(r => r.OpId == operation.OpId);
            var tracked = await db.SyncOutbox.FirstOrDefaultAsync(o => o.OpId == operation.OpId, ct);
            if (result is null)
            {
                if (tracked is not null)
                {
                    tracked.State = SyncOutboxEntity.StatePending;
                    tracked.Attempts += 1;
                    tracked.NextAttemptAt = _clock() + BackoffMs(tracked.Attempts);
                    tracked.LastError = "Răspuns incomplet de la server.";
                }

                continue;
            }

            switch (result.Status)
            {
                case "applied":
                case "duplicate":
                    await MarkSyncedAsync(
                        db,
                        operation.EntityType,
                        operation.EntityId,
                        result.Rev ?? 0,
                        snapshot.LocalRev,
                        ct);
                    if (tracked is not null)
                    {
                        db.SyncOutbox.Remove(tracked);
                    }

                    db.SyncEvents.Add(NewEvent(
                        operation.EntityType,
                        operation.EntityId,
                        result.Status == "applied" ? "pushed" : "duplicate",
                        result.Rev ?? 0,
                        null));
                    break;
                case "conflict":
                    var localPayload = await PayloadForAsync(
                        db,
                        operation.EntityType,
                        operation.EntityId,
                        ct) ?? "{}";
                    var existingConflict = await db.SyncConflicts.FirstOrDefaultAsync(
                        c => c.EntityType == operation.EntityType && c.EntityId == operation.EntityId, ct);
                    if (existingConflict is null)
                    {
                        db.SyncConflicts.Add(new SyncConflictEntity
                        {
                            EntityType = operation.EntityType,
                            EntityId = operation.EntityId,
                            LocalPayload = localPayload,
                            ServerPayload = result.CurrentJson,
                            ServerRev = result.Rev ?? 0,
                            ServerDeleted = result.CurrentDeleted,
                            CreatedAt = _clock(),
                        });
                    }

                    if (tracked is not null)
                    {
                        tracked.State = SyncOutboxEntity.StateConflict;
                        tracked.LastError = result.Detail;
                    }

                    db.SyncEvents.Add(NewEvent(
                        operation.EntityType,
                        operation.EntityId,
                        "conflict",
                        result.Rev ?? 0,
                        result.Detail));
                    break;
                case "rejected":
                    if (tracked is not null)
                    {
                        tracked.State = SyncOutboxEntity.StateRejected;
                        tracked.Attempts += 1;
                        tracked.NextAttemptAt = long.MaxValue;
                        tracked.LastError = result.Detail ?? "Operație respinsă.";
                    }

                    db.SyncEvents.Add(NewEvent(
                        operation.EntityType,
                        operation.EntityId,
                        "rejected",
                        result.Rev ?? 0,
                        result.Detail));
                    break;
                default:
                    if (tracked is not null)
                    {
                        tracked.State = SyncOutboxEntity.StatePending;
                        tracked.Attempts += 1;
                        tracked.NextAttemptAt = _clock() + BackoffMs(tracked.Attempts);
                        tracked.LastError = result.Detail ?? $"Status necunoscut: {result.Status}";
                    }

                    break;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task MarkSyncedAsync(
        LectureCompanionDbContext db,
        string entityType,
        string entityId,
        long serverRev,
        long localRevSnapshot,
        CancellationToken ct)
    {
        switch (entityType)
        {
            case SyncEntityTypes.StudyMaterial:
            {
                var entity = await db.StudyMaterialSync.FindAsync([entityId], ct);
                if (entity is not null)
                {
                    if (entity.Rev <= localRevSnapshot) entity.Rev = serverRev;
                    entity.SyncedRev = serverRev;
                }
                break;
            }
            case SyncEntityTypes.Course:
            {
                var entity = await db.Courses.FirstOrDefaultAsync(c => c.Id == entityId, ct);
                if (entity is not null)
                {
                    if (entity.Rev <= localRevSnapshot)
                    {
                        entity.Rev = serverRev;
                    }

                    entity.SyncedRev = serverRev;
                }

                break;
            }
            case SyncEntityTypes.Lecture:
            {
                var entity = await db.Lectures.FirstOrDefaultAsync(l => l.Id == entityId, ct);
                if (entity is not null)
                {
                    if (entity.Rev <= localRevSnapshot)
                    {
                        entity.Rev = serverRev;
                    }

                    entity.SyncedRev = serverRev;
                }

                break;
            }
            case SyncEntityTypes.Note:
            {
                var entity = await db.Notes.FirstOrDefaultAsync(n => n.Id == entityId, ct);
                if (entity is not null)
                {
                    if (entity.Rev <= localRevSnapshot)
                    {
                        entity.Rev = serverRev;
                    }

                    entity.SyncedRev = serverRev;
                }

                break;
            }
            case SyncEntityTypes.Bookmark:
            {
                var entity = await db.Bookmarks.FirstOrDefaultAsync(b => b.Id == entityId, ct);
                if (entity is not null)
                {
                    if (entity.Rev <= localRevSnapshot)
                    {
                        entity.Rev = serverRev;
                    }

                    entity.SyncedRev = serverRev;
                }

                break;
            }
            case SyncEntityTypes.RecordingSegment:
            {
                var entity = await db.RecordingSegments.FirstOrDefaultAsync(s => s.Id == entityId, ct);
                if (entity is not null)
                {
                    if (entity.Rev <= localRevSnapshot)
                    {
                        entity.Rev = serverRev;
                    }

                    entity.SyncedRev = serverRev;
                }

                break;
            }
        }
    }

    private async Task<int> UploadBlobsAsync(
        string baseUrl,
        string token,
        AppSettings current,
        bool ignoreBackoff,
        CancellationToken ct)
    {
        var uploaded = 0;
        for (var round = 0; round < MaxUploadRounds; round++)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var now = _clock();
            var rows = await db.BlobUploads
                .Where(b => (b.State == BlobUploadEntity.StatePending ||
                             b.State == BlobUploadEntity.StateUploading) &&
                            (ignoreBackoff || b.NextAttemptAt <= now))
                .OrderBy(b => b.CreatedAt)
                .Take(4)
                .ToListAsync(ct);
            if (rows.Count == 0)
            {
                break;
            }

            foreach (var row in rows)
            {
                try
                {
                    if (await UploadOneAsync(row, baseUrl, token, current, ct))
                    {
                        uploaded += 1;
                    }
                }
                catch (NetworkException)
                {
                    // Keep upload_id/offset so the next attempt resumes.
                    await MarkBlobPendingAsync(row.Sha256, null, ct);
                    throw;
                }
                catch (ApiException error)
                {
                    if (error.Retryable)
                    {
                        await MarkBlobPendingAsync(row.Sha256, error.Detail ?? error.Code, ct);
                        throw;
                    }

                    await SetBlobFailedAsync(
                        row.Sha256,
                        error.Detail ?? error.Code ?? "Upload respins.",
                        ct);
                }
            }
        }

        return uploaded;
    }

    private async Task<bool> UploadOneAsync(
        BlobUploadEntity row,
        string baseUrl,
        string token,
        AppSettings current,
        CancellationToken ct)
    {
        if (!File.Exists(row.FilePath))
        {
            await SetBlobFailedAsync(row.Sha256, "Fișierul audio nu mai există local.", ct);
            return false;
        }

        var uploadId = row.UploadId;
        var offset = row.Offset;
        var chunkSize = 8L * 1024 * 1024;
        if (uploadId is null)
        {
            var created = await api.CreateUploadAsync(
                baseUrl,
                token,
                row.Sha256,
                row.SizeBytes,
                row.MimeType,
                row.FileName,
                current.TlsCaPin,
                ct);
            if (created.AlreadyPresent)
            {
                await UpdateBlobCompletedAsync(row.Sha256, ct);
                return true;
            }

            uploadId = created.Session!.UploadId;
            offset = Math.Clamp(created.Session.Offset, 0, row.SizeBytes);
            chunkSize = Math.Clamp(created.Session.ChunkSize, 64 * 1024, 8 * 1024 * 1024);
            await UpdateBlobProgressAsync(row.Sha256, uploadId, offset, ct);
        }

        await using var stream = new FileStream(
            row.FilePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            useAsync: true);
        var buffer = new byte[chunkSize];
        while (offset < row.SizeBytes)
        {
            var length = (int)Math.Min(chunkSize, row.SizeBytes - offset);
            stream.Position = offset;
            var read = await stream.ReadAsync(buffer.AsMemory(0, length), ct);
            if (read <= 0)
            {
                break;
            }

            try
            {
                var newOffset = await api.UploadChunkAsync(
                    baseUrl,
                    token,
                    uploadId!,
                    offset,
                    read == buffer.Length ? buffer : buffer[..read],
                    current.TlsCaPin,
                    ct);
                if (newOffset <= offset)
                {
                    throw new ApiException(
                        "blob.offset_stalled",
                        "Serverul nu a avansat offset-ul.",
                        409,
                        string.Empty);
                }

                offset = Math.Min(newOffset, row.SizeBytes);
                await UpdateBlobProgressAsync(row.Sha256, uploadId, offset, ct);
            }
            catch (OffsetMismatchException mismatch)
            {
                offset = Math.Clamp(mismatch.ExpectedOffset, 0, row.SizeBytes);
                await UpdateBlobProgressAsync(row.Sha256, uploadId, offset, ct);
            }
            catch (ApiException error) when (error.Code is "blob.upload_expired" or "blob.upload_not_found")
            {
                await UpdateBlobProgressAsync(row.Sha256, null, 0, ct);
                return false;
            }
        }

        await using var verifyDb = await factory.CreateDbContextAsync(ct);
        var currentRow = await verifyDb.BlobUploads.FirstOrDefaultAsync(b => b.Sha256 == row.Sha256, ct);
        if (currentRow is null)
        {
            return false;
        }

        currentRow.UploadId = uploadId;
        currentRow.Offset = row.SizeBytes;
        await verifyDb.SaveChangesAsync(ct);

        return await CompleteBlobAsync(currentRow, uploadId!, baseUrl, token, current.TlsCaPin, ct);
    }

    private async Task<bool> CompleteBlobAsync(
        BlobUploadEntity row,
        string uploadId,
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct)
    {
        try
        {
            var result = await api.CompleteUploadAsync(baseUrl, token, uploadId, pin, ct);
            if (!result.Verified)
            {
                await SetBlobFailedAsync(row.Sha256, "Checksum-ul nu a fost verificat.", ct);
                return false;
            }

            await UpdateBlobCompletedAsync(row.Sha256, ct);
            return true;
        }
        catch (ApiException error) when (error.Code == "blob.checksum_mismatch")
        {
            var attempts = row.Attempts + 1;
            var failed = attempts >= MaxChecksumAttempts;
            await using var db = await factory.CreateDbContextAsync(ct);
            var tracked = await db.BlobUploads.FirstOrDefaultAsync(b => b.Sha256 == row.Sha256, ct);
            if (tracked is not null)
            {
                tracked.UploadId = null;
                tracked.Offset = 0;
                tracked.State = failed ? BlobUploadEntity.StateFailed : BlobUploadEntity.StatePending;
                tracked.Attempts = attempts;
                tracked.NextAttemptAt = failed ? long.MaxValue : _clock() + BackoffMs(attempts);
                tracked.LastError = error.Detail ?? error.Code;
                tracked.UpdatedAt = _clock();
            }

            await db.SaveChangesAsync(ct);
            return false;
        }
    }

    private async Task UpdateBlobProgressAsync(
        string sha,
        string? uploadId,
        long offset,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var tracked = await db.BlobUploads.FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (tracked is null)
        {
            return;
        }

        tracked.UploadId = uploadId;
        tracked.Offset = offset;
        tracked.State = BlobUploadEntity.StateUploading;
        tracked.UpdatedAt = _clock();
        tracked.LastError = null;
        await db.SaveChangesAsync(ct);
    }

    private async Task UpdateBlobCompletedAsync(string sha, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var tracked = await db.BlobUploads.FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (tracked is null)
        {
            return;
        }

        tracked.State = BlobUploadEntity.StateCompleted;
        tracked.Offset = tracked.SizeBytes;
        tracked.UpdatedAt = _clock();
        tracked.LastError = null;
        await db.SaveChangesAsync(ct);
    }

    private async Task MarkBlobPendingAsync(string sha, string? error, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var tracked = await db.BlobUploads.FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (tracked is null)
        {
            return;
        }

        tracked.State = BlobUploadEntity.StatePending;
        tracked.NextAttemptAt = _clock() + BackoffMs(tracked.Attempts);
        tracked.LastError = error;
        tracked.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    private async Task SetBlobFailedAsync(string sha, string error, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var tracked = await db.BlobUploads.FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (tracked is null)
        {
            return;
        }

        tracked.State = BlobUploadEntity.StateFailed;
        tracked.NextAttemptAt = long.MaxValue;
        tracked.LastError = error;
        tracked.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    private async Task<int> PullChangesAsync(
        string baseUrl,
        string token,
        AppSettings current,
        CancellationToken ct)
    {
        var applied = 0;
        for (var page = 0; page < MaxPullPages; page++)
        {
            long cursor;
            await using (var readDb = await factory.CreateDbContextAsync(ct))
            {
                cursor = long.TryParse(await GetMetaAsync(readDb, KeyCursor, ct), out var value) ? value : 0;
            }

            var response = await api.ChangesAsync(baseUrl, token, cursor, 200, current.TlsCaPin, ct);
            if (response.Changes.Count == 0)
            {
                await SetMetaAsync(KeyCursor, response.NextSince.ToString(), ct);
                break;
            }

            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            foreach (var change in response.Changes
                         .OrderBy(c => SyncEntityTypes.Priority(c.EntityType))
                         .ThenBy(c => c.ChangeSeq))
            {
                await ApplyChangeAsync(db, change, ct);
            }

            await PutMetaAsync(db, KeyCursor, response.NextSince.ToString(), ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            applied += response.Changes.Count;
            if (!response.HasMore)
            {
                break;
            }
        }

        return applied;
    }

    private async Task ApplyChangeAsync(
        LectureCompanionDbContext db,
        ChangeItem change,
        CancellationToken ct)
    {
        var type = change.EntityType.ToLowerInvariant();
        if (!SyncEntityTypes.All.Contains(type, StringComparer.Ordinal))
        {
            return;
        }

        var conflict = await db.SyncConflicts.FirstOrDefaultAsync(
            c => c.EntityType == type && c.EntityId == change.EntityId, ct);
        if (conflict is not null)
        {
            return;
        }

        var knownRev = await SyncedRevAsync(db, type, change.EntityId, ct);
        if (knownRev is not null && knownRev >= change.Rev)
        {
            // A replay of an acknowledged revision must not discard newer offline work.

            return;
        }

        var outbox = await db.SyncOutbox.FirstOrDefaultAsync(
            o => o.EntityType == type && o.EntityId == change.EntityId, ct);
        if (outbox is not null)
        {
            if (outbox.State == SyncOutboxEntity.StateRejected)
            {
                return;
            }

            var localPayload = await PayloadForAsync(db, type, change.EntityId, ct) ?? "{}";
            if (await db.SyncConflicts.FirstOrDefaultAsync(
                    c => c.EntityType == type && c.EntityId == change.EntityId, ct) is null)
            {
                db.SyncConflicts.Add(new SyncConflictEntity
                {
                    EntityType = type,
                    EntityId = change.EntityId,
                    LocalPayload = localPayload,
                    ServerPayload = change.PayloadJson,
                    ServerRev = change.Rev,
                    ServerDeleted = change.Deleted,
                    CreatedAt = _clock(),
                });
            }

            if (outbox.State is SyncOutboxEntity.StatePending or SyncOutboxEntity.StateInFlight)
            {
                outbox.State = SyncOutboxEntity.StateConflict;
                outbox.LastError = "Entitatea a fost modificată și pe server.";
            }

            return;
        }

        if (change.Deleted)
        {
            await ApplyDeleteAsync(db, type, change.EntityId, change.Rev, ct);
        }
        else if (change.PayloadJson is not null)
        {
            await ApplyUpsertAsync(db, type, change.EntityId, change.Rev, change.PayloadJson, ct);
        }
    }

    private async Task ApplyUpsertAsync(
        LectureCompanionDbContext db,
        string type,
        string entityId,
        long rev,
        string payloadJson,
        CancellationToken ct)
    {
        var node = JsonNode.Parse(payloadJson) as JsonObject;
        if (node is null)
        {
            return;
        }

        using var document = System.Text.Json.JsonDocument.Parse(payloadJson);
        var json = document.RootElement;
        switch (type)
        {
            case SyncEntityTypes.StudyMaterial:
            {
                var manifest = StudyMaterialSync.Manifest.Read(payloadJson);
                var entity = await db.StudyMaterialSync.FindAsync([entityId], ct);
                if (entity is null)
                {
                    entity = new StudyMaterialSyncEntity { Id = entityId };
                    db.StudyMaterialSync.Add(entity);
                }
                entity.LectureId = manifest.LectureId;
                entity.Kind = manifest.Kind;
                entity.Title = manifest.Title;
                entity.CreatedAt = manifest.CreatedAt;
                entity.Sha256 = manifest.Sha256;
                entity.SizeBytes = manifest.SizeBytes;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                entity.Deleted = false;
                break;
            }
            case SyncEntityTypes.Course:
            {
                var mapped = SyncPayloadMapper.CourseFromJson(json, entityId, rev);
                var existing = db.Courses.Local.FirstOrDefault(c => c.Id == entityId) ??
                               await db.Courses.FirstOrDefaultAsync(c => c.Id == entityId, ct);
                if (existing is null)
                {
                    db.Courses.Add(mapped);
                }
                else if (existing.SyncedRev is null || existing.SyncedRev < rev)
                {
                    db.Entry(existing).CurrentValues.SetValues(mapped);
                }

                break;
            }
            case SyncEntityTypes.Lecture:
            {
                var existing = db.Lectures.Local.FirstOrDefault(l => l.Id == entityId) ??
                               await db.Lectures.FirstOrDefaultAsync(l => l.Id == entityId, ct);
                var mapped = SyncPayloadMapper.LectureFromJson(json, entityId, rev, existing);
                if (mapped.CourseId is not null &&
                    !await db.Courses.AnyAsync(c => c.Id == mapped.CourseId, ct) &&
                    !db.Courses.Local.Any(c => c.Id == mapped.CourseId))
                {
                    mapped.CourseId = null;
                }

                if (existing is null)
                {
                    db.Lectures.Add(mapped);
                }
                else if (existing.SyncedRev is null || existing.SyncedRev < rev)
                {
                    mapped.PlaybackPath = existing.PlaybackPath;
                    db.Entry(existing).CurrentValues.SetValues(mapped);
                }

                break;
            }
            case SyncEntityTypes.Note:
            {
                var existing = db.Notes.Local.FirstOrDefault(n => n.Id == entityId) ??
                               await db.Notes.FirstOrDefaultAsync(n => n.Id == entityId, ct);
                var mapped = SyncPayloadMapper.NoteFromJson(json, entityId, rev, existing);
                if (!await db.Lectures.AnyAsync(l => l.Id == mapped.LectureId, ct) &&
                    !db.Lectures.Local.Any(l => l.Id == mapped.LectureId))
                {
                    return;
                }

                if (existing is null)
                {
                    db.Notes.Add(mapped);
                }
                else if (existing.SyncedRev is null || existing.SyncedRev < rev)
                {
                    db.Entry(existing).CurrentValues.SetValues(mapped);
                }

                break;
            }
            case SyncEntityTypes.Bookmark:
            {
                var existing = db.Bookmarks.Local.FirstOrDefault(b => b.Id == entityId) ??
                               await db.Bookmarks.FirstOrDefaultAsync(b => b.Id == entityId, ct);
                var mapped = SyncPayloadMapper.BookmarkFromJson(json, entityId, rev, existing);
                if (!await db.Lectures.AnyAsync(l => l.Id == mapped.LectureId, ct) &&
                    !db.Lectures.Local.Any(l => l.Id == mapped.LectureId))
                {
                    return;
                }

                if (existing is null)
                {
                    db.Bookmarks.Add(mapped);
                }
                else if (existing.SyncedRev is null || existing.SyncedRev < rev)
                {
                    db.Entry(existing).CurrentValues.SetValues(mapped);
                }

                break;
            }
            case SyncEntityTypes.RecordingSegment:
            {
                var existing = db.RecordingSegments.Local.FirstOrDefault(s => s.Id == entityId) ??
                               await db.RecordingSegments.FirstOrDefaultAsync(s => s.Id == entityId, ct);
                var mapped = SyncPayloadMapper.SegmentFromJson(json, entityId, rev, existing);
                if (!await db.Lectures.AnyAsync(l => l.Id == mapped.LectureId, ct) &&
                    !db.Lectures.Local.Any(l => l.Id == mapped.LectureId))
                {
                    return;
                }

                if (existing is null)
                {
                    db.RecordingSegments.Add(mapped);
                }
                else if (existing.SyncedRev is null || existing.SyncedRev < rev)
                {
                    db.Entry(existing).CurrentValues.SetValues(mapped);
                }

                break;
            }
        }

        db.SyncEvents.Add(NewEvent(type, entityId, "pulled", rev, null));
    }

    private async Task ApplyDeleteAsync(
        LectureCompanionDbContext db,
        string type,
        string entityId,
        long rev,
        CancellationToken ct)
    {
        var now = _clock();
        switch (type)
        {
            case SyncEntityTypes.StudyMaterial:
            {
                var entity = await db.StudyMaterialSync.FindAsync([entityId], ct);
                if (entity is null)
                {
                    entity = new StudyMaterialSyncEntity { Id = entityId };
                    db.StudyMaterialSync.Add(entity);
                }
                entity.Deleted = true;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                break;
            }
            case SyncEntityTypes.Course:
            {
                var entity = db.Courses.Local.FirstOrDefault(c => c.Id == entityId) ??
                             await db.Courses.FirstOrDefaultAsync(c => c.Id == entityId, ct);
                if (entity is null || entity.SyncedRev is not null && entity.SyncedRev >= rev)
                {
                    return;
                }

                entity.DeletedAt = now;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                foreach (var lecture in await db.Lectures.Where(l => l.CourseId == entityId).ToListAsync(ct))
                {
                    lecture.CourseId = null;
                    if (lecture.SyncedRev is not null)
                    {
                        lecture.Rev += 1;
                    }
                }

                break;
            }
            case SyncEntityTypes.Lecture:
            {
                var entity = db.Lectures.Local.FirstOrDefault(l => l.Id == entityId) ??
                             await db.Lectures.FirstOrDefaultAsync(l => l.Id == entityId, ct);
                if (entity is null || entity.SyncedRev is not null && entity.SyncedRev >= rev)
                {
                    return;
                }

                entity.DeletedAt = now;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                break;
            }
            case SyncEntityTypes.Note:
            {
                var entity = db.Notes.Local.FirstOrDefault(n => n.Id == entityId) ??
                             await db.Notes.FirstOrDefaultAsync(n => n.Id == entityId, ct);
                if (entity is null || entity.SyncedRev is not null && entity.SyncedRev >= rev)
                {
                    return;
                }

                entity.DeletedAt = now;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                break;
            }
            case SyncEntityTypes.Bookmark:
            {
                var entity = db.Bookmarks.Local.FirstOrDefault(b => b.Id == entityId) ??
                             await db.Bookmarks.FirstOrDefaultAsync(b => b.Id == entityId, ct);
                if (entity is null || entity.SyncedRev is not null && entity.SyncedRev >= rev)
                {
                    return;
                }

                entity.DeletedAt = now;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                break;
            }
            case SyncEntityTypes.RecordingSegment:
            {
                var entity = db.RecordingSegments.Local.FirstOrDefault(s => s.Id == entityId) ??
                             await db.RecordingSegments.FirstOrDefaultAsync(s => s.Id == entityId, ct);
                if (entity is null || entity.SyncedRev is not null && entity.SyncedRev >= rev)
                {
                    return;
                }

                entity.DeletedAt = now;
                entity.Rev = rev;
                entity.SyncedRev = rev;
                break;
            }
        }

        db.SyncEvents.Add(NewEvent(type, entityId, "deleted", rev, null));
    }

    private async Task<int> DownloadStudyMaterialsAsync(string baseUrl, string token, AppSettings current, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var root = await media.ResolveRootAsync(ct);
        var materials = await db.StudyMaterialSync.AsNoTracking().Where(x => !x.Deleted && x.Sha256 != null)
            .OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var downloaded = 0;
        foreach (var material in materials)
        {
            var sha = material.Sha256!;
            var path = StudyMaterialSync.PathFor(root, sha, material.Kind!);
            if (File.Exists(path)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var part = path + ".download.part";
            var offset = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (offset > material.SizeBytes)
            {
                File.Delete(part);
                offset = 0;
            }
            if (!await media.HasFreeSpaceAsync(material.SizeBytes - offset, MinFreeMargin, ct)) break;
            try
            {
                if (offset < material.SizeBytes)
                {
                    await api.DownloadBlobAsync(baseUrl, token, sha, part, offset, current.TlsCaPin, ct);
                }
                var (actualSha, size) = await MediaLibrary.ComputeSha256Async(part, ct);
                if (size != material.SizeBytes || actualSha != sha)
                {
                    File.Delete(part);
                    throw new InvalidDataException("SHA-256 sau dimensiunea materialului de studiu diferă.");
                }
                File.Move(part, path, overwrite: true);
                downloaded++;
            }
            catch (ApiException ex) when (ex.Status == 404)
            {
                // The manifest can reach a client before the blob upload completes.
            }
        }
        return downloaded;
    }

    private async Task<(int Downloaded, string? Note)> DownloadBlobsAsync(
        string baseUrl,
        string token,
        AppSettings current,
        CancellationToken ct)
    {
        var downloaded = 0;
        string? note = null;
        for (var round = 0; round < MaxDownloadRounds; round++)
        {
            List<LectureEntity> pending;
            await using (var db = await factory.CreateDbContextAsync(ct))
            {
                var candidates = await db.Lectures.AsNoTracking()
                    .Where(l => l.DeletedAt == null && l.AudioSha256 != null)
                    .OrderBy(l => l.RecordedAt)
                    .ToListAsync(ct);
                pending = candidates
                    .Where(l => l.PlaybackPath is null || !File.Exists(l.PlaybackPath))
                    .Take(6)
                    .ToList();
            }

            if (pending.Count == 0)
            {
                break;
            }

            var progressed = false;
            foreach (var lecture in pending)
            {
                try
                {
                    var result = await DownloadOneAsync(lecture, baseUrl, token, current, ct);
                    if (result.Downloaded)
                    {
                        downloaded += 1;
                        progressed = true;
                    }
                    else if (result.Note is not null)
                    {
                        note = result.Note;
                    }
                }
                catch (NetworkException)
                {
                    throw;
                }
                catch (ApiException error)
                {
                    if (error.Retryable)
                    {
                        throw;
                    }

                    async Task SaveError()
                    {
                        await SetMetaAsync(
                            DownloadErrorKey(lecture.Id),
                            error.Detail ?? error.Code ?? "descărcare respinsă",
                            ct);
                    }

                    await SaveError();
                    var (target, part) = await media.DownloadPathsAsync(lecture.Id, ct);
                    _ = target;
                    if (File.Exists(part))
                    {
                        File.Delete(part);
                    }
                }
            }

            if (!progressed)
            {
                break;
            }
        }

        return (downloaded, note);
    }

    private async Task<(bool Downloaded, string? Note)> DownloadOneAsync(
        LectureEntity lecture,
        string baseUrl,
        string token,
        AppSettings current,
        CancellationToken ct)
    {
        var sha = lecture.AudioSha256!;
        var expected = lecture.AudioSizeBytes ?? 0;
        var (target, part) = await media.DownloadPathsAsync(lecture.Id, ct);
        if (File.Exists(target))
        {
            var (existingSha, _) = await MediaLibrary.ComputeSha256Async(target, ct);
            if (existingSha.Equals(sha, StringComparison.OrdinalIgnoreCase))
            {
                await AttachRemoteAudioAsync(lecture.Id, target, sha, expected, ct);
                return (true, null);
            }

            File.Delete(target);
        }

        var offset = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (expected > 0 && offset > expected)
        {
            File.Delete(part);
            offset = 0;
        }

        var remaining = expected > 0 ? Math.Max(0, expected - offset) : expected;
        if (!await media.HasFreeSpaceAsync(remaining, MinFreeMargin, ct))
        {
            return (false, "Spațiu liber insuficient pentru descărcarea audio.");
        }

        if (expected <= 0 || offset < expected)
        {
            var result = await api.DownloadBlobAsync(
                baseUrl,
                token,
                sha,
                part,
                offset,
                current.TlsCaPin,
                ct);
            if (expected > 0 && result.TotalBytes > 0 && result.TotalBytes != expected)
            {
                File.Delete(part);
                throw new ApiException(
                    "blob.size_mismatch",
                    $"Serverul a declarat {result.TotalBytes} bytes, așteptat {expected}.",
                    422,
                    string.Empty);
            }

            offset = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (expected > 0 && offset != expected)
            {
                return (false, "Descărcarea audio a fost întreruptă; se reia.");
            }
        }

        var (actualSha, actualSize) = await MediaLibrary.ComputeSha256Async(part, ct);
        if (!actualSha.Equals(sha, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(part);
            var attempts = await IncrementDownloadAttemptsAsync(lecture.Id, ct);
            var failed = attempts >= MaxChecksumAttempts;
            await SetMetaAsync(
                DownloadErrorKey(lecture.Id),
                failed
                    ? $"Checksum audio greșit după {attempts} încercări."
                    : "Checksum audio greșit; se reia descărcarea.",
                ct);
            return (false, failed ? "Checksum audio greșit." : null);
        }

        if (File.Exists(target))
        {
            File.Delete(target);
        }

        File.Move(part, target, overwrite: true);
        await AttachRemoteAudioAsync(lecture.Id, target, sha, expected > 0 ? expected : actualSize, ct);
        return (true, null);
    }

    private async Task AttachRemoteAudioAsync(
        string lectureId,
        string path,
        string sha,
        long size,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lecture = await db.Lectures.FirstOrDefaultAsync(l => l.Id == lectureId, ct);
        if (lecture is null)
        {
            return;
        }

        lecture.PlaybackPath = path;
        lecture.AudioSha256 = sha;
        lecture.AudioSizeBytes = size;
        lecture.UpdatedAt = _clock();
        db.SyncEvents.Add(NewEvent(
            SyncEntityTypes.Lecture,
            lectureId,
            "audio_downloaded",
            lecture.Rev,
            $"sha256={sha[..Math.Min(12, sha.Length)]}…"));
        await db.SaveChangesAsync(ct);
    }

    private async Task<int> IncrementDownloadAttemptsAsync(string lectureId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var key = DownloadAttemptsKey(lectureId);
        var current = await GetMetaAsync(db, key, ct);
        var attempts = (int.TryParse(current, out var value) ? value : 0) + 1;
        await PutMetaAsync(db, key, attempts.ToString(), ct);
        await db.SaveChangesAsync(ct);
        return attempts;
    }

    private static string DownloadErrorKey(string lectureId) => $"download_error_{lectureId}";

    private static string DownloadAttemptsKey(string lectureId) => $"download_attempts_{lectureId}";

    private async Task<string?> PayloadForAsync(
        LectureCompanionDbContext db,
        string type,
        string id,
        CancellationToken ct)
    {
        switch (type)
        {
            case SyncEntityTypes.StudyMaterial:
            {
                var entity = await db.StudyMaterialSync.FindAsync([id], ct);
                return entity is { Deleted: false } ? StudyMaterialSync.Manifest.Write(entity) : null;
            }
            case SyncEntityTypes.Course:
            {
                var entity = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
                return entity is null ? null : SyncPayloadMapper.Course(entity);
            }
            case SyncEntityTypes.Lecture:
            {
                var entity = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
                return entity is null ? null : SyncPayloadMapper.Lecture(entity);
            }
            case SyncEntityTypes.Note:
            {
                var entity = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);
                return entity is null ? null : SyncPayloadMapper.Note(entity);
            }
            case SyncEntityTypes.Bookmark:
            {
                var entity = await db.Bookmarks.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
                return entity is null ? null : SyncPayloadMapper.Bookmark(entity);
            }
            case SyncEntityTypes.RecordingSegment:
            {
                var entity = await db.RecordingSegments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
                return entity is null ? null : SyncPayloadMapper.Segment(entity);
            }
            default:
                return null;
        }
    }

    private static async Task<object?> LoadEntityAsync(
        LectureCompanionDbContext db,
        string type,
        string id,
        CancellationToken ct) => type switch
    {
        SyncEntityTypes.Course => await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct),
        SyncEntityTypes.Lecture => await db.Lectures.FirstOrDefaultAsync(l => l.Id == id, ct),
        SyncEntityTypes.Note => await db.Notes.FirstOrDefaultAsync(n => n.Id == id, ct),
        SyncEntityTypes.Bookmark => await db.Bookmarks.FirstOrDefaultAsync(b => b.Id == id, ct),
        SyncEntityTypes.RecordingSegment => await db.RecordingSegments.FirstOrDefaultAsync(s => s.Id == id, ct),
        SyncEntityTypes.StudyMaterial => await db.StudyMaterialSync.FindAsync([id], ct),
        _ => null,
    };

    private static bool IsDeleted(object entity) => entity switch
    {
        CourseEntity course => course.DeletedAt is not null,
        LectureEntity lecture => lecture.DeletedAt is not null,
        NoteEntity note => note.DeletedAt is not null,
        BookmarkEntity bookmark => bookmark.DeletedAt is not null,
        RecordingSegmentEntity segment => segment.DeletedAt is not null,
        StudyMaterialSyncEntity material => material.Deleted,
        _ => false,
    };

    private static long LocalRev(object entity) => entity switch
    {
        CourseEntity course => course.Rev,
        LectureEntity lecture => lecture.Rev,
        NoteEntity note => note.Rev,
        BookmarkEntity bookmark => bookmark.Rev,
        RecordingSegmentEntity segment => segment.Rev,
        StudyMaterialSyncEntity material => material.Rev,
        _ => 0,
    };

    private static async Task<long?> SyncedRevAsync(
        LectureCompanionDbContext db,
        string type,
        string id,
        CancellationToken ct) => type switch
    {
        SyncEntityTypes.Course => await db.Courses.AsNoTracking()
            .Where(c => c.Id == id).Select(c => c.SyncedRev).FirstOrDefaultAsync(ct),
        SyncEntityTypes.Lecture => await db.Lectures.AsNoTracking()
            .Where(l => l.Id == id).Select(l => l.SyncedRev).FirstOrDefaultAsync(ct),
        SyncEntityTypes.Note => await db.Notes.AsNoTracking()
            .Where(n => n.Id == id).Select(n => n.SyncedRev).FirstOrDefaultAsync(ct),
        SyncEntityTypes.Bookmark => await db.Bookmarks.AsNoTracking()
            .Where(b => b.Id == id).Select(b => b.SyncedRev).FirstOrDefaultAsync(ct),
        SyncEntityTypes.RecordingSegment => await db.RecordingSegments.AsNoTracking()
            .Where(s => s.Id == id).Select(s => s.SyncedRev).FirstOrDefaultAsync(ct),
        SyncEntityTypes.StudyMaterial => (await db.StudyMaterialSync.FindAsync([id], ct))?.SyncedRev,
        _ => null,
    };

    private static string? TitleFromPayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            var node = JsonNode.Parse(payload) as JsonObject;
            return node?["title"]?.GetValue<string>()
                   ?? node?["label"]?.GetValue<string>()
                   ?? node?["body"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private SyncEventEntity NewEvent(
        string type,
        string id,
        string status,
        long rev,
        string? detail) => new()
    {
        Id = UuidV7.NewId(_clock()),
        EntityType = type,
        EntityId = id,
        Status = status,
        Rev = rev,
        Detail = detail,
        OccurredAt = _clock(),
    };

    private static long BackoffMs(int attempts) =>
        Math.Min(5 * 60 * 1000, 1000L * (1L << Math.Clamp(attempts, 0, 8)));

    private string? BaseUrl(AppSettings current)
    {
        if (string.IsNullOrWhiteSpace(current.ServerUrl))
        {
            return null;
        }

        return ServerAddressParser.Parse(current.ServerUrl) switch
        {
            ServerAddressResult.Valid valid =>
                ServerAddressParser.WithPort(valid.BaseUrl, current.ServerPort),
            _ => null,
        };
    }

    private static string NormalizeBaseUrl(string baseUrl) => baseUrl.TrimEnd('/');

    private static string DefaultDeviceName() =>
        $"Windows — {Environment.MachineName}";

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private async Task SetMetaAsync(string key, string value, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await PutMetaAsync(db, key, value, ct);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<string?> GetMetaAsync(
        LectureCompanionDbContext db,
        string key,
        CancellationToken ct) =>
        await db.SyncMeta.AsNoTracking()
            .Where(m => m.Key == key)
            .Select(m => m.Value)
            .FirstOrDefaultAsync(ct);

    private static async Task PutMetaAsync(
        LectureCompanionDbContext db,
        string key,
        string value,
        CancellationToken ct)
    {
        var entity = await db.SyncMeta.FirstOrDefaultAsync(m => m.Key == key, ct);
        if (entity is null)
        {
            db.SyncMeta.Add(new SyncMetaEntity { Key = key, Value = value });
        }
        else
        {
            entity.Value = value;
        }
    }

    private static async Task RemoveMetaAsync(
        LectureCompanionDbContext db,
        string key,
        CancellationToken ct)
    {
        var entity = await db.SyncMeta.FirstOrDefaultAsync(m => m.Key == key, ct);
        if (entity is not null)
        {
            db.SyncMeta.Remove(entity);
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
        if (api is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
