using LectureCompanion.Server.Contracts;

namespace LectureCompanion.Server.Infrastructure;

public static class ApiProblem
{
    public static IResult Create(
        HttpContext context,
        int status,
        string code,
        string title,
        string? detail = null,
        object? errors = null)
    {
        var body = new
        {
            type = $"https://lecturecompanion.local/errors/{code}",
            title,
            status,
            code,
            detail,
            instance = context.Request.Path.Value,
            request_id = context.TraceIdentifier,
            errors,
        };

        return Results.Json(
            body,
            ServerJson.Options,
            contentType: "application/problem+json",
            statusCode: status);
    }

    public static IResult Validation(HttpContext context, string detail) =>
        Create(context, StatusCodes.Status400BadRequest, "validation_failed", "Cerere invalidă", detail);

    public static IResult Unauthorized(HttpContext context, string code, string detail) =>
        Create(context, StatusCodes.Status401Unauthorized, code, "Autentificare eșuată", detail);

    public static IResult Forbidden(HttpContext context, string code, string detail) =>
        Create(context, StatusCodes.Status403Forbidden, code, "Acces interzis", detail);

    public static IResult NotFound(HttpContext context, string code = "not_found") =>
        Create(context, StatusCodes.Status404NotFound, code, "Resursă inexistentă");

    public static IResult Conflict(HttpContext context, string code, string detail) =>
        Create(context, StatusCodes.Status409Conflict, code, "Conflict", detail);

    public static IResult Gone(HttpContext context, string code, string detail) =>
        Create(context, StatusCodes.Status410Gone, code, "Resursă expirată", detail);

    public static IResult TooLarge(HttpContext context, string code, string detail) =>
        Create(context, StatusCodes.Status413PayloadTooLarge, code, "Prea mare", detail);

    public static IResult Unprocessable(HttpContext context, string code, string detail) =>
        Create(context, StatusCodes.Status422UnprocessableEntity, code, "Date invalide", detail);

    public static IResult InsufficientStorage(HttpContext context, string detail) =>
        Create(context, StatusCodes.Status507InsufficientStorage, "quota.exceeded", "Spațiu insuficient", detail);

    public static IResult RateLimited(HttpContext context) =>
        Create(context, StatusCodes.Status429TooManyRequests, "rate_limited", "Prea multe cereri");
}
