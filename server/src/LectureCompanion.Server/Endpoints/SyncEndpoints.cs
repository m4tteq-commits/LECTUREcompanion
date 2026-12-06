using System.Text.Json;
using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Endpoints;

public static class SyncEndpoints
{
    private static readonly HashSet<string> EntityTypes = new(StringComparer.Ordinal)
    {
        "course",
        "lecture",
        "note",
        "bookmark",
        "recording_segment",
        "study_material",
    };

    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/sync/status", Status)
            .RequireProtocolV1()
            .RequireDeviceScope("sync:read");
        app.MapGet("/api/v1/sync/changes", Changes)
            .RequireProtocolV1()
            .RequireDeviceScope("sync:read");
        app.MapPost("/api/v1/sync/push", Push)
            .RequireProtocolV1()
            .RequireDeviceScope("sync:write");

        return app;
    }

    private static async Task<IResult> Status(
        HttpContext http,
        ServerDbContext db,
        BlobStorage storage,
        ServerOptions options,
        CancellationToken ct)
    {
        var device = http.GetAuthenticatedDevice()!;
        var latestSeq = await db.SyncChanges
            .AsNoTracking()
            .OrderByDescending(c => c.ChangeSeq)
            .Select(c => (long?)c.ChangeSeq)
            .FirstOrDefaultAsync(ct) ?? 0;

        var usedBytes = await db.Blobs.AsNoTracking().SumAsync(b => (long?)b.SizeBytes, ct) ?? 0;

        return Results.Json(
            new SyncStatusResponse(
                ProtocolVersion: 1,
                ServerTime: DateTimeOffset.UtcNow,
                DeviceId: device.Id,
                LatestChangeSeq: latestSeq,
                BlobStorage: new BlobStorageDto(storage.FreeBytes(), usedBytes),
                Limits: new LimitsDto(options.MaxChunkBytes, options.MaxPushOps, options.MaxBlobBytes)),
            ServerJson.Options);
    }

    private static async Task<IResult> Changes(
        HttpContext http,
        ServerDbContext db,
        long? since,
        int? limit,
        string? types,
        bool? include_deleted,
        CancellationToken ct)
    {
        var latestSeq = await db.SyncChanges
            .AsNoTracking()
            .OrderByDescending(c => c.ChangeSeq)
            .Select(c => (long?)c.ChangeSeq)
            .FirstOrDefaultAsync(ct) ?? 0;

        var cursor = since ?? 0;
        if (cursor < 0 || cursor > latestSeq)
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status400BadRequest,
                "sync.invalid_cursor",
                "Cursor invalid",
                $"since trebuie să fie între 0 și {latestSeq}.");
        }

        var pageSize = Math.Clamp(limit ?? 200, 1, 500);
        string[]? requestedTypes = null;
        if (!string.IsNullOrWhiteSpace(types))
        {
            var parsed = types
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(NormalizeEntityType)
                .ToArray();
            if (parsed.Any(t => t is null))
            {
                return ApiProblem.Validation(http, "types conține un tip de entitate necunoscut.");
            }

            requestedTypes = parsed.Select(t => t!).Distinct(StringComparer.Ordinal).ToArray();
        }

        var query = db.SyncChanges.AsNoTracking().Where(c => c.ChangeSeq > cursor);
        if (requestedTypes is { Length: > 0 })
        {
            query = query.Where(c => requestedTypes.Contains(c.EntityType));
        }

        if (include_deleted == false)
        {
            query = query.Where(c => !c.Deleted);
        }

        var rows = await query
            .OrderBy(c => c.ChangeSeq)
            .Take(pageSize + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > pageSize;
        if (hasMore)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var changes = rows.Select(c => new ChangeDto(
            c.ChangeSeq,
            c.EntityType,
            c.EntityId,
            c.Op,
            c.Rev,
            c.Deleted,
            JsonPayload.FromRaw(c.Payload))).ToList();

        var nextSince = rows.Count > 0 ? rows[^1].ChangeSeq : latestSeq;
        return Results.Json(
            new ChangesResponse(1, nextSince, hasMore, changes),
            ServerJson.Options);
    }

    private static async Task<IResult> Push(
        HttpContext http,
        PushRequest request,
        ServerDbContext db,
        ServerOptions options,
        SlidingWindowRateLimiter limiter,
        CancellationToken ct)
    {
        var device = http.GetAuthenticatedDevice()!;
        var now = DateTimeOffset.UtcNow;
        if (!limiter.TryAcquire($"push:{device.Id}", options.PushRateLimitPerMinute, TimeSpan.FromMinutes(1), now))
        {
            http.Response.Headers.RetryAfter = "60";
            return ApiProblem.RateLimited(http);
        }

        var ops = request.Ops ?? [];
        if (ops.Count == 0)
        {
            return ApiProblem.Validation(http, "ops nu poate fi gol.");
        }

        if (ops.Count > options.MaxPushOps)
        {
            return ApiProblem.TooLarge(
                http,
                "payload.too_large",
                $"Maximum {options.MaxPushOps} operații per push.");
        }

        var idempotencyKey = http.Request.Headers["Idempotency-Key"].ToString();
        string? idempotencyId = null;
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            if (idempotencyKey.Length > 200)
            {
                return ApiProblem.Validation(http, "Idempotency-Key este prea lung.");
            }

            idempotencyId = Secrets.Sha256Hex($"{device.Id}:{idempotencyKey}");
            var existing = await db.IdempotencyRecords
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == idempotencyId, ct);
            if (existing is not null)
            {
                return Results.Content(existing.ResponseJson, "application/json", statusCode: StatusCodes.Status200OK);
            }
        }

        var results = new List<PushResultDto>(ops.Count);
        foreach (var op in ops)
        {
            results.Add(await ApplyOperation(db, device.Id, op, now, ct));
        }

        var response = new PushResponse(DateTimeOffset.UtcNow, results);
        var json = JsonSerializer.Serialize(response, ServerJson.Options);

        if (idempotencyId is not null)
        {
            db.IdempotencyRecords.Add(new IdempotencyRecordEntity
            {
                Id = idempotencyId,
                DeviceId = device.Id,
                ResponseJson = json,
                CreatedAt = DateTimeOffset.UtcNow,
            });

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // A concurrent retry stored the same key first; return that copy.
                var existing = await db.IdempotencyRecords
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Id == idempotencyId, ct);
                if (existing is not null)
                {
                    return Results.Content(existing.ResponseJson, "application/json", statusCode: StatusCodes.Status200OK);
                }
            }
        }

        return Results.Content(json, "application/json", statusCode: StatusCodes.Status200OK);
    }

    private static async Task<PushResultDto> ApplyOperation(
        ServerDbContext db,
        string deviceId,
        PushOperation op,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var opId = op.OpId?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(opId) || opId.Length > 64)
        {
            return Rejected(opId, "op_id invalid");
        }

        if (string.IsNullOrWhiteSpace(op.EntityId) || op.EntityId.Length > 64)
        {
            return Rejected(opId, "entity_id invalid");
        }

        var entityType = NormalizeEntityType(op.EntityType);
        if (entityType is null || !EntityTypes.Contains(entityType))
        {
            return Rejected(opId, "entity_type invalid");
        }

        var kind = op.Op?.Trim().ToLowerInvariant();
        if (kind is not ("upsert" or "delete"))
        {
            return Rejected(opId, "op trebuie să fie upsert sau delete");
        }

        if (op.BaseRev < 0)
        {
            return Rejected(opId, "base_rev nu poate fi negativ");
        }

        string payloadRaw = "";
        if (kind == "upsert")
        {
            if (!JsonPayload.TryReadObject(op.Payload, out payloadRaw, out var payload, out var payloadError))
            {
                return Rejected(opId, payloadError ?? "payload invalid");
            }
            if (entityType == "study_material" && !IsStudyMaterial(payload))
            {
                return Rejected(opId, "manifest material de studiu invalid");
            }
        }

        var duplicate = await db.ProcessedOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.OpId == opId, ct);

        if (duplicate is not null)
        {
            if (!string.Equals(duplicate.DeviceId, deviceId, StringComparison.Ordinal))
            {
                return Rejected(opId, "op_id este deja folosit de alt dispozitiv");
            }

            return new PushResultDto(opId, "duplicate", duplicate.Rev, duplicate.ChangeSeq, null, null);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var entity = await db.SyncEntities
            .FirstOrDefaultAsync(
                e => e.EntityType == entityType && e.EntityId == op.EntityId,
                ct);

        if (kind == "delete")
        {
            if (entity is null)
            {
                await transaction.RollbackAsync(ct);
                return new PushResultDto(
                    opId,
                    "not_found",
                    null,
                    null,
                    null,
                    "Entitatea nu există pe server.");
            }

            if (entity.DeletedAt is not null)
            {
                await transaction.RollbackAsync(ct);
                return entity.Rev == op.BaseRev
                    ? new PushResultDto(opId, "duplicate", entity.Rev, entity.ChangeSeq, null, "Deja ștearsă.")
                    : Conflict(opId, op.BaseRev, entity);
            }

            if (entity.Rev != op.BaseRev)
            {
                await transaction.RollbackAsync(ct);
                return Conflict(opId, op.BaseRev, entity);
            }

            entity.DeletedAt = now;
            entity.UpdatedAt = now;
            entity.Rev += 1;

            var deleteChange = new SyncChangeEntity
            {
                EntityType = entity.EntityType,
                EntityId = entity.EntityId,
                Op = "delete",
                Rev = entity.Rev,
                Payload = null,
                Deleted = true,
                ChangedAt = now,
                DeviceId = deviceId,
            };
            db.SyncChanges.Add(deleteChange);
            await db.SaveChangesAsync(ct);

            entity.ChangeSeq = deleteChange.ChangeSeq;
            RecordProcessed(db, opId, deviceId, entity, now);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return new PushResultDto(opId, "applied", entity.Rev, deleteChange.ChangeSeq, null, null);
        }

        if (entity is null)
        {
            if (op.BaseRev != 0)
            {
                await transaction.RollbackAsync(ct);
                return Conflict(opId, op.BaseRev, null);
            }

            entity = new SyncEntityEntity
            {
                EntityType = entityType,
                EntityId = op.EntityId,
                Rev = 1,
                Payload = payloadRaw,
                UpdatedAt = now,
                DeletedAt = null,
            };
            db.SyncEntities.Add(entity);

            var createChange = new SyncChangeEntity
            {
                EntityType = entityType,
                EntityId = op.EntityId,
                Op = "upsert",
                Rev = 1,
                Payload = payloadRaw,
                Deleted = false,
                ChangedAt = now,
                DeviceId = deviceId,
            };
            db.SyncChanges.Add(createChange);
            await db.SaveChangesAsync(ct);

            entity.ChangeSeq = createChange.ChangeSeq;
            RecordProcessed(db, opId, deviceId, entity, now);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return new PushResultDto(opId, "applied", 1, createChange.ChangeSeq, null, null);
        }

        if (entity.Rev != op.BaseRev)
        {
            await transaction.RollbackAsync(ct);
            return Conflict(opId, op.BaseRev, entity);
        }

        entity.Rev += 1;
        entity.Payload = payloadRaw;
        entity.DeletedAt = null;
        entity.UpdatedAt = now;

        var updateChange = new SyncChangeEntity
        {
            EntityType = entity.EntityType,
            EntityId = entity.EntityId,
            Op = "upsert",
            Rev = entity.Rev,
            Payload = payloadRaw,
            Deleted = false,
            ChangedAt = now,
            DeviceId = deviceId,
        };
        db.SyncChanges.Add(updateChange);
        await db.SaveChangesAsync(ct);

        entity.ChangeSeq = updateChange.ChangeSeq;
        RecordProcessed(db, opId, deviceId, entity, now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new PushResultDto(opId, "applied", entity.Rev, updateChange.ChangeSeq, null, null);
    }

    private static void RecordProcessed(
        ServerDbContext db,
        string opId,
        string deviceId,
        SyncEntityEntity entity,
        DateTimeOffset now)
    {
        db.ProcessedOperations.Add(new ProcessedOperationEntity
        {
            OpId = opId,
            DeviceId = deviceId,
            EntityType = entity.EntityType,
            EntityId = entity.EntityId,
            Status = "applied",
            Rev = entity.Rev,
            ChangeSeq = entity.ChangeSeq,
            CreatedAt = now,
        });
    }

    private static PushResultDto Conflict(
        string opId,
        long baseRev,
        SyncEntityEntity? current)
    {
        return new PushResultDto(
            opId,
            "conflict",
            current?.Rev ?? 0,
            current?.ChangeSeq,
            current is null ? null : JsonPayload.FromRaw(current.Payload),
            $"base_rev={baseRev}, server rev={current?.Rev ?? 0}",
            current?.DeletedAt is not null);
    }

    private static PushResultDto Rejected(string opId, string detail) =>
        new(opId, "rejected", null, null, null, detail);

    private static bool IsStudyMaterial(JsonElement payload)
    {
        string? ReadString(string name) => payload.TryGetProperty(name, out var field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString() : null;

        var sha = ReadString("sha256");
        return ReadString("lectureId") is { Length: > 0 and <= 64 } lectureId && !string.IsNullOrWhiteSpace(lectureId)
            && ReadString("title") is { Length: > 0 and <= 512 } title && !string.IsNullOrWhiteSpace(title)
            && ReadString("kind") is "transcript" or "lesson" or "flashcard" or "quiz" or "quiz_result" or "pdf"
            && sha is { Length: 64 } && sha.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
            && payload.TryGetProperty("createdAt", out var created) && created.ValueKind == JsonValueKind.Number
            && created.TryGetInt64(out var createdAt) && createdAt >= 0
            && payload.TryGetProperty("sizeBytes", out var size) && size.ValueKind == JsonValueKind.Number
            && size.TryGetInt64(out var bytes) && bytes is > 0 and <= 2L * 1024 * 1024 * 1024;
    }

    private static string? NormalizeEntityType(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "course" => "course",
            "lecture" => "lecture",
            "note" or "quick_note" => "note",
            "bookmark" => "bookmark",
            "recording_segment" or "segment" => "recording_segment",
            "study_material" => "study_material",
            _ => null,
        };
}
