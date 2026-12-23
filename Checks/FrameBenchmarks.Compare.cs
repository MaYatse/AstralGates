using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Tracing;
using System.Diagnostics;

namespace AstralGates.Checks;

internal static partial class FrameBenchmarks
{
    private enum Instrumentation { Off, Counters, Timings }

    private sealed record Trial(Workload Scene, string Profile, AntiAliasing Aa, bool Auto, int Hz,
        Instrumentation Diagnostics, int Skip, int Count);

    private readonly record struct Quality(int Scale, int AdaptiveLimit, int SecondaryLimit,
        int StepLimit, int ShadowStepLimit, int SendInterval)
    {
        public static Quality Capture(RenderSettings settings, RealtimeRenderer renderer)
        {
            var budget = settings.Budget;
            return new(settings.ScalePercent, settings.AdaptiveSsaa ? budget.AdaptivePercent : 0,
                Math.Max(0, renderer.MaxSecondaryRays - budget.SecondaryReduction),
                renderer.MaxSteps, renderer.ShadowMaxSteps, budget.SendInterval);
        }
    }

    private sealed record Measurement(int Frame, bool IsWarmup, FrameCost Cost, int Width, int Height,
        AdaptiveMetrics Adaptive, double RefinedPercent, Quality Applied, Quality Next,
        BudgetDecision Decision, string? Control, PassMetrics[] Passes, TraceSnapshot? Rays);

    private sealed record Result(Measurement[] Samples, double Seconds, string Hash, Errors? Error);

    internal static async Task CompareAsync(bool quick, bool free)
    {
        int skip = quick ? 2 : Warmup, count = quick ? 6 : Frames;
        int diagSkip = quick ? 2 : 6, diagCount = quick ? 6 : 24;
        using var report = new ComparisonReport();
        var glassReference = ReferenceFrame(Demo, diagSkip + diagCount - 1);
        int hz = free ? 0 : 60;
        foreach (var scene in new[] { Demo, Relay, Mixed })
        {
            var reference = ReferenceFrame(scene, skip + count - 1);
            foreach (var trial in Profiles(scene, hz, skip, count))
                report.Write(trial, await RunTrialAsync(trial, reference));

            await CompareOverheadAsync(report, Diagnostic(scene, diagSkip, diagCount), scene == Demo ? glassReference : null);
        }
        foreach (var scene in Variants())
        {
            var trial = Diagnostic(scene, diagSkip, diagCount);
            var reference = scene.Name.StartsWith("demo-glass", StringComparison.Ordinal) ? glassReference : null;
            report.Write(trial, await RunTrialAsync(trial, reference));
        }
    }

    // Keep pacing and automatic quality changes out of the counter overhead measurement.
    private static async Task CompareOverheadAsync(ComparisonReport report, Trial control, Reference? reference)
    {
        string? expected = null;
        foreach (var instrumentation in Enum.GetValues<Instrumentation>())
        {
            var trial = control with { Diagnostics = instrumentation };
            var result = await RunTrialAsync(trial, reference);
            expected ??= result.Hash;
            if (result.Hash != expected) throw new InvalidOperationException("Diagnostics changed the image.");
            report.Write(trial, result);
        }
    }

    private static Trial Diagnostic(Workload scene, int skip, int count) =>
        new(scene, "control", AntiAliasing.Off, false, 0, Instrumentation.Timings, skip, count);

    private static IEnumerable<Trial> Profiles(Workload scene, int hz, int skip, int count)
    {
        var off = new Trial(scene, "Off", AntiAliasing.Off, false, hz, Instrumentation.Counters, skip, count);
        yield return off;
        yield return off with { Profile = "SMAA", Aa = AntiAliasing.Smaa };
        yield return off with { Profile = "SSAA2", Aa = AntiAliasing.Ssaa2 };
        yield return off with { Profile = "ADAPT10", Aa = AntiAliasing.Adaptive };
        yield return off with { Profile = "Auto", Aa = AntiAliasing.Adaptive, Auto = true };
    }

    private static async Task<Result> RunTrialAsync(Trial trial, Reference? reference)
    {
        var scene = trial.Scene;
        var world = scene.Create();
        var pipeline = world.Pipeline;
        var renderer = new FrameRenderer(pipeline);
        var menu = new DebugMenu();
        var settings = menu.Settings;
        settings.AntiAliasing = trial.Aa;
        settings.AutoScale = trial.Auto;
        var overlay = new CheckOverlay(menu);
        using var output = new ConsoleOutput(Stream.Null, scene.Width, scene.Height);
        using var counters = trial.Diagnostics == Instrumentation.Off ? null :
            new TraceCounters { MeasureTimings = trial.Diagnostics == Instrumentation.Timings };
        pipeline.Renderer.Tracer.Counters = counters;
        var samples = new Measurement[trial.Skip + trial.Count];
        long origin = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            if (i == trial.Skip) origin = Stopwatch.GetTimestamp();
            var applied = Quality.Capture(settings, pipeline.RealtimeRenderer);
            long start = Stopwatch.GetTimestamp();
            var changes = world.Update(i);
            double update = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var cost = await renderer.RenderToAsync(settings, output, changes, overlay, update)
                ?? throw new InvalidOperationException("Expected a newly traced benchmark frame.");
            settings.Observe(cost);
            var next = Quality.Capture(settings, pipeline.RealtimeRenderer);
            int width = renderer.Shader.ResolutionX, height = renderer.Shader.ResolutionY;
            var aa = renderer.Shader.LastAdaptive;
            samples[i] = new(i, i < trial.Skip, cost, width, height, aa, 100d * aa.Refined / (width * height),
                applied, next, settings.Budget.LastDecision, settings.Budget.DecisionPass,
                renderer.LastPasses.ToArray(), counters?.Snapshot(reset: true));
            if (trial.Hz == 60 && i >= trial.Skip) Pace(origin, i - trial.Skip + 1);
        }
        double elapsed = Stopwatch.GetElapsedTime(origin).TotalSeconds;
        string hash = Fingerprint(renderer);
        Errors? error = reference == null ? null : CompareImage(reference, scene, renderer);
        if (!trial.Auto) VerifyFixed(trial, samples[^1].Rays, hash);
        pipeline.Renderer.Tracer.Counters = null;
        return new(samples, elapsed, hash, error);
    }
}
