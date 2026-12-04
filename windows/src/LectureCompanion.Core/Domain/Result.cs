namespace LectureCompanion.Core.Domain;

public sealed record Result(bool Ok, string? Message)
{
    public static Result Success(string? message = null) => new(true, message);

    public static Result Failure(string message) => new(false, message);
}
