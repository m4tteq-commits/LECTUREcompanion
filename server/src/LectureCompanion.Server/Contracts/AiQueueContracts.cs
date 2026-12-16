using System.Text.Json.Serialization;

namespace LectureCompanion.Server.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AiQueueSubmit(Guid RequestId, string CourseId, string LectureId,
    long LectureRevision, AiQueueSource[] Sources, AiQueueStudyOptions Options);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AiQueueSource(string Type, string Id, long Revision, string? Sha256 = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AiQueueStudyOptions(bool IncludePracticalExamples = true, bool IncludeDiagrams = true,
    bool IncludeTables = true, bool FullDetail = true);

public sealed record AiQueueView(Guid JobId, Guid RequestId, string State, int Attempt, int Progress,
    long CreatedAtMs, long UpdatedAtMs, long AvailableAtMs, string? FailureCode, string? ResultSha256, long? ResultSizeBytes);

public sealed record AiQueueLease(AiQueueView Job, AiQueueSubmit Request, Guid Generation, long LeaseUntilMs);
public sealed record AiQueueHeartbeat(Guid Generation);
public sealed record AiQueueProgress(Guid Generation, string State, int Progress);
public sealed record AiQueueComplete(Guid Generation, string Sha256, long SizeBytes);
public sealed record AiQueueFail(Guid Generation, bool Retryable, string FailureCode);
