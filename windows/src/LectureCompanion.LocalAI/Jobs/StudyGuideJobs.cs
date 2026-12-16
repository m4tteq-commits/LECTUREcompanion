using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.LocalAI.Llm;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Jobs;

internal sealed record StudyGuideJobInput(StudyGuideJobRequest? Request, string? ParentJobId, string? ChapterId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? RemoteControlled = null);

internal static class StudyGuideJobs
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    internal static void MapStudyGuideJobs(this WebApplication app)
    {
        app.MapPost("/v2/jobs/study-guide", (StudyGuideJobRequest request, ModelManager models, AiJobStore store, AiJobWorker worker) =>
            Enqueue(request, models, store, worker, null));
        app.MapPost("/v2/jobs/study-guide/remote", (StudyGuideJobRequest request, ModelManager models, AiJobStore store, AiJobWorker worker) =>
            Enqueue(request, models, store, worker, true));

        app.MapPost("/v2/jobs/study-guide/{id:guid}/permit", (string id, RemotePermit body, AiJobStore store, AiJobWorker worker) =>
        {
            if (!store.SetRemotePermit(id, body.Allowed))
                return Results.NotFound();
            worker.Wake();
            return Results.Ok(new { allowed = body.Allowed });
        });

        static IResult Enqueue(StudyGuideJobRequest request, ModelManager models, AiJobStore store,
            AiJobWorker worker, bool? remote)
        {
            try
            {
                request.Verify();
                LessonGenerator.RequireStudyGuideModel(request.ModelId, models);
                var id = store.EnqueueStudyGuide(request.JobId, request.ModelId, request.Context.LectureId,
                    new(request, null, null, remote));
                worker.Wake();
                return Results.Accepted($"/v1/jobs/{id}", new AiJobCreated(id));
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
            {
                return Results.BadRequest(new { error = "Cererea v2, modelul sau snapshot-ul furnizat este invalid." });
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict(new { error = "Acest ID de job este deja folosit de o altă cerere." });
            }
        }

        app.MapGet("/v2/jobs/study-guide/{id}/coverage", (string id, AiJobStore store) =>
        {
            if (store.Get(id) is not { Kind: AiJobKinds.StudyGuide } job)
                return Results.NotFound();
            var input = Read<StudyGuideJobInput>(job.InputJson);
            var context = input.Request?.Context ??
                (input.ParentJobId is { } parent && input.ChapterId is { } chapter
                    ? ReadParent(store, parent, chapter).Request.Context : null);
            if (context is null)
                return Results.NotFound();

            var checkpoint = job.CheckpointJson is { } json ? Read<StudyGuideCheckpoint>(json) : null;
            var recorded = checkpoint?.Map.ToDictionary(item => item.Outcome.WindowId, item => item.Outcome);
            return Results.Ok(new StudyGuideProgress(context.Windows.Select(window =>
                recorded?.GetValueOrDefault(window.Id) ?? new StudyGuideWindowOutcome(window.Id, StudyGuideWindowStatus.Pending))
                .ToImmutableArray()));
        });

        app.MapPost("/v2/jobs/study-guide/{id}/chapters", (string id, StudyGuideRevisionRequest body,
            ModelManager models, AiJobStore store, AiJobWorker worker) =>
        {
            try
            {
                var parent = ReadParent(store, id, body.ChapterId);
                LessonGenerator.RequireStudyGuideModel(parent.Request.ModelId, models);
                var jobId = store.EnqueueStudyGuide(UuidV7.NewId(), parent.Request.ModelId, parent.Request.Context.LectureId,
                    new(null, id, body.ChapterId));
                worker.Wake();
                return Results.Accepted($"/v1/jobs/{jobId}", new AiJobCreated(jobId));
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException)
            {
                return Results.BadRequest(new { error = "Revizuirea cere un capitol complet și snapshot-ul original." });
            }
        });
    }

    internal static async Task RunAsync(JobRecord job, AiJobStore store, LessonGenerator generator, CancellationToken ct)
    {
        CheckStopRequest();
        var input = Read<StudyGuideJobInput>(job.InputJson);
        var checkpoint = job.CheckpointJson is null ? null : Read<StudyGuideCheckpoint>(job.CheckpointJson);
        var parent = input.ParentJobId is { } id ? ReadParent(store, id, input.ChapterId) : null;
        var request = parent?.Request ?? input.Request ??
            throw new InvalidDataException("Jobul nu conține o captură validă a surselor.");

        var result = await generator.RunStudyGuideAsync(request, checkpoint, parent?.Revision, (state, _) =>
        {
            CheckStopRequest();
            store.SetCheckpoint(job.Id, JsonSerializer.Serialize(state, Json));
            return Task.CompletedTask;
        }, (progress, stage, _) =>
        {
            CheckStopRequest();
            store.Progress(job.Id, progress, stage);
            return Task.CompletedTask;
        }, ct);

        CheckStopRequest();
        if (!store.CompleteStudyGuide(job.Id, JsonSerializer.Serialize(result, Json)))
            throw new OperationCanceledException(ct);

        void CheckStopRequest()
        {
            ct.ThrowIfCancellationRequested();
            if (!store.CanContinueStudyGuide(job.Id))
                throw new OperationCanceledException(ct);
        }
    }

    private static Parent ReadParent(AiJobStore store, string id, string? chapterId)
    {
        if (string.IsNullOrWhiteSpace(chapterId) ||
            store.Get(id) is not { Kind: AiJobKinds.StudyGuide, State: AiJobStates.Completed } job)
            throw new InvalidDataException("Generarea părinte nu este disponibilă.");
        var result = Read<StudyGuideJobResult>(job.ResultJson);
        var rootJob = id == result.SnapshotJobId ? job : store.Get(result.SnapshotJobId);
        if (rootJob is not { Kind: AiJobKinds.StudyGuide, State: AiJobStates.Completed })
            throw new InvalidDataException("Snapshot-ul original al jobului nu mai este disponibil.");
        var input = Read<StudyGuideJobInput>(rootJob.InputJson);
        var request = input.Request ?? throw new InvalidDataException("Captura originală lipsește.");
        var (snapshot, plan) = request.Verify();
        var previous = StudyGuideContract.ReadV2(result.DocumentEnvelope, snapshot, plan);
        if (previous.Value?.Document.Chapters.Any(chapter => chapter.Id == chapterId) != true)
            throw new InvalidDataException("Capitolul nu apare în documentul validat al generării părinte.");

        return new(request, new(id, chapterId, Read<StudyGuideCheckpoint>(job.CheckpointJson)));
    }

    private static T Read<T>(string? json) where T : class =>
        json is null ? throw new InvalidDataException("Datele jobului nu sunt disponibile.") :
        JsonSerializer.Deserialize<T>(json, Json) ?? throw new InvalidDataException("Datele jobului sunt invalide.");

    private sealed record Parent(StudyGuideJobRequest Request, StudyGuidePipeline.Revision Revision);
    private sealed record RemotePermit(bool Allowed);
}
