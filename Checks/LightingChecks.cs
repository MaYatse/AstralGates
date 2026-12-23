using System.Numerics;
using HybridSdfEngine.Materials;
using HybridSdfEngine.Render;
using HybridSdfEngine.Render.Environment;
using HybridSdfEngine.Textures;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Light;
using HybridSdfEngine.SDF.Objects;

namespace AstralGates.Checks;

internal static class LightingChecks
{
    internal static void Run()
    {
        var plane = new SdfPlane(Vector3.Zero, Vector3.UnitY) { Material = new DiffuseMaterial(Vector3.One) };
        CheckLightRanking(plane);
        CheckProbes(plane);
        CheckTransmission(plane);
        CheckReflectedEnvironment();
        CheckGoldPreview();
        CheckDemo();
        Console.WriteLine("Lighting: ranking, movement, probes, scene replacement and demo frames passed.");
    }

    private static void CheckLightRanking(SdfPlane plane)
    {
        var lights = Enumerable.Range(0, 40)
            .Select(i => new PointLight(new(i * 3, 2, 0), Vector3.One, 0)).ToArray();
        lights[8].Position = new(0, 2, 0);
        lights[8].Intensity = 4;
        var pipeline = new RenderPipeline(new Scene([plane], lights), new Camera());
        var rt = pipeline.RealtimeRenderer;
        Vector3 Ray(int x) => rt.RenderRay(new(x, 1, 0), -Vector3.UnitY);
        using (rt.PrepareFrame())
            if (Vector3.Distance(Ray(0), Vector3.One) > 0.0001f) throw new InvalidOperationException("Lost ninth light.");
        for (int i = 0; i < lights.Length; i++) lights[i].Intensity = 0.2f * (i + 1);
        lights[39].Position = new(0, 1, 1);
        lights[39].Intensity = 400;
        var expected = Enumerable.Range(0, 120).Select(Ray).ToArray();
        using (rt.PrepareFrame(SceneChanges.Lighting))
            if (!expected.SequenceEqual(Enumerable.Range(0, 120).Select(Ray)))
                throw new InvalidOperationException("Light tree differs from full ranking.");
    }

    private static void CheckProbes(SdfPlane plane)
    {
        var pipeline = new RenderPipeline(new Scene([plane]), new Camera());
        var rt = pipeline.RealtimeRenderer;
        var probes = Enumerable.Range(0, 12).Select(i =>
            new ReflectionProbe(new(i, 0, 0), new ConstantEnvironmentLight(new Vector3(i)))).ToArray();
        rt.Probes = new ReflectionProbes(probes);
        if (rt.GetEnvironmentFor(plane, new(7.1f, 0, 0)) != probes[7].Map)
            throw new InvalidOperationException("Nearest probe lookup.");
        rt.SetEnvironmentFor(plane, probes[9].Map);
        if (rt.GetEnvironmentFor(plane, Vector3.Zero) != probes[9].Map) throw new InvalidOperationException("Override.");
        var replacement = new Scene([plane], [new PointLight(new(0, 2, 0), Vector3.One, 4)]);
        pipeline.ReplaceScene(replacement);
        if (rt.Probes != null || rt.GetEnvironmentFor(plane) != rt.EnvironmentLight ||
            pipeline.Renderer.Tracer.Scene != replacement || rt.Tracer != pipeline.Renderer.Tracer)
            throw new InvalidOperationException("Snapshot replacement.");
        rt.BakeProbes([Vector3.UnitY, Vector3.UnitY * 2], [plane], 4, 2);
        if (rt.Probes?.Count != 2) throw new InvalidOperationException("Probe capture.");
    }

    private static void CheckTransmission(SdfPlane plane)
    {
        // The camera misses this sphere but its shadow crosses the path to the lamp.
        var blocker = new SdfSphere(new(1, 1, 0), 0.4f);
        var shadow = new RealtimeRenderer(new Scene([plane, blocker],
            [new PointLight(new(2, 2, 0), Vector3.One, 10)]));
        Vector3 Floor() => shadow.RenderRay(Vector3.UnitY, -Vector3.UnitY);
        using (shadow.PrepareFrame())
            if (Floor() != Vector3.Zero) throw new InvalidOperationException("Missing opaque shadow.");
        blocker.Material = new DielectricMaterial();
        using (shadow.PrepareFrame(SceneChanges.Material))
            if (Floor().X <= 0) throw new InvalidOperationException("Stale transmission after material change.");
        blocker.Material = null;
        if (Floor() != Vector3.Zero) throw new InvalidOperationException("Stale transmission outside the frame.");
    }

    private static void CheckReflectedEnvironment()
    {
        var mirror = new SdfPlane(Vector3.Zero, Vector3.UnitZ)
        {
            Material = new PbrMaterial(Vector3.One)
            {
                Metallic = new ConstantTexture<float>(1),
                Roughness = new ConstantTexture<float>(0)
            }
        };
        var pipeline = new RenderPipeline(new Scene([mirror]), new Camera());
        var renderer = pipeline.Renderer;
        renderer.SetEnvironmentFor(mirror, new ConstantEnvironmentLight(Vector3.UnitX));
        if (renderer.RenderRay(Vector3.UnitZ, -Vector3.UnitZ) != Vector3.UnitX ||
            renderer.RenderRay(Vector3.UnitZ, Vector3.UnitZ) != Vector3.Zero)
            throw new InvalidOperationException("Object lighting leaked into the background or lost a reflection.");
        pipeline.ReplaceScene(new Scene([mirror]));
        if (renderer.RenderRay(Vector3.UnitZ, -Vector3.UnitZ) != Vector3.Zero)
            throw new InvalidOperationException("Object lighting survived a scene replacement.");
    }

    private static void CheckGoldPreview()
    {
        var pipeline = new DemoScene().CreateGoldPreview();
        var renderer = pipeline.RealtimeRenderer;
        var center = renderer.RenderRaySample(pipeline.Camera.Position, pipeline.Camera.Forward);
        if (center.Surface.Object is not SdfSphere { Material: MetalFoilMaterial } ||
            !(center.Color.X > center.Color.Y && center.Color.Y > center.Color.Z && center.Color.Z > 0))
            throw new InvalidOperationException("Missing gold leaf on the demo sphere.");
    }

    private static void CheckDemo()
    {
        var demo = new DemoScene();
        var demoPipeline = demo.CreatePipeline();
        demo.Update(0);
        demo.BakeEnvironment(demoPipeline.RealtimeRenderer, 8, 8);
        var shader = new Shader(80, 45, demoPipeline.ShDr, demoPipeline.ShDrSample);
        foreach (var mode in new[] { RenderMode.Realtime, RenderMode.Bsdf })
        {
            demoPipeline.Mode = mode;
            var frame = shader.RenderWithGamma().ToArray();
            using (demoPipeline.PrepareFrame())
                if (!frame.SequenceEqual(shader.RenderWithGamma()) || frame.Any(v => !float.IsFinite(v.LengthSquared())))
                    throw new InvalidOperationException("Frame mismatch.");
        }
    }
}
