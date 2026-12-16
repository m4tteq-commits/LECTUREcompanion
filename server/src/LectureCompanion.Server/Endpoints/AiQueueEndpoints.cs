using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Infrastructure;

namespace LectureCompanion.Server.Endpoints;

public static class AiQueueEndpoints
{
    public static void MapAiQueueEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/admin/ai/courses/{courseId}/devices/{deviceId}",
            (string courseId, string deviceId, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.SetGrant(http, courseId, deviceId, grant: true, ct))
            .AddEndpointFilter<AdminAuthFilter>();
        app.MapDelete("/api/v1/admin/ai/courses/{courseId}/devices/{deviceId}",
            (string courseId, string deviceId, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.SetGrant(http, courseId, deviceId, grant: false, ct))
            .AddEndpointFilter<AdminAuthFilter>();

        var jobs = app.MapGroup("/api/v1/ai/jobs");
        jobs.MapPost("/", (AiQueueSubmit request, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.Submit(http, request, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:submit");
        jobs.MapGet("/{id:guid}", (Guid id, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.ReadOrCancel(http, id, cancel: false, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:read");
        jobs.MapPost("/{id:guid}/cancel", (Guid id, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.ReadOrCancel(http, id, cancel: true, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:cancel");

        var host = app.MapGroup("/api/v1/ai/host");
        host.MapGet("/identity", (HttpContext http, AiJobQueue queue, CancellationToken ct) => queue.Identity(http, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:lease");
        host.MapPost("/lease", (HttpContext http, AiJobQueue queue, CancellationToken ct) => queue.Lease(http, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:lease");
        host.MapPost("/jobs/{id:guid}/sources",
            (Guid id, AiQueueHeartbeat request, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.Sources(http, id, request, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:lease");
        host.MapPost("/jobs/{id:guid}/heartbeat",
            (Guid id, AiQueueHeartbeat request, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.Heartbeat(http, id, request, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:heartbeat");
        host.MapPost("/jobs/{id:guid}/progress",
            (Guid id, AiQueueProgress request, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.Report(http, id, request, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:report");
        host.MapPost("/jobs/{id:guid}/fail",
            (Guid id, AiQueueFail request, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.Fail(http, id, request, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:report");
        host.MapPost("/jobs/{id:guid}/complete",
            (Guid id, AiQueueComplete request, HttpContext http, AiJobQueue queue, CancellationToken ct) =>
                queue.Complete(http, id, request, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:complete");
    }
}
