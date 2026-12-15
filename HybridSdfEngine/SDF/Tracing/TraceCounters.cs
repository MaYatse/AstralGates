namespace HybridSdfEngine.SDF.Tracing;

/// <summary>Optional worker-local diagnostics. Read totals between frames, after all workers join.</summary>
public sealed class TraceCounters : IDisposable
{
    private sealed class Worker
    {
        public long Primary, Secondary, Shadows, Steps;
    }

    private readonly ThreadLocal<Worker> _workers = new(() => new Worker(), trackAllValues: true);

    internal void Ray(bool primary)
    {
        var worker = _workers.Value!;
        if (primary) worker.Primary++;
        else worker.Secondary++;
    }

    internal void Shadow() => _workers.Value!.Shadows++;
    internal void Step() => _workers.Value!.Steps++;

    public (long Primary, long Secondary, long Shadows, long SdfSteps) Totals()
    {
        long primary = 0, secondary = 0, shadows = 0, steps = 0;
        foreach (var worker in _workers.Values)
        {
            primary += worker.Primary;
            secondary += worker.Secondary;
            shadows += worker.Shadows;
            steps += worker.Steps;
        }
        return (primary, secondary, shadows, steps);
    }

    public void Dispose() => _workers.Dispose();
}
