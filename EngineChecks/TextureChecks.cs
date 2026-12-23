using HybridSdfEngine.Materials;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.Textures;
using System.Numerics;

namespace EngineChecks;

internal static class TextureChecks
{
    internal static void Run()
    {
        CheckSampling();
        CheckCoordinates();
        CheckVoronoi();
        CheckMaterials();
        CheckFoil();
        CheckValidation();
        Console.WriteLine("Procedural textures: sampling, coordinates, cells, compositing and both ray renderers passed.");
    }

    private static TextureContext At(float x, float y = 0, float z = 0) =>
        TextureContext.ForWorld(new(x, y, z), Vector3.UnitZ) with { UV = new(x, y) };

    private static void CheckSampling()
    {
        ProceduralTexture[] textures =
        [
            new NoiseTexture(), new NoiseTexture(turbulence: true), new WhiteNoiseTexture(),
            new MusgraveTexture(), new GaborTexture(), new MagicTexture(), new VoronoiTexture(),
            new VoronoiTexture(feature: VoronoiFeature.Cell), new VoronoiTexture(feature: VoronoiFeature.F2MinusF1),
            new GradientTexture(), new WaveTexture(pattern: WavePattern.Spheres, distortion: 1),
            new BrickTexture(), new WoodTexture(), new MarbleTexture()
        ];
        var points = Enumerable.Range(0, 192).Select(i => At(i * 0.051f - 4, i * -0.083f, i * 0.031f)).ToArray();
        foreach (var texture in textures)
        {
            ITexture<float> mask = texture;
            var expected = points.Select(p => (Color: texture.Sample(p), Factor: texture.SampleFactor(p))).ToArray();
            if (expected.All(s => s.Color == expected[0].Color) || expected.All(s => MathF.Abs(s.Factor - expected[0].Factor) < 1e-6f))
                throw new InvalidOperationException($"Constant output from {texture.GetType().Name}.");
            Parallel.For(0, points.Length, i =>
            {
                var (color, factor) = expected[i];
                // A shared generator should produce identical bits regardless of scheduling.
                int actualBits = BitConverter.SingleToInt32Bits(mask.Sample(points[i]));
                if (!InRange(color.X) || !InRange(color.Y) || !InRange(color.Z) || !InRange(factor) ||
                    texture.Sample(points[i]) != color || actualBits != BitConverter.SingleToInt32Bits(factor))
                    throw new InvalidOperationException($"Invalid or unstable sample from {texture.GetType().Name}.");
            });

            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var point in points)
            {
                _ = texture.Sample(point);
                _ = mask.Sample(point);
            }
            if (GC.GetAllocatedBytesForCurrentThread() != before)
                throw new InvalidOperationException($"Heap allocation while sampling {texture.GetType().Name}.");
        }
    }

    private static bool InRange(float value) => value is >= 0 and <= 1;

    private static void CheckCoordinates()
    {
        var p = At(0.75f) with { LocalPosition = new(0.5f, 0, 0), UV = new(0.25f, 0) };
        Equal(0.25f, new GradientTexture().SampleFactor(p));
        Equal(0.5f, new GradientTexture(space: TextureSpace.Local).SampleFactor(p));
        Equal(0.75f, new GradientTexture(space: TextureSpace.World).SampleFactor(p));
        Equal(0.75f, new GradientTexture(scale: 2) { Offset = new(0.125f, 0, 0) }.SampleFactor(p));
        Equal(0.75f, new GradientTexture(repeat: true).SampleFactor(At(-0.25f)));
        Equal(0.75f, new WaveTexture(1, profile: WaveProfile.Saw).SampleFactor(At(-0.25f)));
        Equal(0.5f, new WaveTexture(1, WavePattern.BandsZ, WaveProfile.Triangle).SampleFactor(At(0, 0, 0.25f)));

        var bricks = new BrickTexture(1);
        Equal(0, bricks.SampleFactor(At(0, 0.25f)));
        Equal(0, bricks.SampleFactor(At(0.25f, 0.5f)));
        Equal(1, bricks.SampleFactor(At(0, -0.25f)));
        Equal(0, bricks.SampleFactor(At(-0.5f, -0.25f)));

        var white = new WhiteNoiseTexture(1);
        if (white.Sample(At(-0.9f)) != white.Sample(At(-0.1f)) || white.Sample(At(-0.1f)) == white.Sample(At(0)))
            throw new InvalidOperationException("White noise must use floor for negative cells.");
        var noise = new NoiseTexture(1, seed: 11);
        var probe = At(-1.125f, 0.33f, -0.1f);
        if (noise.Sample(probe) != new NoiseTexture(1, seed: 11).Sample(probe) ||
            noise.Sample(probe) == new NoiseTexture(1, seed: 12).Sample(probe))
            throw new InvalidOperationException("Inconsistent noise seed.");
        if (MathF.Abs(noise.SampleFactor(At(-1.00001f, 0.3f)) - noise.SampleFactor(At(-0.99999f, 0.3f))) > 0.001f)
            throw new InvalidOperationException("Gradient noise discontinuity at a negative cell boundary.");
    }

    private static void CheckVoronoi()
    {
        static VoronoiTexture Grid(VoronoiFeature feature) => new(1, feature, jitter: 0, space: TextureSpace.UV);
        var center = At(-0.5f, 0.5f);
        var edge = At(0, 0.5f);
        Equal(0, Grid(VoronoiFeature.F1).SampleFactor(center));
        Equal(1, Grid(VoronoiFeature.F2).SampleFactor(center));
        Equal(0.5f, Grid(VoronoiFeature.F1).SampleFactor(edge));
        Equal(0.5f, Grid(VoronoiFeature.F2).SampleFactor(edge));
        Equal(0, Grid(VoronoiFeature.F2MinusF1).SampleFactor(edge));
        Equal(0.5f, new VoronoiTexture(1, jitter: 0).SampleFactor(center));
        var cells = Grid(VoronoiFeature.Cell);
        if (cells.Sample(center) != cells.Sample(At(-0.01f, 0.99f)) || cells.Sample(center) == cells.Sample(At(0.01f, 0.5f)))
            throw new InvalidOperationException("Unexpected Voronoi cell colors.");

        CompareVoronoiSearch(TextureSpace.UV);
        CompareVoronoiSearch(TextureSpace.Local);
    }

    private static void CompareVoronoiSearch(TextureSpace space)
    {
        // White noise exposes the same site offsets. Compare the pruned search with all nearby sites.
        const int seed = 193;
        var offsets = new WhiteNoiseTexture(1, seed, space);
        var gap = new VoronoiTexture(1, VoronoiFeature.F2MinusF1, seed: seed, space: space);
        int depth = space == TextureSpace.UV ? 0 : 3;
        var sites = (from z in Enumerable.Range(-depth, 2 * depth + 1)
                     from y in Enumerable.Range(-3, 7)
                     from x in Enumerable.Range(-3, 7)
                     let cell = At(x, y, z)
                     let offset = offsets.Sample(cell)
                     select cell.Position(space) + (depth == 0 ? offset with { Z = 0 } : offset)).ToArray();
        for (int i = 0; i < 128; i++)
        {
            var p = At(MathF.Sin(i * 0.3f), MathF.Cos(i * 0.7f), MathF.Sin(i * 1.1f));
            var position = p.Position(space);
            var nearest = sites.Select(site => Vector3.Distance(position, site)).Order().Take(2).ToArray();
            Equal(Math.Min(1, nearest[1] - nearest[0]), gap.SampleFactor(p));
        }
    }

    private static void CheckMaterials()
    {
        var gradient = new GradientTexture();
        (float, Vector3)[] stops = [(0, Vector3.UnitX), (0.5f, Vector3.UnitY), (1, Vector3.UnitZ)];
        var ramp = new ColorRampTexture(gradient, stops);
        stops[0] = (0, Vector3.Zero);
        var mix = new MixTexture(ramp, new ConstantTexture<Vector3>(Vector3.One), gradient);
        var material = new PbrMaterial(mix) { Roughness = gradient, Metallic = new BrickTexture(1) };
        var sample = material.Sample(At(0.25f, 0.25f));
        Equal(0.25f, sample.Roughness);
        Equal(1, sample.Metallic);
        if (sample.Albedo != new Vector3(0.625f, 0.625f, 0.25f) ||
            mix.Sample(At(0)) != Vector3.UnitX || mix.Sample(At(1)) != Vector3.One)
            throw new InvalidOperationException("Unexpected ramp or masked material color.");

        var magic = new MagicTexture(space: TextureSpace.UV);
        var plane = new SdfPlane(Vector3.Zero, Vector3.UnitZ)
        {
            Material = new DiffuseMaterial(Vector3.Zero) { Emission = magic }
        };
        var pipeline = new RenderPipeline(new Scene([plane]), new Camera());
        Vector3 point = new(0.15f, 0.3f, 0);
        Vector3 expected = magic.Sample(plane.GetTextureContext(point));
        Vector3 origin = point + Vector3.UnitZ;
        if (Vector3.Distance(expected, pipeline.Renderer.RenderRay(origin, -Vector3.UnitZ)) > 1e-5f ||
            Vector3.Distance(expected, pipeline.RealtimeRenderer.RenderRay(origin, -Vector3.UnitZ)) > 1e-5f)
            throw new InvalidOperationException("Procedural emission changed during ray tracing.");
    }

    private static void CheckFoil()
    {
        var material = new MetalFoilMaterial(new(1, 0.51f, 0.085f), seed: 37);
        var sphere = new SdfSphere(Vector3.Zero, 1) { Material = material };
        var first = material.Sample(sphere.GetTextureContext(-Vector3.UnitZ));
        var samples = Enumerable.Range(0, 100).Select(i =>
        {
            var point = Vector3.Normalize(new Vector3(i / 100f, 0.3f, -1));
            var sample = material.Sample(sphere.GetTextureContext(point));
            Equal(1, sample.Metallic);
            Equal(1, sample.ShadingNormal.Length());
            if (!InRange(sample.Roughness) || Vector3.Dot(point, sample.ShadingNormal) <= 0 ||
                sample.Emission != Vector3.Zero)
                throw new InvalidOperationException("Invalid foil shading.");
            return sample;
        }).ToArray();
        if (samples.All(s => s.Albedo == first.Albedo) ||
            samples.All(s => MathF.Abs(s.Roughness - first.Roughness) < 0.01f) ||
            Vector3.Distance(first.ShadingNormal, -Vector3.UnitZ) < 0.001f)
            throw new InvalidOperationException("The foil lost a procedural channel.");

        // A half turn around Z leaves this surface point in place but rotates its relief.
        sphere.Rotate(Vector3.UnitZ, MathF.PI);
        sphere.Move(Vector3.UnitY);
        var moved = sphere.GetTextureContext(Vector3.UnitY - Vector3.UnitZ);
        var result = material.Sample(moved with { UV = new(0.9f, 0.2f) });
        Equal(first.Roughness, result.Roughness);
        Equal(0, Vector3.Distance(first.Albedo, result.Albedo));
        Equal(0, Vector3.Distance(new(-first.ShadingNormal.X, -first.ShadingNormal.Y, first.ShadingNormal.Z),
            result.ShadingNormal));
    }

    private static void CheckValidation()
    {
        Reject(() => new MetalFoilMaterial(Vector3.One, scale: float.NaN));
        Reject(() => new GradientTexture(scale: 0));
        Reject(() => new WaveTexture { Offset = new(float.NaN) });
        Reject(() => new NoiseTexture(octaves: 0));
        Reject(() => new MusgraveTexture(persistence: 1.1f));
        Reject(() => new MagicTexture(depth: -1));
        Reject(() => new VoronoiTexture(jitter: float.NaN));
        Reject(() => new GaborTexture(frequency: float.PositiveInfinity));
        Reject(() => new BrickTexture(mortarWidth: 0.5f));
        Reject(() => new ColorRampTexture(new NoiseTexture(), (0f, Vector3.Zero), (0f, Vector3.One)));
    }

    private static void Reject(Action create)
    {
        try { create(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Accepted an invalid texture parameter.");
    }

    private static void Equal(float expected, float actual)
    {
        if (!(MathF.Abs(actual - expected) <= 1e-5f)) throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
