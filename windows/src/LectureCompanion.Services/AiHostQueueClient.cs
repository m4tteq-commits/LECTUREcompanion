using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace LectureCompanion.Services;

internal sealed record AiHostJob(Guid JobId, Guid RequestId, int Progress);
internal sealed record AiHostLease(AiHostJob Job, AiHostRequest Request, Guid Generation, long LeaseUntilMs);
internal sealed class AiHostQueueException(HttpStatusCode status) : Exception("AI Host request was rejected.")
{
    public HttpStatusCode Status { get; } = status;
}

internal sealed class AiHostQueueClient : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
    private static readonly string[] RequiredScopes = ["ai:lease", "ai:heartbeat", "ai:report", "ai:complete", "blob:read", "blob:write"];
    private readonly HttpClient _http;
    private readonly HttpSyncApi _blobs = new();
    private readonly string _origin;
    private readonly string _token;
    private readonly string _pin;

    public AiHostQueueClient(Uri origin, string token, string pin)
    {
        if (origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/" ||
            origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            throw new ArgumentException("AI Host requires an HTTPS origin.", nameof(origin));
        _origin = origin.GetLeftPart(UriPartial.Authority);
        _token = token;
        _pin = pin;
        _http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ServerCertificateCustomValidationCallback = (_, cert, chain, errors) =>
                TlsPinning.Validate(cert, chain, errors, pin),
        })
        {
            BaseAddress = origin, Timeout = TimeSpan.FromSeconds(9), MaxResponseContentBufferSize = 8 * 1024 * 1024,
        };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _http.DefaultRequestHeaders.Add("X-Protocol-Version", "1");
    }

    public async Task<bool> IsHostAsync(string expectedId, CancellationToken ct) =>
        await SendAsync<Identity>("identity", HttpMethod.Get, null, ct) is { Scopes: { } scopes } identity &&
        identity.DeviceId == expectedId && RequiredScopes.All(scope => scopes.Contains(scope, StringComparer.Ordinal));

    public Task<AiHostLease?> ClaimAsync(CancellationToken ct) =>
        SendAsync<AiHostLease>("lease", HttpMethod.Post, null, ct);

    public async Task<AiHostManifestEntry[]> SourcesAsync(AiHostLease lease, CancellationToken ct) =>
        await SendAsync<AiHostManifestEntry[]>(PathFor(lease, "sources"), HttpMethod.Post, new { lease.Generation }, ct)
            ?? throw new InvalidDataException("Remote manifest is absent.");

    public Task HeartbeatAsync(AiHostLease lease, CancellationToken ct) =>
        TransitionAsync(lease, "heartbeat", new { lease.Generation }, ct);

    public Task ReportAsync(AiHostLease lease, string state, int progress, CancellationToken ct) =>
        TransitionAsync(lease, "progress", new { lease.Generation, state, progress }, ct);

    public Task FailAsync(AiHostLease lease, string failureCode, bool retryable, CancellationToken ct) =>
        TransitionAsync(lease, "fail", new { lease.Generation, failureCode, retryable }, ct);

    public Task CompleteAsync(AiHostLease lease, string sha256, int sizeBytes, CancellationToken ct) =>
        TransitionAsync(lease, "complete", new { lease.Generation, sha256, sizeBytes }, ct);

    public async Task DownloadAsync(string sha, string destination, CancellationToken ct)
    {
        if (!AiHostSources.IsSha256(sha))
            throw new InvalidDataException("Invalid remote blob hash.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(3));
        ct = deadline.Token;
        using var response = await _http.GetAsync($"api/v1/blobs/{sha}", HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new AiHostQueueException(response.StatusCode);
        var length = response.Content.Headers.ContentLength;
        if (length is < 1 or > AiHostSources.MaximumBlobBytes)
            throw new InvalidDataException("Remote blob exceeds the source limit.");
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        var buffer = new byte[65536];
        var total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) != 0)
        {
            total += read;
            if (total > AiHostSources.MaximumBlobBytes)
                throw new InvalidDataException("Remote blob exceeds the source limit.");
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        if (length is not null && total != length)
            throw new InvalidDataException("Remote blob was truncated.");
    }

    public async Task UploadAsync(string sha, byte[] result, CancellationToken ct)
    {
        if (result.Length is < 1 or > AiHostSources.MaximumBlobBytes)
            throw new InvalidDataException("Remote result exceeds the allowed size.");
        var upload = await _blobs.CreateUploadAsync(_origin, _token, sha, result.Length, "application/json",
            "ai-studio-draft.json", _pin, ct);
        if (upload.AlreadyPresent)
            return;
        var session = upload.Session!;
        var offset = session.Offset;
        if (offset < 0 || offset > result.Length || session.ChunkSize < 1)
            throw new InvalidDataException("Invalid server upload session.");
        while (offset < result.Length)
        {
            var count = (int)Math.Min(Math.Min(session.ChunkSize, 1024 * 1024), result.Length - offset);
            var position = await _blobs.UploadChunkAsync(_origin, _token, session.UploadId, offset,
                result.AsSpan((int)offset, count).ToArray(), _pin, ct);
            if (position != offset + count)
                throw new InvalidDataException("Server upload offset does not match.");
            offset = position;
        }
        var completed = await _blobs.CompleteUploadAsync(_origin, _token, session.UploadId, _pin, ct);
        if (!completed.Verified || completed.SizeBytes != result.Length)
            throw new InvalidDataException("Server did not verify the uploaded result.");
    }

    private async Task TransitionAsync(AiHostLease lease, string action, object body, CancellationToken ct)
    {
        if (await SendAsync<JsonElement?>(PathFor(lease, action), HttpMethod.Post, body, ct) is null)
            throw new InvalidDataException("Server transition acknowledgement is absent.");
    }

    private async Task<T?> SendAsync<T>(string path, HttpMethod method, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"api/v1/ai/host/{path}");
        if (body is not null)
            request.Content = JsonContent.Create(body, options: Json);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new AiHostQueueException(response.StatusCode);
        return response.StatusCode == HttpStatusCode.NoContent
            ? default : await response.Content.ReadFromJsonAsync<T>(Json, ct);
    }

    private static string PathFor(AiHostLease lease, string action) => $"jobs/{lease.Job.JobId:D}/{action}";
    private sealed record Identity(string DeviceId, string[] Scopes);

    public void Dispose()
    {
        _http.Dispose();
        _blobs.Dispose();
    }
}
