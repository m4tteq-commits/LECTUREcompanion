using LectureCompanion.Server.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LectureCompanion.Server.Infrastructure;

public sealed class StudioDocumentCleanupService(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<StudioDocumentCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    public async Task<int> CleanupExpiredAsync(
        CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ServerDbContext>();

        var now = clock.GetUtcNow().ToUnixTimeSeconds();

        return await db.StudioDocumentTransfers
            .Where(t => t.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        await CleanupSafelyAsync(stoppingToken);

        using var timer = new PeriodicTimer(CleanupInterval, clock);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await CleanupSafelyAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private async Task CleanupSafelyAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await CleanupExpiredAsync(cancellationToken);

            if (deleted > 0)
            {
                logger.LogInformation(
                    "Studio cleanup removed {Count} expired transfers.",
                    deleted);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Studio document cleanup failed. It will retry at the next interval.");
        }
    }
}