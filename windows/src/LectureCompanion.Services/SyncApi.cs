using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Text;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public sealed class ApiException(
    string? code,
    string? detail,
    int status,
    string body) : Exception(detail ?? code ?? $"HTTP {status}")
{
    public string? Code { get; } = code;
    public string? Detail { get; } = detail;
    public int Status { get; } = status;
    public string Body { get; } = body;
    public bool Retryable => Status >= 500 || Status == 429;
}

public sealed class NetworkException(string message, Exception? inner = null)
    : Exception(message, inner);

public sealed class OffsetMismatchException(long expectedOffset)
    : Exception($"offset mismatch: {expectedOffset}")
{
    public long ExpectedOffset { get; } = expectedOffset;
}

public sealed record UploadCreateResult(bool AlreadyPresent, UploadSessionDto? Session);

public interface ISyncApi
{
    Task<RedeemResult> RedeemAsync(
        string baseUrl,
        string code,
        string deviceName,
        string appVersion,
        string? pin,
        CancellationToken ct = default);

    Task<TokenResult> IssueTokenAsync(
        string baseUrl,
        string pairingId,
        string pairingSecret,
        string? pin,
        CancellationToken ct = default);

    Task<string> TestConnectionAsync(string baseUrl, string? pin, CancellationToken ct = default);

    Task<SyncStatusDto> StatusAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default);

    Task<PushResponse> PushAsync(
        string baseUrl,
        string token,
        IReadOnlyList<PushOperation> operations,
        string idempotencyKey,
        string? pin,
        CancellationToken ct = default);

    Task<ChangesPage> ChangesAsync(
        string baseUrl,
        string token,
        long since,
        int limit,
        string? pin,
        CancellationToken ct = default);

    Task<UploadCreateResult> CreateUploadAsync(
        string baseUrl,
        string token,
        string sha256,
        long sizeBytes,
        string mimeType,
        string filename,
        string? pin,
        CancellationToken ct = default);

    Task<long> UploadChunkAsync(
        string baseUrl,
        string token,
        string uploadId,
        long offset,
        byte[] bytes,
        string? pin,
        CancellationToken ct = default);

    Task<BlobCompleteDto> CompleteUploadAsync(
        string baseUrl,
        string token,
        string uploadId,
        string? pin,
        CancellationToken ct = default);

    Task<DownloadResult> DownloadBlobAsync(
        string baseUrl,
        string token,
        string sha256,
        string targetFile,
        long offset,
        string? pin,
        CancellationToken ct = default);

    Task RevokeSelfAsync(string baseUrl, string token, string? pin, CancellationToken ct = default);

    Task<TokenResult> RotateTokenAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default);
}

/// <summary>
/// Minimal HTTPS client for the ZimaOS API. No redirects, explicit timeouts,
/// typed errors and certificate pinning on any certificate in the chain.
/// </summary>
public sealed class HttpSyncApi : ISyncApi, IDisposable
{
    private readonly HttpClient _client;
    private readonly object _pinGate = new();
    private string _pin = string.Empty;
    private bool _disposed;

    public HttpSyncApi()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip,
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, chain, errors) =>
        {
            string pin;
            lock (_pinGate)
            {
                pin = _pin;
            }

            return TlsPinning.Validate(certificate, chain, errors, pin);
        };

        _client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(180),
        };
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _client.DefaultRequestHeaders.Add("X-Protocol-Version", "1");
    }

    public async Task<RedeemResult> RedeemAsync(
        string baseUrl,
        string code,
        string deviceName,
        string appVersion,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var body = new JsonObject
        {
            ["code"] = code.Trim(),
            ["device"] = new JsonObject
            {
                ["name"] = deviceName,
                ["platform"] = "windows",
                ["app_version"] = appVersion,
            },
        };
        var json = await SendJsonAsync(
            HttpMethod.Post,
            Url(baseUrl, "/api/v1/pairing/redeem"),
            body,
            token: null,
            extraHeaders: null,
            ct);
        return new RedeemResult(
            json["pairing_id"]?.GetValue<string>() ?? string.Empty,
            json["pairing_secret"]?.GetValue<string>() ?? string.Empty,
            json["status"]?.GetValue<string>() ?? "pending_approval",
            json["expires_at"]?.GetValue<string>());
    }

    public async Task<TokenResult> IssueTokenAsync(
        string baseUrl,
        string pairingId,
        string pairingSecret,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var json = await SendJsonAsync(
            HttpMethod.Post,
            Url(baseUrl, $"/api/v1/pairing/{Uri.EscapeDataString(pairingId)}/token"),
            body: null,
            token: null,
            extraHeaders: new Dictionary<string, string>
            {
                ["X-Pairing-Secret"] = pairingSecret,
            },
            ct);
        return ParseToken(json);
    }

    public async Task<string> TestConnectionAsync(
        string baseUrl,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var (_, text) = await SendAsync(
            HttpMethod.Get,
            Url(baseUrl, "/healthz"),
            body: null,
            token: null,
            extraHeaders: null,
            ct);
        return text;
    }

    public async Task<SyncStatusDto> StatusAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var json = await SendJsonAsync(
            HttpMethod.Get,
            Url(baseUrl, "/api/v1/sync/status"),
            body: null,
            token,
            null,
            ct);
        var storage = json["blob_storage"] as JsonObject;
        var limits = json["limits"] as JsonObject;
        return new SyncStatusDto(
            json["protocol_version"]?.GetValue<int>() ?? 1,
            json["latest_change_seq"]?.GetValue<long>() ?? 0,
            limits?["max_chunk_bytes"]?.GetValue<long>() ?? 8L * 1024 * 1024,
            limits?["max_push_ops"]?.GetValue<int>() ?? 500,
            limits?["max_blob_bytes"]?.GetValue<long>() ?? 4L * 1024 * 1024 * 1024,
            storage?["free_bytes"]?.GetValue<long>() ?? 0,
            storage?["used_bytes"]?.GetValue<long>() ?? 0);
    }

    public async Task<PushResponse> PushAsync(
        string baseUrl,
        string token,
        IReadOnlyList<PushOperation> operations,
        string idempotencyKey,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var array = new JsonArray();
        foreach (var operation in operations)
        {
            var item = new JsonObject
            {
                ["op_id"] = operation.OpId,
                ["entity_type"] = operation.EntityType,
                ["entity_id"] = operation.EntityId,
                ["op"] = operation.Op,
                ["base_rev"] = operation.BaseRev,
            };
            if (operation.PayloadJson is not null)
            {
                item["payload"] = JsonNode.Parse(operation.PayloadJson);
            }

            array.Add(item);
        }

        var body = new JsonObject
        {
            ["batch_id"] = operations.FirstOrDefault()?.OpId ?? idempotencyKey,
            ["client_time"] = SyncPayloadIso(DateTimeOffset.UtcNow),
            ["ops"] = array,
        };
        var json = await SendJsonAsync(
            HttpMethod.Post,
            Url(baseUrl, "/api/v1/sync/push"),
            body,
            token,
            new Dictionary<string, string> { ["Idempotency-Key"] = idempotencyKey },
            ct);
        var results = new List<PushResult>();
        if (json["results"] is JsonArray resultArray)
        {
            foreach (var node in resultArray)
            {
                if (node is not JsonObject item)
                {
                    continue;
                }

                results.Add(new PushResult(
                    item["op_id"]?.GetValue<string>() ?? string.Empty,
                    item["status"]?.GetValue<string>() ?? "rejected",
                    item["rev"] is { } rev ? rev.GetValue<long>() : null,
                    item["change_seq"] is { } seq ? seq.GetValue<long>() : null,
                    item["current"] is { } current ? current.ToJsonString() : null,
                    item["detail"]?.GetValue<string>(),
                    item["current_deleted"]?.GetValue<bool>() ?? false));
            }
        }

        return new PushResponse(json["server_time"]?.GetValue<string>(), results);
    }

    public async Task<ChangesPage> ChangesAsync(
        string baseUrl,
        string token,
        long since,
        int limit,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var json = await SendJsonAsync(
            HttpMethod.Get,
            Url(baseUrl, $"/api/v1/sync/changes?since={since}&limit={limit}&include_deleted=true"),
            body: null,
            token,
            extraHeaders: null,
            ct);
        var changes = new List<ChangeItem>();
        if (json["changes"] is JsonArray array)
        {
            foreach (var node in array)
            {
                if (node is not JsonObject item)
                {
                    continue;
                }

                changes.Add(new ChangeItem(
                    item["change_seq"]?.GetValue<long>() ?? 0,
                    item["entity_type"]?.GetValue<string>() ?? string.Empty,
                    item["entity_id"]?.GetValue<string>() ?? string.Empty,
                    item["op"]?.GetValue<string>() ?? "upsert",
                    item["rev"]?.GetValue<long>() ?? 0,
                    item["deleted"]?.GetValue<bool>() ?? false,
                    item["payload"] is { } payload ? payload.ToJsonString() : null));
            }
        }

        return new ChangesPage(
            json["next_since"]?.GetValue<long>() ?? since,
            json["has_more"]?.GetValue<bool>() ?? false,
            changes);
    }

    public async Task<UploadCreateResult> CreateUploadAsync(
        string baseUrl,
        string token,
        string sha256,
        long sizeBytes,
        string mimeType,
        string filename,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var body = new JsonObject
        {
            ["sha256"] = sha256,
            ["size_bytes"] = sizeBytes,
            ["mime_type"] = mimeType,
            ["filename"] = filename,
        };
        var json = await SendJsonAsync(
            HttpMethod.Post,
            Url(baseUrl, "/api/v1/blobs/uploads"),
            body,
            token,
            extraHeaders: null,
            ct);
        if (json["status"]?.GetValue<string>() == "already_present")
        {
            return new UploadCreateResult(true, null);
        }

        return new UploadCreateResult(
            false,
            new UploadSessionDto(
                json["upload_id"]?.GetValue<string>() ?? string.Empty,
                json["offset"]?.GetValue<long>() ?? 0,
                json["chunk_size"]?.GetValue<long>() ?? 8L * 1024 * 1024,
                json["expires_at"]?.GetValue<string>()));
    }

    public async Task<long> UploadChunkAsync(
        string baseUrl,
        string token,
        string uploadId,
        long offset,
        byte[] bytes,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Patch,
                Url(baseUrl, $"/api/v1/blobs/uploads/{Uri.EscapeDataString(uploadId)}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("Upload-Offset", offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Content = new ByteArrayContent(bytes);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                var problem = Problem(response.StatusCode, text);
                if (problem.Code == "blob.offset_mismatch" &&
                    TryParseOffset(text, out var expected))
                {
                    throw new OffsetMismatchException(expected);
                }

                throw problem;
            }

            var json = ParseObject(text);
            return json["offset"]?.GetValue<long>() ?? offset + bytes.Length;
        }
        catch (Exception ex) when (!(ex is ApiException) &&
                                   (ex is HttpRequestException or IOException or TaskCanceledException) &&
                                   !ct.IsCancellationRequested)
        {
            throw new NetworkException(ex.Message, ex);
        }
    }

    public async Task<BlobCompleteDto> CompleteUploadAsync(
        string baseUrl,
        string token,
        string uploadId,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var json = await SendJsonAsync(
            HttpMethod.Post,
            Url(baseUrl, $"/api/v1/blobs/uploads/{Uri.EscapeDataString(uploadId)}/complete"),
            body: null,
            token,
            extraHeaders: null,
            ct);
        return new BlobCompleteDto(
            json["blob_id"]?.GetValue<string>() ?? string.Empty,
            json["verified"]?.GetValue<bool>() ?? false,
            json["size_bytes"]?.GetValue<long>() ?? 0);
    }

    public async Task<DownloadResult> DownloadBlobAsync(
        string baseUrl,
        string token,
        string sha256,
        string targetFile,
        long offset,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                Url(baseUrl, $"/api/v1/blobs/{Uri.EscapeDataString(sha256)}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
            if (offset > 0)
            {
                request.Headers.Range = new RangeHeaderValue(offset, null);
            }

            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                var text = await response.Content.ReadAsStringAsync(ct);
                throw Problem(response.StatusCode, text);
            }

            var append = response.StatusCode == HttpStatusCode.PartialContent && offset > 0;
            var start = append ? offset : 0L;
            var total = ParseTotalBytes(response, start);
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            var mode = append ? FileMode.Append : FileMode.Create;
            await using var output = new FileStream(
                targetFile,
                mode,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                useAsync: true);
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[64 * 1024];
            long written = 0;
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                written += read;
            }

            await output.FlushAsync(ct);
            return new DownloadResult(written, total, append);
        }
        catch (Exception ex) when (!(ex is ApiException) &&
                                   (ex is HttpRequestException or IOException or TaskCanceledException) &&
                                   !ct.IsCancellationRequested)
        {
            throw new NetworkException(ex.Message, ex);
        }
    }

    public async Task RevokeSelfAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        await SendAsync(
            HttpMethod.Post,
            Url(baseUrl, "/api/v1/devices/self/revoke"),
            body: null,
            token,
            extraHeaders: null,
            ct);
    }

    public async Task<TokenResult> RotateTokenAsync(
        string baseUrl,
        string token,
        string? pin,
        CancellationToken ct = default)
    {
        ConfigurePin(pin);
        var json = await SendJsonAsync(
            HttpMethod.Post,
            Url(baseUrl, "/api/v1/devices/self/token/rotate"),
            body: null,
            token,
            extraHeaders: null,
            ct);
        return ParseToken(json);
    }

    private async Task<JsonObject> SendJsonAsync(
        HttpMethod method,
        string url,
        JsonObject? body,
        string? token,
        IReadOnlyDictionary<string, string>? extraHeaders,
        CancellationToken ct)
    {
        var (_, text) = await SendAsync(method, url, body, token, extraHeaders, ct);
        return ParseObject(text);
    }

    private async Task<(int Status, string Body)> SendAsync(
        HttpMethod method,
        string url,
        JsonObject? body,
        string? token,
        IReadOnlyDictionary<string, string>? extraHeaders,
        CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            if (extraHeaders is not null)
            {
                foreach (var (name, value) in extraHeaders)
                {
                    request.Headers.TryAddWithoutValidation(name, value);
                }
            }

            if (body is not null)
            {
                request.Content = new StringContent(
                    body.ToJsonString(),
                    Encoding.UTF8,
                    "application/json");
            }

            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Problem(response.StatusCode, text);
            }

            return ((int)response.StatusCode, text);
        }
        catch (Exception ex) when (!(ex is ApiException) &&
                                   (ex is HttpRequestException or IOException or TaskCanceledException) &&
                                   !ct.IsCancellationRequested)
        {
            throw new NetworkException(ex.Message, ex);
        }
    }

    private static ApiException Problem(HttpStatusCode status, string body)
    {
        var json = TryParseObject(body);
        var code = json?["code"]?.GetValue<string>();
        var detail = json?["detail"]?.GetValue<string>()
                     ?? json?["title"]?.GetValue<string>()
                     ?? (body.Length > 0 ? body[..Math.Min(300, body.Length)] : $"HTTP {(int)status}");
        return new ApiException(code, detail, (int)status, body);
    }

    private static bool TryParseOffset(string body, out long offset)
    {
        offset = -1;
        var json = TryParseObject(body);
        var value = json?["expected_offset"];
        if (value is null)
        {
            return false;
        }

        try
        {
            offset = value.GetValue<long>();
            return offset >= 0;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            return false;
        }
    }

    private static long ParseTotalBytes(HttpResponseMessage response, long start)
    {
        var contentRange = response.Content.Headers.ContentRange;
        if (contentRange?.Length is { } length)
        {
            return length;
        }

        return response.Content.Headers.ContentLength is { } contentLength
            ? contentLength + start
            : 0;
    }

    private static JsonObject? TryParseObject(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static JsonObject ParseObject(string text) =>
        TryParseObject(text) ?? new JsonObject();

    private static TokenResult ParseToken(JsonObject json)
    {
        var scopes = new List<string>();
        if (json["scopes"] is JsonArray array)
        {
            scopes.AddRange(array.Select(node => node?.GetValue<string>()).OfType<string>());
        }

        return new TokenResult(
            json["status"]?.GetValue<string>(),
            json["device_id"]?.GetValue<string>(),
            json["token"]?.GetValue<string>(),
            scopes,
            json["server_time"]?.GetValue<string>());
    }

    private static string Url(string baseUrl, string path) => baseUrl.TrimEnd('/') + path;

    private static string SyncPayloadIso(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);

    private void ConfigurePin(string? pin)
    {
        var normalized = TlsPinning.NormalizePin(pin);
        if (normalized.Length > 0 && !TlsPinning.IsValidPin(normalized))
        {
            throw new ArgumentException(
                "Pin-ul TLS trebuie să fie SHA-256 în hex (64 caractere), nu base64.");
        }

        lock (_pinGate)
        {
            _pin = normalized;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _client.Dispose();
    }
}
