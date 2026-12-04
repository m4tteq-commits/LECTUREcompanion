namespace LectureCompanion.LocalAI;

/// <summary>
/// Serializes heavy model work (ASR, LLM, TTS preparation) so two models never
/// compete for the same 6 GB of VRAM/RAM. Interactive chat and voice requests
/// wait for a running job instead of loading a second model.
/// </summary>
public sealed class ModelScheduler
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IDisposable> AcquireAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        return new Lease(_gate);
    }

    private sealed class Lease(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Release();
            }
        }
    }
}
