using HybridSdfEngine.Materials;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;
using System.Numerics;

namespace EngineChecks;

internal static class TraceChecks
{
    internal static void Run()
    {
        CheckQueries();
        CheckNormal(null, 6);
        CheckNormal(static (p, _) => p, 0);
        CheckNormal(static (_, _) => Vector3.Zero, 6);
        CheckIndex();
        CheckStepImage();
        Console.WriteLine("Trace counters: parallel rays, BVH, normal fallback, limits and step image passed.");
    }

    private static void CheckQueries()
    {
        using var counters = new TraceCounters();
        var ball = new SdfRelayObject(new(0, 0, 3), static p => p.Length() - 1);
        var plane = new SdfPlane(new(0, 0, 8), Vector3.UnitZ);
        var tracer = new SceneTracer(new Scene([ball, plane])) { Counters = counters };
        var hit = tracer.Trace(Vector3.Zero, Vector3.UnitZ);
        if (hit.SdfSteps != 2 || hit.ClosestObject != ball)
            throw new InvalidOperationException("The terminal distance query was not counted.");
        var limited = tracer.Trace(Vector3.Zero, Vector3.UnitZ, maxSteps: 1);
        if (!limited.StepLimitReached || !tracer.Occluded(Vector3.Zero, Vector3.UnitZ, 5, maxSteps: 1))
            throw new InvalidOperationException("Expected a limited primary and blocked shadow.");
        var snapshot = counters.Snapshot(reset: true);
        if (snapshot is not { AnalyticTests: 3, FieldCalls: 4, SdfSteps: 4, StepLimits: 2, ShadowStepLimits: 1, BvhNodes: 0 } ||
            counters.Snapshot() != default)
            throw new InvalidOperationException($"Unexpected linear counts or reset: {snapshot}.");
    }

    private static void CheckNormal(Func<Vector3, float, Vector3>? gradient, int calls)
    {
        using var counters = new TraceCounters { MeasureTimings = true };
        var shape = new SdfRelayObject(new(0, 0, 3), static p => p.Length() - 1)
        {
            NormalFunction = gradient,
            Material = StandardMaterials.Matte()
        };
        var pipeline = new RenderPipeline(new Scene([shape]), new Camera());
        pipeline.Renderer.Tracer.Counters = counters;
        using var frame = pipeline.PrepareFrame();
        foreach (var mode in new[] { RenderMode.Realtime, RenderMode.Bsdf })
        {
            pipeline.Mode = mode;
            Parallel.For(0, 128, _ => pipeline.ActiveRenderer.RenderRay(Vector3.Zero, Vector3.UnitZ));
            var stats = counters.Snapshot(reset: true);
            if (stats.Primary != 128 || stats.FieldCalls != 256 || stats.NormalFieldCalls != calls * 128)
                throw new InvalidOperationException($"Incorrect parallel normal counts in {mode}: {stats}.");
        }
    }

    private static void CheckIndex()
    {
        using var counters = new TraceCounters();
        var shapes = Enumerable.Range(0, 16).Select(i =>
            new SdfRelayObject(new(3 * i, 0, 4), static p => p.Length() - 1) { BoundsHalfSize = Vector3.One });
        var spheres = Enumerable.Range(0, 16).Select(i => new SdfSphere(new(3 * i, 0, 9), 1));
        var tracer = new SceneTracer(new Scene([.. shapes, .. spheres])) { Counters = counters };
        using var frame = tracer.PrepareFrame();
        var hit = tracer.Trace(Vector3.Zero, Vector3.UnitZ);
        var stats = counters.Snapshot();
        if (!hit.Hit || stats.BvhNodes == 0 || stats.AnalyticTests is <= 0 or >= 16 ||
            stats.FieldCalls is <= 0 or >= 32 || stats.SdfSteps != 2)
            throw new InvalidOperationException($"Incorrect BVH pruning counters: {stats}.");
    }

    private static void CheckStepImage()
    {
        var scene = new Scene([new SdfRelayObject(new(0, 0, 3), static p => p.Length() - 1)]);
        var pipeline = new RenderPipeline(scene, new Camera());
        var profile = new RenderProfileBuilder().Replace("Trace", new SdfStepsPass()).Build();
        var renderer = new FrameRenderer(pipeline, profile);
        var settings = new RenderSettings();
        Vector3 Pixel() => renderer.Render(settings, 1, 1, SceneChanges.All)![0];
        Vector3 normal = Pixel();
        pipeline.RealtimeRenderer.MaxSteps = 1;
        if (normal == Vector3.Zero || normal == new Vector3(1, 0, 1) || Pixel() != new Vector3(1, 0, 1))
            throw new InvalidOperationException("March limit did not change the diagnostic color.");
        pipeline.ReplaceScene(new Scene([new SdfSphere(new(0, 0, 3), 1)]));
        if (Pixel() != Vector3.Zero) throw new InvalidOperationException("Analytic geometry used SDF steps.");
    }
}
