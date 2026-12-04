namespace LectureCompanion.Server.Contracts;

public sealed record HealthResponse(string Status, string Service);

public sealed record VersionResponse(string Name, string Version, string Api);
