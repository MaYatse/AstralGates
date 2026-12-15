using System.Diagnostics;
using System.Numerics;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Light;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;

namespace AstralGates.Checks;

internal static class Benchmarks
{
    // Geometry only, single worker. Same primary rays, including refit, no console or input hook.
    public static void Run()
    {
        var camera = new Camera { Position = new(0, 1, -6) };
        camera.SetRotation(0, -0.15f);
        Vector3[] rays = Enumerable.Range(0, 160 * 90).Select(i =>
            camera.GetRayDirection(new Vector2(i % 160 - 79.5f, 44.5f - i / 160) / 90)).ToArray();
        Console.WriteLine("160x90, median ms, 9 pairs. Analytical and SDF queries with refit.");
        foreach (int count in new[] { 3, 64, 256 })
        {
            CompareGeometry(camera, rays, count, sdf: false);
            CompareGeometry(camera, rays, count, sdf: true);
        }
        RenderFrames();
    }

    private static void CompareGeometry(Camera camera, Vector3[] rays, int count, bool sdf)
    {
        ISdfObject[] items = Enumerable.Range(0, count).Select(i =>
        {
            Vector3 p = i == 0 ? Vector3.Zero : new(6 * (i % 16 - 8), 6 * (i / 16 - 8), 6 + i % 5);
            return sdf ? (ISdfObject)new SdfTorus(p, 2, 0.5f) : new SdfSphere(p, 2.5f);
        }).ToArray();
        var scene = new Scene(items, lights: null, dynamicObjects: [items[0]]);
        var baseline = new SceneTracer(scene) { UseAcceleration = false };
        var indexed = new SceneTracer(scene);
        float[] a = new float[rays.Length], b = new float[rays.Length];

        double[] linear = new double[9], tree = new double[9];
        for (int j = -3; j < linear.Length; ++j)
        {
            items[0].Set(new(j * 0.05f, 0, 0));
            int slot = Math.Max(0, j);
            if (j % 2 == 0) linear[slot] = Measure(baseline, camera.Position, rays, a);
            tree[slot] = Measure(indexed, camera.Position, rays, b);
            if (j % 2 != 0) linear[slot] = Measure(baseline, camera.Position, rays, a);
            if (!a.SequenceEqual(b)) throw new InvalidOperationException("Benchmark depth mismatch.");
        }
        Array.Sort(linear);
        Array.Sort(tree);
        Console.WriteLine($"{(sdf ? "Torus " : "Sphere")} {count,3}: linear {linear[4],8:F2}, indexed {tree[4],8:F2}, ratio {linear[4] / tree[4]:F2}x");
    }

    private static double Measure(SceneTracer tracer, Vector3 origin, Vector3[] rays, float[] depths)
    {
        long start = Stopwatch.GetTimestamp();
        using (tracer.PrepareFrame(SceneChanges.Transform))
        {
            for (int i = 0; i < rays.Length; ++i)
                depths[i] = tracer.Trace(origin, rays[i], 100, 128).Dist;
        }
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static void RenderFrames()
    {
        // Full CPU frame, including lights, shadows, camera, gamma and frame preparation.
        var objects = Enumerable.Range(0, 64).Select(i =>
            new SdfSphere(new Vector3(i % 8 - 3.5f, i / 8 - 3.5f, 4), 0.4f)).ToArray();
        var scene = new Scene(objects, [new PointLight(new(0, 4, -2), Vector3.One, 32)]);
        var pipe = new RenderPipeline(scene, new Camera { Position = new(0, 0, -6) }) { Mode = RenderMode.Realtime };
        var linear = new RenderPipeline(scene, pipe.Camera) { Mode = pipe.Mode };
        linear.Renderer.Tracer.UseAcceleration = false;
        var a = new Shader(160, 90, linear.RenderPixel);
        var b = new Shader(160, 90, pipe.RenderPixel);
        static double Time(RenderPipeline pipeline, Shader shader, out Vector3[] result)
        {
            long start = Stopwatch.GetTimestamp();
            const int batch = 6;
            result = [];
            for (int i = 0; i < batch; i++)
            {
                using var frame = pipeline.PrepareFrame(SceneChanges.None);
                result = shader.RenderWithGamma();
            }
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds / batch;
        }
        double[] reference = new double[15], accelerated = new double[15];
        for (int j = -6; j < reference.Length; j++)
        {
            var slot = Math.Max(0, j);
            pipe.Camera.Position = new(j * 0.01f, 0, -6);
            Vector3[] first = [];
            if (j % 2 == 0) reference[slot] = Time(linear, a, out first);
            accelerated[slot] = Time(pipe, b, out var second);
            if (j % 2 != 0) reference[slot] = Time(linear, a, out first);
            if (!first.SequenceEqual(second)) throw new InvalidOperationException("Full RGB frame mismatch.");
        }
        Array.Sort(reference);
        Array.Sort(accelerated);
        Console.WriteLine($"Realtime 64 spheres 160x90, median of 15 batches: {reference[7]:F3} vs {accelerated[7]:F3} ms, {reference[7]/accelerated[7]:F2}x, equal RGB.");
    }
}
