using HybridSdfEngine.Materials;
using HybridSdfEngine.Materials.Scattering;
using HybridSdfEngine.Render;
using HybridSdfEngine.Render.Environment;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.Textures;
using System.Numerics;

namespace EngineChecks;

internal static class MaterialPresetChecks
{
    internal static void Run()
    {
        foreach (var preset in Enum.GetValues<MaterialPreset>()) CheckPreset(preset);
        CheckOverrides();
        CheckRelief();
        Console.WriteLine("Standard materials: independent instances, maps, optical properties and both renderers passed.");
    }

    private static void CheckPreset(MaterialPreset preset)
    {
        var material = StandardMaterials.Create(preset);
        var other = StandardMaterials.Create(preset);
        if (ReferenceEquals(material, other)) throw new InvalidOperationException($"Shared instance of {preset}.");
        var sphere = new SdfSphere(Vector3.Zero, 1) { Material = material };
        var points = Enumerable.Range(0, 64)
            .Select(i => Vector3.Normalize(new Vector3(MathF.Cos(i), MathF.Sin(i), i / 16f - 2)))
            .Select(sphere.GetTextureContext).ToArray();
        var expected = points.Select(p => other.Sample(p)).ToArray();
        Parallel.For(0, points.Length, i =>
        {
            var sample = material.Sample(points[i]);
            if (sample != expected[i] || !Valid(sample, points[i]))
                throw new InvalidOperationException($"Invalid or unstable {preset} sample.");
        });
        CheckProperties(preset, material, expected[0]);

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var p in points) _ = material.Sample(p);
        if (GC.GetAllocatedBytesForCurrentThread() != before)
            throw new InvalidOperationException($"Heap allocation while sampling {preset}.");

        var pipeline = new RenderPipeline(new Scene([sphere]), new Camera());
        var environment = new ConstantEnvironmentLight(Vector3.One);
        pipeline.Renderer.SetEnvironmentFor(sphere, environment);
        pipeline.RealtimeRenderer.SetEnvironmentFor(sphere, environment);
        using var frame = pipeline.PrepareFrame();
        foreach (var mode in new[] { RenderMode.Realtime, RenderMode.Bsdf })
        {
            pipeline.Mode = mode;
            var ray = pipeline.ActiveRenderer.RenderRaySample(-3 * Vector3.UnitZ, Vector3.UnitZ);
            if (ray.Surface.Object != sphere || !float.IsFinite(ray.Color.LengthSquared()))
                throw new InvalidOperationException($"Invalid {mode} ray through {preset}.");
        }
    }

    private static bool Valid(MaterialSample sample, in TextureContext point) =>
        sample.Albedo == Vector3.Clamp(sample.Albedo, Vector3.Zero, Vector3.One) &&
        float.IsFinite(sample.Emission.LengthSquared()) && sample.Roughness is >= 0 and <= 1 &&
        sample.Metallic is >= 0 and <= 1 && sample.IndexOfRefraction > 0 &&
        MathF.Abs(sample.ShadingNormal.LengthSquared() - 1) < 1e-5f &&
        Vector3.Dot(sample.ShadingNormal, point.GeometricNormal) > 0;

    private static void CheckProperties(MaterialPreset preset, IMaterial material, MaterialSample sample)
    {
        bool clear = preset is MaterialPreset.Glass or MaterialPreset.FrostedGlass or MaterialPreset.Water or MaterialPreset.Ice;
        bool metal = preset is MaterialPreset.Gold or MaterialPreset.Silver or MaterialPreset.Copper or
            MaterialPreset.Steel or MaterialPreset.Aluminum or MaterialPreset.GoldLeaf or MaterialPreset.Mirror;
        if (material.MayTransmitShadows != clear || sample.Bsdf.Flags.HasFlag(BsdfLobes.Transmission) != clear ||
            sample.Metallic > 0.99f != metal || (sample.Emission != Vector3.Zero) != (preset == MaterialPreset.Emissive))
            throw new InvalidOperationException($"Unexpected optical properties of {preset}.");
    }

    private static void CheckOverrides()
    {
        var p = TextureContext.ForWorld(Vector3.Zero, Vector3.UnitZ);
        var first = StandardMaterials.Copper();
        var second = StandardMaterials.Copper();
        ((ConstantTexture<float>)first.Roughness).Value = 0.95f;
        if (second.Sample(p).Roughness >= 0.9f || first.Sample(p).Roughness < 0.9f)
            throw new InvalidOperationException("Copper presets share a writable texture.");
        if (StandardMaterials.Mirror().Sample(p).Roughness > 0 ||
            StandardMaterials.Water().Sample(p).IndexOfRefraction >= StandardMaterials.Glass().Sample(p).IndexOfRefraction ||
            StandardMaterials.Emissive(Vector3.UnitX, 4).Sample(p).Emission != Vector3.UnitX * 4)
            throw new InvalidOperationException("Unexpected material settings.");
    }

    private static void CheckRelief()
    {
        var p = TextureContext.ForWorld(new Vector3(0.5f), Vector3.UnitZ) with { UV = new(0.5f, 0.5f) };
        foreach (var space in Enum.GetValues<TextureSpace>())
        {
            var relief = new BumpTexture(new GradientTexture(space: space), 0.25f);
            var material = StandardMaterials.Plastic();
            material.NormalMap = relief;
            Vector3 axis = space == TextureSpace.UV ? p.Tangent : Vector3.UnitX;
            Vector3 expected = Vector3.Normalize(Vector3.UnitZ - 0.25f * axis);
            if (Vector3.Distance(material.Sample(p).ShadingNormal, expected) > 1e-5f)
                throw new InvalidOperationException($"Incorrect tangent direction for {space} relief.");
        }
    }
}
