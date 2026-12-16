using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using Microsoft.Extensions.Logging;

namespace LectureCompanion.Services;

public sealed class LocalAiException(string message) : Exception(message);

public interface ILocalModelClient
{
    Task<string> ImportModelAsync(AiModelImportRequest request, CancellationToken ct = default);
    Task<AiEmbeddingResult> EmbedAsync(AiEmbeddingRequest request, CancellationToken ct = default);
}

public interface IStudyGuideJobClient
{
    Task<AiJobCreated> StartStudyGuideAsync(StudyGuideJobRequest request, CancellationToken ct = default);
    Task<AiJobCreated> RegenerateStudyGuideChapterAsync(string parentJobId, string chapterId, CancellationToken ct = default);
    Task<string?> GetResultJsonAsync(string jobId, CancellationToken ct = default);
}

public interface ILocalAiClient
{
    Task<bool> HealthAsync(CancellationToken ct = default);
    Task<AiHardwareInfo> GetHardwareAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AiModelInfo>> GetModelsAsync(CancellationToken ct = default);
    Task<AiJobInfo> InstallModelAsync(string modelId, CancellationToken ct = default);
    Task DeleteModelAsync(string modelId, CancellationToken ct = default);
    Task<AiJobCreated> StartTranscriptionAsync(AiTranscribeRequest request, CancellationToken ct = default);
    Task<AiJobCreated> StartLessonAsync(AiLessonRequest request, CancellationToken ct = default);
    Task<AiJobCreated> StartStudyAsync(AiStudyRequest request, CancellationToken ct = default);
    Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct = default);
    Task<AiVoiceTranscribeResult> TranscribeVoiceAsync(AiVoiceTranscribeRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<AiJobInfo>> GetJobsAsync(int limit = 100, CancellationToken ct = default);
    Task<AiJobInfo?> GetJobAsync(string jobId, CancellationToken ct = default);
    Task<string?> GetResultJsonAsync(string jobId, CancellationToken ct = default);
    Task<AiJobInfo> CancelJobAsync(string jobId, CancellationToken ct = default);
    Task<AiJobInfo> PauseJobAsync(string jobId, CancellationToken ct = default);
    Task<AiJobInfo> ResumeJobAsync(string jobId, CancellationToken ct = default);
    Task<AiJobInfo> RetryJobAsync(string jobId, CancellationToken ct = default);
}

/// <summary>
/// HTTP client for the loopback engine. All inference requests carry the DPAPI
/// key; there are no external endpoints and no cloud fallback.
/// </summary>
public sealed class LocalAiClient(
    ILocalAiEngineHost host,
    ILogger<LocalAiClient> logger,
    ISettingsService? settings = null) : ILocalAiClient, ILocalModelClient, IStudyGuideJobClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { Timeout = TimeSpan.FromSeconds(60) };
    // Local CPU generation can exceed a minute on the first token; chat and
    // one-shot voice recognition are interactive but still synchronous.
    private readonly HttpClient _longHttp = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { Timeout = TimeSpan.FromMinutes(10) };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _key;

    public Task<bool> HealthAsync(CancellationToken ct = default) => host.IsRunningAsync(ct);

    public async Task<AiHardwareInfo> GetHardwareAsync(CancellationToken ct = default) =>
        await SendAsync<AiHardwareInfo>(HttpMethod.Get, "/v1/hardware", null, ct);

    public async Task<IReadOnlyList<AiModelInfo>> GetModelsAsync(CancellationToken ct = default) =>
        await SendAsync<List<AiModelInfo>>(HttpMethod.Get, "/v1/models", null, ct);

    public async Task<AiJobInfo> InstallModelAsync(string modelId, CancellationToken ct = default)
    {
        var created = await SendAsync<AiJobCreated>(
            HttpMethod.Post,
            "/v1/models/install",
            new AiModelInstallRequest(modelId, true),
            ct);
        var job = await GetJobAsync(created.JobId, ct);
        return job ?? throw new LocalAiException("Jobul de instalare nu a fost găsit.");
    }

    public async Task DeleteModelAsync(string modelId, CancellationToken ct = default) =>
        await SendNoContentAsync(HttpMethod.Delete, $"/v1/models/{Uri.EscapeDataString(modelId)}", null, ct);

    public Task<string> ImportModelAsync(AiModelImportRequest request, CancellationToken ct = default) =>
        SendAsync<string>(HttpMethod.Post, "/v1/models/import", request, ct, longRunning: true);

    public async Task<AiEmbeddingResult> EmbedAsync(AiEmbeddingRequest request, CancellationToken ct = default) =>
        await SendAsync<AiEmbeddingResult>(HttpMethod.Post, "/v1/embeddings",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct, longRunning: true);

    public async Task<AiJobCreated> StartTranscriptionAsync(AiTranscribeRequest request, CancellationToken ct = default) =>
        await SendAsync<AiJobCreated>(HttpMethod.Post, "/v1/jobs/transcribe",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct);

    public async Task<AiJobCreated> StartLessonAsync(AiLessonRequest request, CancellationToken ct = default) =>
        await SendAsync<AiJobCreated>(HttpMethod.Post, "/v1/jobs/lesson",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct);

    public Task<StudyGuideProgress> GetStudyGuideProgressAsync(string jobId, CancellationToken ct = default) =>
        SendAsync<StudyGuideProgress>(HttpMethod.Get, $"/v2/jobs/study-guide/{Uri.EscapeDataString(jobId)}/coverage", null, ct);

    public async Task<AiJobCreated> StartStudyGuideAsync(StudyGuideJobRequest request, CancellationToken ct = default) =>
        await SendAsync<AiJobCreated>(HttpMethod.Post, "/v2/jobs/study-guide",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct);

    internal async Task<AiJobCreated> StartRemoteStudyGuideAsync(StudyGuideJobRequest request, CancellationToken ct) =>
        await SendAsync<AiJobCreated>(HttpMethod.Post, "/v2/jobs/study-guide/remote",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct);

    internal Task SetRemoteStudyGuidePermitAsync(string jobId, bool allowed, CancellationToken ct) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, $"/v2/jobs/study-guide/{Guid.Parse(jobId):D}/permit",
            new { allowed }, ct);

    public Task<AiJobCreated> RegenerateStudyGuideChapterAsync(string parentJobId, string chapterId,
        CancellationToken ct = default) =>
        SendAsync<AiJobCreated>(HttpMethod.Post, $"/v2/jobs/study-guide/{Uri.EscapeDataString(parentJobId)}/chapters",
            new StudyGuideRevisionRequest(chapterId), ct);

    public async Task<AiJobCreated> StartStudyAsync(AiStudyRequest request, CancellationToken ct = default) =>
        await SendAsync<AiJobCreated>(HttpMethod.Post, "/v1/jobs/study",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct);

    public async Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct = default) =>
        await SendAsync<AiChatResult>(HttpMethod.Post, "/v1/chat/answer",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct, longRunning: true);

    public async Task<AiVoiceTranscribeResult> TranscribeVoiceAsync(
        AiVoiceTranscribeRequest request,
        CancellationToken ct = default) =>
        await SendAsync<AiVoiceTranscribeResult>(HttpMethod.Post, "/v1/asr/voice",
            request with { Execution = request.Execution ?? await GetExecutionAsync(ct) }, ct, longRunning: true);

    private async Task<AiExecutionOptions?> GetExecutionAsync(CancellationToken ct)
    {
        if (settings is null)
        {
            return null;
        }

        var current = await settings.LoadAsync(ct);
        return new AiExecutionOptions(current.AiComputeMode, current.AiGpuLayers);
    }

    public async Task<IReadOnlyList<AiJobInfo>> GetJobsAsync(int limit = 100, CancellationToken ct = default) =>
        await SendAsync<List<AiJobInfo>>(HttpMethod.Get, $"/v1/jobs?limit={limit}", null, ct);

    public async Task<AiJobInfo?> GetJobAsync(string jobId, CancellationToken ct = default)
    {
        try
        {
            return await SendAsync<AiJobInfo>(HttpMethod.Get, $"/v1/jobs/{Uri.EscapeDataString(jobId)}", null, ct);
        }
        catch (LocalAiException ex) when (ex.Message.Contains("404", StringComparison.Ordinal))
        {
            return null;
        }
    }

    public async Task<string?> GetResultJsonAsync(string jobId, CancellationToken ct = default)
    {
        await EnsureReadyAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{host.BaseUrl}/v1/jobs/{Uri.EscapeDataString(jobId)}/result");
        request.Headers.Add(AiContract.HeaderName, _key!);
        using var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return null;
        }

        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async Task<AiJobInfo> CancelJobAsync(string jobId, CancellationToken ct = default) =>
        await SendAsync<AiJobInfo>(HttpMethod.Post, $"/v1/jobs/{Uri.EscapeDataString(jobId)}/cancel", null, ct);

    public async Task<AiJobInfo> PauseJobAsync(string jobId, CancellationToken ct = default) =>
        await SendAsync<AiJobInfo>(HttpMethod.Post, $"/v1/jobs/{Uri.EscapeDataString(jobId)}/pause", null, ct);

    public async Task<AiJobInfo> ResumeJobAsync(string jobId, CancellationToken ct = default) =>
        await SendAsync<AiJobInfo>(HttpMethod.Post, $"/v1/jobs/{Uri.EscapeDataString(jobId)}/resume", null, ct);

    public async Task<AiJobInfo> RetryJobAsync(string jobId, CancellationToken ct = default) =>
        await SendAsync<AiJobInfo>(HttpMethod.Post, $"/v1/jobs/{Uri.EscapeDataString(jobId)}/retry", null, ct);

    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken ct,
        bool longRunning = false)
    {
        await EnsureReadyAsync(ct);
        using var response = await SendWithRetryAsync(method, path, body, ct, longRunning);
        await EnsureSuccessAsync(response, ct);
        var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
        return value ?? throw new LocalAiException("Răspuns gol de la engine-ul AI local.");
    }

    private async Task SendNoContentAsync(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken ct,
        bool longRunning = false)
    {
        await EnsureReadyAsync(ct);
        using var response = await SendWithRetryAsync(method, path, body, ct, longRunning);
        await EnsureSuccessAsync(response, ct);
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken ct,
        bool longRunning = false)
    {
        var http = longRunning ? _longHttp : _http;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(method, $"{host.BaseUrl}{path}");
            request.Headers.Add(AiContract.HeaderName, _key!);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: JsonOptions);
            }

            try
            {
                var response = await http.SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                {
                    response.Dispose();
                    _key = await host.ReadKeyAsync(ct);
                    continue;
                }

                return response;
            }
            catch (HttpRequestException) when (attempt == 0)
            {
                logger.LogWarning("Local AI engine unreachable; restarting it once.");
                await host.EnsureRunningAsync(ct);
                _key = await host.ReadKeyAsync(ct);
            }
        }

        throw new LocalAiException("Engine-ul AI local nu răspunde.");
    }

    private async Task EnsureReadyAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_key is not null && await HealthAsync(ct))
            {
                return;
            }

            await host.EnsureRunningAsync(ct);
            _key = await host.ReadKeyAsync(ct);
            if (_key is null)
            {
                throw new LocalAiException("Cheia engine-ului AI local nu poate fi citită.");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        var message = body;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                message = error.GetString() ?? body;
            }
        }
        catch (JsonException)
        {
            // Keep the raw body.
        }

        throw new LocalAiException($"{(int)response.StatusCode}: {message}");
    }
}
