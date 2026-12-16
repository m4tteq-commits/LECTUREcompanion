using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Infrastructure;
using LectureCompanion.LocalAI;
using LectureCompanion.LocalAI.Asr;
using LectureCompanion.LocalAI.Hardware;
using LectureCompanion.LocalAI.Jobs;
using LectureCompanion.LocalAI.Llm;
using LectureCompanion.LocalAI.Models;

var root = ReadArg("--root") ?? Environment.GetEnvironmentVariable("LC_AI_ROOT");
var portText = ReadArg("--port") ?? Environment.GetEnvironmentVariable("LC_AI_PORT");
var port = int.TryParse(portText, out var parsedPort) && parsedPort is >= 0 and < 65536
    ? parsedPort
    : AiContract.DefaultPort;

var paths = new AiPaths(root);
paths.EnsureDirectories();
// Only one worker may recover and process the persisted queue for this root.
var lockPath = Path.Combine(paths.Root, "engine.lock");
LinuxPrivateFiles.CheckStateFile(lockPath);
await using var instanceLock = File.Open(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
var endpointFile = Path.Combine(paths.Root, "engine-endpoint.json");
var temporaryFile = endpointFile + ".part";
LinuxPrivateFiles.CheckStateFile(temporaryFile);
LinuxPrivateFiles.CheckStateFile(endpointFile);
var apiKey = EngineKey.GetOrCreate(paths);

var builder = WebApplication.CreateSlimBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddSingleton(paths);
builder.Services.AddSingleton<AiJobStore>();
builder.Services.AddSingleton<ModelManager>();
builder.Services.AddSingleton<WhisperTranscriber>();
builder.Services.AddSingleton<LlamaRunner>();
builder.Services.AddSingleton<LessonGenerator>();
builder.Services.AddSingleton<StudyGenerator>();
builder.Services.AddSingleton<ChatGenerator>();
builder.Services.AddSingleton<VoiceAsr>();
builder.Services.AddSingleton<ModelScheduler>();
builder.Services.AddSingleton<HardwareDetector>();
builder.Services.AddSingleton<AiJobWorker>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<AiJobWorker>());

await using var app = builder.Build();
var keyBytes = Encoding.UTF8.GetBytes(apiKey);
var startedAt = DateTimeOffset.UtcNow;

app.Use(async (context, next) =>
{
    if (context.Connection.RemoteIpAddress is { } address && !IPAddress.IsLoopback(address))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    if (HttpMethods.IsGet(context.Request.Method) &&
        context.Request.Path.Equals("/v1/health", StringComparison.OrdinalIgnoreCase))
    {
        await next();
        return;
    }

    var provided = context.Request.Headers[AiContract.HeaderName].ToString();
    var providedBytes = Encoding.UTF8.GetBytes(provided);
    if (providedBytes.Length != keyBytes.Length ||
        !CryptographicOperations.FixedTimeEquals(providedBytes, keyBytes))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "Cheia engine-ului este invalidă." });
        return;
    }

    await next();
});

app.MapGet("/v1/health", () => Results.Json(new
{
    status = "ok",
    version = typeof(HardwareDetector).Assembly.GetName().Version?.ToString(3) ?? "0.5.0",
    contract = AiContract.Version,
    uptimeSeconds = (long)(DateTimeOffset.UtcNow - startedAt).TotalSeconds,
}));

app.MapGet("/v1/hardware", (HardwareDetector hardware) => Results.Json(hardware.Detect()));

app.MapGet("/v1/models", (ModelManager models, AiJobStore store) => Results.Json(models.List(store)));

app.MapPost("/v1/models/import", async (AiModelImportRequest request, ModelManager models, CancellationToken ct) =>
{
    try
    {
        return Results.Ok(await models.ImportAsync(request, ct));
    }
    catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
        InvalidOperationException or System.Text.Json.JsonException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/v1/embeddings", async (AiEmbeddingRequest request, ModelManager models,
    LlamaRunner runner, ModelScheduler scheduler, CancellationToken ct) =>
{
    var model = models.Find(request.ModelId);
    if (model?.Role != AiModelRoles.Embedding || !models.IsInstalled(model.Id) ||
        request.Texts is not { Count: >= 1 and <= 16 } ||
        request.Texts.Any(text => string.IsNullOrWhiteSpace(text) || text.Length > 8192))
    {
        return Results.BadRequest(new { error = "Alege un model GGUF de embeddings instalat și trimite 1–16 fragmente valide." });
    }

    try
    {
        using var lease = await scheduler.AcquireAsync(ct);
        var gpu = LlamaRunner.SelectGpuLayers(model.Id, new HardwareDetector().Detect(), request.Execution, embeddings: true);
        await runner.LoadAsync(model.Id, models.ResolvePrimaryPath(model.Id), gpu, 2048,
            HardwareDetector.RecommendedCpuThreads(), ct, request.Execution);
        return Results.Json(new AiEmbeddingResult(await runner.EmbedAsync(request.Texts, ct)));
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/v1/models/install", (AiModelInstallRequest request, ModelManager models, AiJobStore store, AiJobWorker worker) =>
{
    if (!request.Confirm)
    {
        return Results.BadRequest(new { error = "Descărcarea necesită confirmare explicită." });
    }

    var model = ModelCatalog.Find(request.ModelId);
    if (model is null)
    {
        return Results.NotFound(new { error = "Modelul nu este în catalog." });
    }

    if (models.IsInstalled(model.Id))
    {
        return Results.Conflict(new { error = "Modelul este deja instalat." });
    }

    var active = store.ListActiveInstallJobs()
        .FirstOrDefault(j => string.Equals(j.ModelId, model.Id, StringComparison.OrdinalIgnoreCase));
    if (active is not null)
    {
        return Results.Accepted($"/v1/jobs/{active.Id}", new AiJobCreated(active.Id));
    }

    var jobId = store.Enqueue(AiJobKinds.ModelInstall, model.Id, null, request);
    worker.Wake();
    return Results.Accepted($"/v1/jobs/{jobId}", new AiJobCreated(jobId));
});

app.MapDelete("/v1/models/{id}", (string id, ModelManager models, AiJobStore store, LlamaRunner runner) =>
{
    var model = models.Find(id);
    if (model is null)
    {
        return Results.NotFound(new { error = "Modelul nu este în catalog." });
    }

    if (store.HasActiveJobForModel(model.Id))
    {
        return Results.Conflict(new { error = "Există un job activ pentru acest model. Anulează-l înainte de ștergere." });
    }

    if (string.Equals(runner.LoadedModelId, model.Id, StringComparison.OrdinalIgnoreCase))
    {
        return Results.Conflict(new { error = "Modelul este încărcat. Reîncarcă engine-ul după terminarea jobului." });
    }

    models.Delete(model.Id);
    return Results.NoContent();
});

app.MapPost("/v1/jobs/transcribe", (AiTranscribeRequest request, ModelManager models, AiJobStore store, AiJobWorker worker) =>
{
    var error = ValidateTranscription(request, models);
    if (error is not null)
    {
        return Results.BadRequest(new { error });
    }

    var jobId = store.Enqueue(AiJobKinds.Transcribe, request.ModelId, request.LectureId, request);
    worker.Wake();
    return Results.Accepted($"/v1/jobs/{jobId}", new AiJobCreated(jobId));
});

app.MapPost("/v1/jobs/lesson", (AiLessonRequest request, ModelManager models, AiJobStore store, AiJobWorker worker) =>
{
    var error = ValidateLesson(request, models);
    if (error is not null)
    {
        return Results.BadRequest(new { error });
    }

    var jobId = store.Enqueue(AiJobKinds.Lesson, request.ModelId, request.LectureId, request);
    worker.Wake();
    return Results.Accepted($"/v1/jobs/{jobId}", new AiJobCreated(jobId));
});

app.MapStudyGuideJobs();

app.MapPost("/v1/jobs/study", (AiStudyRequest request, ModelManager models, AiJobStore store, AiJobWorker worker) =>
{
    var error = ValidateStudy(request, models);
    if (error is not null)
    {
        return Results.BadRequest(new { error });
    }

    var jobId = store.Enqueue(AiJobKinds.Study, request.ModelId, request.LectureId, request);
    worker.Wake();
    return Results.Accepted($"/v1/jobs/{jobId}", new AiJobCreated(jobId));
});

app.MapPost("/v1/chat/answer", async (AiChatRequest request, ModelManager models, ChatGenerator chat, CancellationToken ct) =>
{
    var error = ValidateChat(request, models);
    if (error is not null)
    {
        return Results.BadRequest(new { error });
    }

    var result = await chat.RunAsync(request, ct);
    return Results.Json(result);
});

app.MapPost("/v1/asr/voice", async (AiVoiceTranscribeRequest request, ModelManager models, VoiceAsr voice, CancellationToken ct) =>
{
    var error = ValidateVoice(request, models);
    if (error is not null)
    {
        return Results.BadRequest(new { error });
    }

    var result = await voice.RunAsync(request, ct);
    return Results.Json(result);
});

app.MapGet("/v1/jobs", (int? limit, AiJobStore store) => Results.Json(store.List(Math.Clamp(limit ?? 100, 1, 500)).Select(JobMapper.ToInfo)));

app.MapGet("/v1/jobs/{id}", (string id, AiJobStore store) =>
{
    var job = store.Get(id);
    return job is null ? Results.NotFound(new { error = "Jobul nu există." }) : Results.Json(JobMapper.ToInfo(job));
});

app.MapGet("/v1/jobs/{id}/result", (string id, AiJobStore store) =>
{
    var job = store.Get(id);
    if (job is null)
    {
        return Results.NotFound(new { error = "Jobul nu există." });
    }

    if (job.State == AiJobStates.Completed && !string.IsNullOrWhiteSpace(job.ResultJson))
    {
        return Results.Text(job.ResultJson, "application/json");
    }

    return job.State == AiJobStates.Failed
        ? Results.Conflict(new { error = job.Error ?? "Jobul a eșuat." })
        : Results.Conflict(new { error = "Rezultatul nu este încă disponibil." });
});

app.MapPost("/v1/jobs/{id}/cancel", (string id, AiJobStore store, AiJobWorker worker) =>
{
    var job = store.Get(id);
    if (job is null)
    {
        return Results.NotFound(new { error = "Jobul nu există." });
    }

    store.RequestCancel(id);
    worker.CancelRunning(id);
    if (job.State is AiJobStates.Queued or AiJobStates.Paused)
    {
        store.MarkCancelled(id);
    }

    return Results.Json(JobMapper.ToInfo(store.Get(id)!));
});

app.MapPost("/v1/jobs/{id}/pause", (string id, AiJobStore store, AiJobWorker worker) =>
{
    var job = store.Get(id);
    if (job is null)
    {
        return Results.NotFound(new { error = "Jobul nu există." });
    }

    if (job.State != AiJobStates.Running)
    {
        return Results.Conflict(new { error = "Doar un job care rulează poate fi pus pe pauză." });
    }

    store.RequestPause(id);
    worker.CancelRunning(id);
    return Results.Json(JobMapper.ToInfo(store.Get(id)!));
});

app.MapPost("/v1/jobs/{id}/resume", (string id, AiJobStore store, AiJobWorker worker) =>
{
    if (!store.Resume(id))
    {
        return Results.Conflict(new { error = "Jobul nu este pe pauză." });
    }

    worker.Wake();
    return Results.Json(JobMapper.ToInfo(store.Get(id)!));
});

app.MapPost("/v1/jobs/{id}/retry", (string id, AiJobStore store, AiJobWorker worker) =>
{
    if (!store.Retry(id))
    {
        return Results.Conflict(new { error = "Doar un job eșuat poate fi reîncercat." });
    }

    worker.Wake();
    return Results.Json(JobMapper.ToInfo(store.Get(id)!));
});

app.MapPost("/v1/shutdown", (IHostApplicationLifetime lifetime, AiJobWorker worker) =>
{
    worker.SignalShutdown();
    _ = Task.Run(async () =>
    {
        await Task.Delay(250);
        lifetime.StopApplication();
    });
    return Results.Accepted(value: new { status = "stopping" });
});

app.Lifetime.ApplicationStopping.Register(() => app.Services.GetRequiredService<AiJobWorker>().SignalShutdown());
app.Logger.LogInformation("Local AI engine listening on http://127.0.0.1:{Port} (contract v{Contract})", port, AiContract.Version);
await app.StartAsync();
var endpoint = new Uri(app.Urls.Single());
using var engineProcess = Process.GetCurrentProcess();
File.WriteAllText(temporaryFile, System.Text.Json.JsonSerializer.Serialize(new
{
    port = endpoint.Port,
    pid = Environment.ProcessId,
    startedTicks = LocalAiProcessIdentity.StartToken(engineProcess),
}));
File.Move(temporaryFile, endpointFile, overwrite: true);
await app.WaitForShutdownAsync();
return;

static string? ReadArg(string name)
{
    var args = Environment.GetCommandLineArgs();
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
        {
            return args[i][(name.Length + 1)..];
        }

        if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        {
            return args[i + 1];
        }
    }

    return null;
}

static string? ValidateTranscription(AiTranscribeRequest request, ModelManager models)
{
    if (request.Vocabulary?.Length > AiContract.MaxAsrVocabularyLength)
    {
        return $"Vocabularul poate avea cel mult {AiContract.MaxAsrVocabularyLength} caractere.";
    }

    if (string.IsNullOrWhiteSpace(request.LectureId))
    {
        return "Lipsește lecția.";
    }

    if (string.IsNullOrWhiteSpace(request.AudioPath) || !File.Exists(request.AudioPath))
    {
        return "Fișierul audio nu există.";
    }

    var extension = Path.GetExtension(request.AudioPath).ToLowerInvariant();
    if (extension is not (".wav" or ".m4a" or ".mp3" or ".aac" or ".flac" or ".ogg" or ".opus" or ".webm"))
    {
        return "Extensia audio nu este acceptată.";
    }

    if (request.LanguageMode is not ("auto" or "manual"))
    {
        return "Modul de limbă trebuie să fie auto sau manual.";
    }

    if (request.LanguageMode == "manual" &&
        (string.IsNullOrWhiteSpace(request.Language) || request.Language.Length is < 2 or > 3))
    {
        return "Limba manuală trebuie să fie un cod ISO de 2-3 litere.";
    }

    var model = models.Find(request.ModelId);
    if (model is null || model.Role != AiModelRoles.Asr)
    {
        return "Modelul ASR nu este valid.";
    }

    if (!models.IsInstalled(model.Id))
    {
        return "Modelul ASR nu este instalat.";
    }

    return null;
}

static string? ValidateChat(AiChatRequest request, ModelManager models)
{
    if (string.IsNullOrWhiteSpace(request.Question))
    {
        return "Întrebarea este goală.";
    }

    if (request.Context.Count > 40)
    {
        return "Prea multe fragmente de context.";
    }

    var model = models.Find(request.ModelId);
    if (model is null || model.Role != AiModelRoles.Llm)
    {
        return "Modelul LLM nu este valid.";
    }

    if (!models.IsInstalled(model.Id))
    {
        return "Modelul LLM nu este instalat.";
    }

    return null;
}

static string? ValidateVoice(AiVoiceTranscribeRequest request, ModelManager models)
{
    if (string.IsNullOrWhiteSpace(request.AudioPath) || !File.Exists(request.AudioPath))
    {
        return "Fișierul audio nu există.";
    }

    var model = models.Find(request.ModelId);
    if (model is null || model.Role != AiModelRoles.Asr)
    {
        return "Modelul ASR nu este valid.";
    }

    if (!models.IsInstalled(model.Id))
    {
        return "Modelul ASR nu este instalat.";
    }

    return null;
}

static string? ValidateStudy(AiStudyRequest request, ModelManager models)
{
    if (string.IsNullOrWhiteSpace(request.LectureId))
    {
        return "Lipsește lecția.";
    }

    if (request.Segments.Count == 0)
    {
        return "Transcrierea nu are segmente.";
    }

    if (request.Kind is not (AiStudyKinds.Flashcards or AiStudyKinds.Quiz))
    {
        return "Tipul materialului trebuie să fie flashcards sau quiz.";
    }

    if (request.Count is < 1 or > 30)
    {
        return "Numărul de elemente trebuie să fie între 1 și 30.";
    }

    var model = models.Find(request.ModelId);
    if (model is null || model.Role != AiModelRoles.Llm)
    {
        return "Modelul LLM nu este valid.";
    }

    if (!models.IsInstalled(model.Id))
    {
        return "Modelul LLM nu este instalat.";
    }

    return null;
}

static string? ValidateLesson(AiLessonRequest request, ModelManager models)
{
    if (string.IsNullOrWhiteSpace(request.LectureId))
    {
        return "Lipsește lecția.";
    }

    if (request.Segments.Count == 0)
    {
        return "Transcrierea nu are segmente.";
    }

    if (request.Level is not ("short" or "balanced" or "deep"))
    {
        return "Nivelul nu este valid.";
    }

    if (request.Style is not ("lecture_notes" or "study_guide" or "exam_sheet"))
    {
        return "Stilul nu este valid.";
    }

    var model = models.Find(request.ModelId);
    if (model is null || model.Role != AiModelRoles.Llm)
    {
        return "Modelul LLM nu este valid.";
    }

    if (!models.IsInstalled(model.Id))
    {
        return "Modelul LLM nu este instalat.";
    }

    return null;
}
