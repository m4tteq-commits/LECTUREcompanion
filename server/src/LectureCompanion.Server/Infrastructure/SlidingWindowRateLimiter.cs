using System.Collections.Concurrent;

namespace LectureCompanion.Server.Infrastructure;

/// <summary>
/// Small in-process sliding-window limiter. This is enough for a single-node
/// self-hosted deployment; a multi-node setup must move the counters to the DB.
/// </summary>
public sealed class SlidingWindowRateLimiter
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> _events = new();

    public bool TryAcquire(string key, int limit, TimeSpan window, DateTimeOffset now)
    {
        if (limit <= 0)
        {
            return true;
        }

        var queue = _events.GetOrAdd(key, _ => new ConcurrentQueue<DateTimeOffset>());
        var cutoff = now - window;

        while (queue.TryPeek(out var oldest) && oldest < cutoff)
        {
            queue.TryDequeue(out _);
        }

        if (queue.Count >= limit)
        {
            return false;
        }

        queue.Enqueue(now);
        return true;
    }
}
