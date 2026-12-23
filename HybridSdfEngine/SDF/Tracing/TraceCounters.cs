using System.Diagnostics;

namespace HybridSdfEngine.SDF.Tracing;

/// <summary>Worker times are summed across threads. They are not frame wall time.</summary>
public readonly record struct TraceSnapshot(long Primary, long Secondary, long Shadows, long SdfSteps,
    long BvhNodes, long AnalyticTests, long FieldCalls, long NormalFieldCalls, long StepLimits, long ShadowStepLimits,
    double IntersectionMs, double ShadowMs, double MaterialMs);

/// <summary>Optional worker-local diagnostics. Read totals between frames, after all workers join.</summary>
public sealed class TraceCounters : IDisposable
{
    internal sealed class Worker
    {
        internal long Primary, Secondary, Shadows, Steps, Nodes, Analytic, Fields, NormalFields, Limits, ShadowLimits;
        internal long IntersectionTicks, ShadowTicks, MaterialTicks;
    }

    private readonly ThreadLocal<Worker> _workers = new(() => new Worker(), trackAllValues: true);
    internal Worker Local => _workers.Value!;

    /// <summary>Opt in to additional timestamps per query and material sample for diagnostic runs.</summary>
    public bool MeasureTimings { get; init; }

    internal void Ray(bool primary)
    {
        var worker = Local;
        if (primary) worker.Primary++;
        else worker.Secondary++;
    }

    public (long Primary, long Secondary, long Shadows, long SdfSteps) Totals()
    {
        var snapshot = Snapshot();
        return (snapshot.Primary, snapshot.Secondary, snapshot.Shadows, snapshot.SdfSteps);
    }

    public TraceSnapshot Snapshot(bool reset = false)
    {
        long primary = 0, secondary = 0, shadows = 0, steps = 0, nodes = 0, analytic = 0;
        long fields = 0, normalFields = 0, limits = 0, shadowLimits = 0;
        long intersections = 0, visibility = 0, materials = 0;
        foreach (var worker in _workers.Values)
        {
            primary += worker.Primary;
            secondary += worker.Secondary;
            shadows += worker.Shadows;
            steps += worker.Steps;
            nodes += worker.Nodes;
            analytic += worker.Analytic;
            fields += worker.Fields;
            normalFields += worker.NormalFields;
            limits += worker.Limits;
            shadowLimits += worker.ShadowLimits;
            intersections += worker.IntersectionTicks;
            visibility += worker.ShadowTicks;
            materials += worker.MaterialTicks;
            if (reset)
            {
                worker.Primary = worker.Secondary = worker.Shadows = worker.Steps = 0;
                worker.Nodes = worker.Analytic = worker.Fields = worker.NormalFields = 0;
                worker.Limits = worker.ShadowLimits = 0;
                worker.IntersectionTicks = worker.ShadowTicks = worker.MaterialTicks = 0;
            }
        }
        double ms = 1000d / Stopwatch.Frequency;
        return new(primary, secondary, shadows, steps, nodes, analytic, fields, normalFields, limits, shadowLimits,
            intersections * ms, visibility * ms, materials * ms);
    }

    public void Dispose() => _workers.Dispose();
}
