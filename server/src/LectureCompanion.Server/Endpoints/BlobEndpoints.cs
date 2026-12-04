using System.Buffers;
using System.Security.Cryptography;
using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace LectureCompanion.Server.Endpoints;

public static class BlobEndpoints
{
    private static readonly System.Text.RegularExpressions.Regex Sha256Pattern =
        new("^[0-9a-fA-F]{64}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static IEndpointRouteBuilder MapBlobEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/blobs/uploads", CreateUpload)
            .RequireProtocolV1()
            .RequireDeviceScope("blob:write");
        app.MapPatch("/api/v1/blobs/uploads/{uploadId}", UploadChunk)
            .RequireProtocolV1()
            .RequireDeviceScope("blob:write");
        app.MapPost("/api/v1/blobs/uploads/{uploadId}/complete", CompleteUpload)
            .RequireProtocolV1()
            .RequireDeviceScope("blob:write");
        app.MapGet("/api/v1/blobs/{sha256}", Download)
            .RequireProtocolV1()
            .RequireDeviceScope("blob:read");
        app.MapGet("/api/v1/blobs/{sha256}/meta", Meta)
            .RequireProtocolV1()
            .RequireDeviceScope("blob:read");

        return app;
    }

    private static async Task<IResult> CreateUpload(
        HttpContext http,
        CreateBlobUploadRequest request,
        ServerDbContext db,
        BlobStorage storage,
        ServerOptions options,
        CancellationToken ct)
    {
        var device = http.GetAuthenticatedDevice()!;
        var sha = request.Sha256?.Trim().ToLowerInvariant() ?? "";
        if (!Sha256Pattern.IsMatch(sha))
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status400BadRequest,
                "blob.invalid_sha256",
                "SHA-256 invalid",
                "sha256 trebuie să fie 64 de caractere hexazecimale.");
        }

        if (request.SizeBytes < 0 || request.SizeBytes > options.MaxBlobBytes)
        {
            return ApiProblem.TooLarge(
                http,
                "blob.too_large",
                $"Blob-ul depășește limita de {options.MaxBlobBytes} bytes.");
        }

        var existing = await db.Blobs.FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (existing is not null)
        {
            if (File.Exists(existing.StoragePath))
            {
                return Results.Json(
                    new BlobPresentResponse("already_present", existing.Sha256),
                    ServerJson.Options,
                    statusCode: StatusCodes.Status200OK);
            }

            // Database row without a file: allow a clean re-upload.
            db.Blobs.Remove(existing);
            await db.SaveChangesAsync(ct);
        }

        var usedBytes = await db.Blobs.AsNoTracking().SumAsync(b => (long?)b.SizeBytes, ct) ?? 0;
        if (options.QuotaBytes > 0 && usedBytes + request.SizeBytes > options.QuotaBytes)
        {
            return ApiProblem.InsufficientStorage(http, "Cota de stocare a fost atinsă.");
        }

        if (storage.FreeBytes() < request.SizeBytes && request.SizeBytes > 0)
        {
            return ApiProblem.InsufficientStorage(http, "Spațiu liber insuficient pe server.");
        }

        var now = DateTimeOffset.UtcNow;
        var open = await db.BlobUploads
            .Where(u => u.DeviceId == device.Id && u.Sha256 == sha && u.SizeBytes == request.SizeBytes)
            .Where(u => u.Status == "open")
            .OrderByDescending(u => u.Id)
            .FirstOrDefaultAsync(ct);

        if (open is not null)
        {
            if (open.ExpiresAt < now)
            {
                await Abort(db, storage, open, ct);
                open = null;
            }
            else if (!File.Exists(open.TempPath))
            {
                open.Offset = 0;
                open.UpdatedAt = now;
                open.ExpiresAt = now.AddHours(1);
                Directory.CreateDirectory(Path.GetDirectoryName(open.TempPath)!);
                await using (File.Create(open.TempPath)) { }
                await db.SaveChangesAsync(ct);
                return Results.Json(
                    new UploadSessionResponse(open.Id, open.Offset, options.MaxChunkBytes, open.ExpiresAt),
                    ServerJson.Options,
                    statusCode: StatusCodes.Status200OK);
            }
            else
            {
                return Results.Json(
                    new UploadSessionResponse(open.Id, open.Offset, options.MaxChunkBytes, open.ExpiresAt),
                    ServerJson.Options,
                    statusCode: StatusCodes.Status200OK);
            }
        }

        storage.EnsureCreated();
        var upload = new BlobUploadEntity
        {
            Id = Guid.CreateVersion7().ToString(),
            DeviceId = device.Id,
            Sha256 = sha,
            SizeBytes = request.SizeBytes,
            MimeType = string.IsNullOrWhiteSpace(request.MimeType)
                ? "application/octet-stream"
                : request.MimeType.Trim()[..Math.Min(request.MimeType.Trim().Length, 128)],
            Filename = SafeFilename(request.Filename),
            Offset = 0,
            Status = "open",
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = now.AddHours(1),
        };
        upload.TempPath = storage.UploadTempPath(upload.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(upload.TempPath)!);
        await using (File.Create(upload.TempPath)) { }
        db.BlobUploads.Add(upload);
        await db.SaveChangesAsync(ct);

        return Results.Json(
            new UploadSessionResponse(upload.Id, upload.Offset, options.MaxChunkBytes, upload.ExpiresAt),
            ServerJson.Options,
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> UploadChunk(
        HttpContext http,
        string uploadId,
        ServerDbContext db,
        BlobStorage storage,
        ServerOptions options,
        CancellationToken ct)
    {
        var device = http.GetAuthenticatedDevice()!;
        var upload = await db.BlobUploads
            .FirstOrDefaultAsync(u => u.Id == uploadId && u.DeviceId == device.Id, ct);
        if (upload is null)
        {
            return ApiProblem.NotFound(http, "blob.upload_not_found");
        }

        var now = DateTimeOffset.UtcNow;
        if (upload.Status != "open")
        {
            return ApiProblem.Gone(http, "blob.upload_expired", "Sesiunea de upload nu mai este activă.");
        }

        if (upload.ExpiresAt < now)
        {
            await Abort(db, storage, upload, ct);
            return ApiProblem.Gone(http, "blob.upload_expired", "Sesiunea de upload a expirat.");
        }

        var offsetRaw = http.Request.Headers["Upload-Offset"].ToString();
        if (!long.TryParse(offsetRaw, out var offset) || offset < 0)
        {
            return ApiProblem.Validation(http, "Headerul Upload-Offset lipsește sau este invalid.");
        }

        if (offset != upload.Offset)
        {
            return Results.Json(
                new
                {
                    type = "https://lecturecompanion.local/errors/blob.offset_mismatch",
                    title = "Offset greșit",
                    status = StatusCodes.Status409Conflict,
                    code = "blob.offset_mismatch",
                    detail = $"Serverul așteaptă offset-ul {upload.Offset}.",
                    expected_offset = upload.Offset,
                    instance = http.Request.Path.Value,
                    request_id = http.TraceIdentifier,
                },
                ServerJson.Options,
                contentType: "application/problem+json",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (http.Request.ContentLength is > 0 && http.Request.ContentLength > options.MaxChunkBytes)
        {
            return ApiProblem.Unprocessable(
                http,
                "blob.chunk_too_large",
                $"Un chunk are maximum {options.MaxChunkBytes} bytes.");
        }

        if (!File.Exists(upload.TempPath))
        {
            await Abort(db, storage, upload, ct);
            return ApiProblem.Gone(http, "blob.upload_expired", "Fișierul temporar lipsește.");
        }

        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        long written = 0;
        try
        {
            await using var target = new FileStream(
                upload.TempPath,
                FileMode.Open,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                useAsync: true);
            target.Seek(upload.Offset, SeekOrigin.Begin);

            while (true)
            {
                var read = await http.Request.Body.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
                if (read == 0)
                {
                    break;
                }

                written += read;
                if (written > options.MaxChunkBytes ||
                    upload.Offset + written > upload.SizeBytes)
                {
                    target.SetLength(upload.Offset);
                    return ApiProblem.Unprocessable(
                        http,
                        "blob.chunk_too_large",
                        "Chunk-ul depășește limita sau dimensiunea declarată.");
                }

                await target.WriteAsync(buffer.AsMemory(0, read), ct);
            }

            await target.FlushAsync(ct);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (written == 0)
        {
            return ApiProblem.Validation(http, "Chunk-ul este gol.");
        }

        upload.Offset += written;
        upload.UpdatedAt = now;
        upload.ExpiresAt = now.AddHours(1);
        await db.SaveChangesAsync(ct);

        return Results.Json(new ChunkAcceptedResponse(upload.Offset), ServerJson.Options);
    }

    private static async Task<IResult> CompleteUpload(
        HttpContext http,
        string uploadId,
        ServerDbContext db,
        BlobStorage storage,
        CancellationToken ct)
    {
        var device = http.GetAuthenticatedDevice()!;
        var upload = await db.BlobUploads
            .FirstOrDefaultAsync(u => u.Id == uploadId && u.DeviceId == device.Id, ct);
        if (upload is null)
        {
            return ApiProblem.NotFound(http, "blob.upload_not_found");
        }

        var now = DateTimeOffset.UtcNow;
        if (upload.Status == "completed")
        {
            return Results.Json(
                new BlobCompleteResponse(upload.Sha256, true, upload.SizeBytes),
                ServerJson.Options);
        }

        if (upload.Status != "open")
        {
            return ApiProblem.Gone(http, "blob.upload_expired", "Sesiunea de upload nu mai este activă.");
        }

        if (upload.ExpiresAt < now)
        {
            await Abort(db, storage, upload, ct);
            return ApiProblem.Gone(http, "blob.upload_expired", "Sesiunea de upload a expirat.");
        }

        if (upload.Offset != upload.SizeBytes)
        {
            return Results.Json(
                new
                {
                    type = "https://lecturecompanion.local/errors/blob.incomplete_upload",
                    title = "Upload incomplet",
                    status = StatusCodes.Status409Conflict,
                    code = "blob.incomplete_upload",
                    detail = $"S-au primit {upload.Offset} din {upload.SizeBytes} bytes.",
                    expected_offset = upload.Offset,
                    instance = http.Request.Path.Value,
                    request_id = http.TraceIdentifier,
                },
                ServerJson.Options,
                contentType: "application/problem+json",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (!File.Exists(upload.TempPath))
        {
            await Abort(db, storage, upload, ct);
            return ApiProblem.Gone(http, "blob.upload_expired", "Fișierul temporar lipsește.");
        }

        string actualHash;
        await using (var input = new FileStream(
                         upload.TempPath,
                         FileMode.Open,
                         FileAccess.Read,
                         FileShare.Read,
                         bufferSize: 64 * 1024,
                         useAsync: true))
        {
            var digest = await SHA256.HashDataAsync(input, ct);
            actualHash = Convert.ToHexString(digest).ToLowerInvariant();
        }

        if (!string.Equals(actualHash, upload.Sha256, StringComparison.Ordinal))
        {
            storage.DeleteTemp(upload.TempPath);
            upload.Status = "aborted";
            upload.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            return ApiProblem.Unprocessable(
                http,
                "blob.checksum_mismatch",
                "SHA-256 calculat nu corespunde valorii declarate.");
        }

        if (new FileInfo(upload.TempPath).Length != upload.SizeBytes)
        {
            await Abort(db, storage, upload, ct);
            return ApiProblem.Unprocessable(
                http,
                "blob.checksum_mismatch",
                "Dimensiunea fișierului nu corespunde valorii declarate.");
        }

        storage.MoveIntoPlace(upload.TempPath, upload.Sha256);
        var blob = await db.Blobs.FirstOrDefaultAsync(b => b.Sha256 == upload.Sha256, ct);
        if (blob is null)
        {
            blob = new BlobEntity
            {
                Sha256 = upload.Sha256,
                SizeBytes = upload.SizeBytes,
                ContentType = upload.MimeType,
                StoragePath = storage.BlobPath(upload.Sha256),
                Filename = upload.Filename,
                CreatedByDeviceId = upload.DeviceId,
                CreatedAt = now,
            };
            db.Blobs.Add(blob);
        }

        upload.Status = "completed";
        upload.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        return Results.Json(
            new BlobCompleteResponse(blob.Sha256, true, blob.SizeBytes),
            ServerJson.Options);
    }

    private static async Task<IResult> Download(
        HttpContext http,
        string sha256,
        ServerDbContext db,
        CancellationToken ct)
    {
        var sha = sha256.Trim().ToLowerInvariant();
        if (!Sha256Pattern.IsMatch(sha))
        {
            return ApiProblem.NotFound(http, "blob.not_found");
        }

        var blob = await db.Blobs.AsNoTracking().FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (blob is null || !File.Exists(blob.StoragePath))
        {
            return ApiProblem.NotFound(http, "blob.not_found");
        }

        return Results.File(
            blob.StoragePath,
            blob.ContentType ?? "application/octet-stream",
            enableRangeProcessing: true,
            lastModified: blob.CreatedAt,
            entityTag: new EntityTagHeaderValue($"\"{blob.Sha256}\""));
    }

    private static async Task<IResult> Meta(
        HttpContext http,
        string sha256,
        ServerDbContext db,
        CancellationToken ct)
    {
        var sha = sha256.Trim().ToLowerInvariant();
        var blob = await db.Blobs.AsNoTracking().FirstOrDefaultAsync(b => b.Sha256 == sha, ct);
        if (blob is null)
        {
            return ApiProblem.NotFound(http, "blob.not_found");
        }

        return Results.Json(
            new BlobMetaResponse(
                blob.Sha256,
                blob.SizeBytes,
                blob.ContentType ?? "application/octet-stream",
                blob.CreatedAt),
            ServerJson.Options);
    }

    private static async Task Abort(
        ServerDbContext db,
        BlobStorage storage,
        BlobUploadEntity upload,
        CancellationToken ct)
    {
        storage.DeleteTemp(upload.TempPath);
        upload.Status = "aborted";
        upload.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static string SafeFilename(string? filename)
    {
        var name = Path.GetFileName(filename ?? "").Trim();
        if (name.Length == 0)
        {
            name = "blob.bin";
        }

        return name.Length > 255 ? name[..255] : name;
    }
}
