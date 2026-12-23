using HybridSdfEngine.Materials;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;
using HybridSdfEngine.Textures;
using System.Numerics;

namespace EngineChecks;

internal static class RelayChecks
{
    internal static void Run()
    {
        CheckDistanceAndMaterial();
        CheckSurface();
        CheckHeightField();
        CheckBounds();
        CheckInvalidInput();
        Console.WriteLine("SDF relay: animation, materials, UV/TBN, height fields and BVH passed.");
    }

    private static void CheckDistanceAndMaterial()
    {
        var color = new Vector3(0.1f, 0.6f, 0.2f);
        var shape = new SdfRelayObject(new(0, 0, 4), static (p, t) => p.Length() - (1 + t / 4))
        {
            Material = new DiffuseMaterial(Vector3.Zero) { Emission = new ConstantTexture<Vector3>(color) }
        };
        var scene = new Scene([shape]);
        var tracer = new SceneTracer(scene);
        Near(tracer.Trace(Vector3.Zero, Vector3.UnitZ).Dist, 3);
        shape.Time = 2;
        Near(shape.DistanceTo(shape.Position), -1.5f);
        Near(tracer.Trace(shape.Position, Vector3.UnitX).Dist, 1.5f);
        Near(tracer.Trace(Vector3.Zero, Vector3.UnitZ).Dist, 2.5f);
        if (tracer.Occluded(Vector3.Zero, Vector3.UnitZ, 2.4f) ||
            !tracer.Occluded(Vector3.Zero, Vector3.UnitZ, 2.6f))
            throw new InvalidOperationException("Incorrect shadow distance for an animated surface.");

        var pipeline = new RenderPipeline(scene, new Camera());
        using var frame = pipeline.PrepareFrame();
        Near(Vector3.Distance(pipeline.Renderer.RenderRay(Vector3.Zero, Vector3.UnitZ), color), 0);
        Near(Vector3.Distance(pipeline.RealtimeRenderer.RenderRay(Vector3.Zero, Vector3.UnitZ), color), 0);
    }

    private static void CheckSurface()
    {
        var ball = new SdfRelayObject(static p => p.Length() - 1);
        Vector3 point = new(0.6f, 0, 0.8f);
        var surface = ball.GetTextureContext(point);
        Near(Vector3.Distance(surface.GeometricNormal, point), 0);
        Near(Vector3.Distance(surface.Tangent, new(0.8f, 0, -0.6f)), 0);
        Near(Vector2.Distance(surface.UV, new(0.6f, 0)), 0);
        Near(ball.GetNormal(Vector3.Zero).Length(), 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 128; i++) _ = ball.GetTextureContext(point);
        if (GC.GetAllocatedBytesForCurrentThread() != before)
            throw new InvalidOperationException("Sampling an SDF relay allocated memory.");

        var custom = new SdfRelayObject(Vector3.One, static _ =>
            throw new InvalidOperationException("Analytic normals should bypass finite differences."))
        {
            Time = 2,
            NormalFunction = static (_, t) => Vector3.UnitY * t,
            UvMapping = static (p, t) => new(p.Z + t, p.X),
            TangentFunction = static (_, _) => new(0, 1, 2)
        };
        var mapped = custom.GetTextureContext(new(4, 1, 2));
        Near(Vector2.Distance(mapped.UV, new(3, 3)), 0);
        Near(Vector3.Distance(mapped.GeometricNormal, Vector3.UnitY), 0);
        Near(Vector3.Distance(mapped.Tangent, Vector3.UnitZ), 0);
        Near(Vector3.Distance(mapped.Bitangent, Vector3.UnitX), 0);
    }

    private static void CheckHeightField()
    {
        var plane = SdfRelayObject.FromHeightField(Vector3.Zero,
            static (u, v, t) => 2 * u - v + t, maxSlope: MathF.Sqrt(5));
        plane.Time = 1;
        Near(plane.DistanceTo(Vector3.Zero), -1 / MathF.Sqrt(6));
        var surface = plane.GetTextureContext(new(1, 1, 2));
        Near(Vector3.Distance(surface.GeometricNormal, Vector3.Normalize(new(-2, 1, 1))), 0);
        Near(Vector3.Distance(surface.Tangent, Vector3.Normalize(new(1, 2, 0))), 0);
        Near(Vector2.Distance(surface.UV, new(1, -2)), 0);
        var tracer = new SceneTracer(new Scene([plane]));
        var hit = tracer.Trace(new(0, 4, 0), -Vector3.UnitY);
        Near(hit.Dist, 3, 0.003f);
    }

    private static void CheckBounds()
    {
        var balls = Enumerable.Range(1, 10).Select(i =>
            new SdfRelayObject(new(10 * i, 0, 3), static p => p.Length() - 1)
            {
                BoundsHalfSize = Vector3.One
            }).ToArray();
        var unbounded = new SdfRelayObject(static p => 6 - p.Z);
        var tracer = new SceneTracer(new Scene([.. balls, unbounded]));
        using (tracer.PrepareFrame())
            if (tracer.Trace(Vector3.Zero, Vector3.UnitZ).ClosestObject != unbounded)
                throw new InvalidOperationException("BVH omitted an unbounded relay.");

        balls[0].Set(new(0, 0, 3));
        using (tracer.PrepareFrame(SceneChanges.Transform))
            if (tracer.Trace(Vector3.Zero, Vector3.UnitZ).ClosestObject != balls[0])
                throw new InvalidOperationException("BVH missed a moving relay.");
    }

    private static void CheckInvalidInput()
    {
        Throws<ArgumentNullException>(() => new SdfRelayObject((Func<Vector3, float>)null!));
        Throws<ArgumentException>(() => new SdfRelayObject(static p => p.Y) { BoundsHalfSize = Vector3.Zero });
        Throws<ArgumentException>(() => new SdfRelayObject(static p => p.Y) { NormalEpsilon = 0 });
        Throws<ArgumentException>(() => new SdfRelayObject(static p => p.Y) { Time = float.NaN });
        Throws<ArgumentException>(() => SdfRelayObject.FromHeightField(Vector3.Zero, static (_, _, _) => 0, -1));
        Throws<InvalidOperationException>(() => new SdfRelayObject(static _ => float.NaN).DistanceTo(Vector3.Zero));
        var invalidUv = new SdfRelayObject(static p => p.Y) { UvMapping = static (_, _) => new(float.NaN) };
        Throws<InvalidOperationException>(() => invalidUv.GetTextureContext(Vector3.Zero));
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Near(float actual, float expected, float tolerance = 0.0002f)
    {
        if (!(MathF.Abs(actual - expected) <= tolerance))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
