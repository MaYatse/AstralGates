using HybridSdfEngine.Core;
using HybridSdfEngine.Materials;
using HybridSdfEngine.Render;
using HybridSdfEngine.Render.Environment;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Light;
using HybridSdfEngine.SDF.Objects;
using System.Numerics;

namespace AstralGates;

/// <summary>A single animated SDF. All three lobes share one material and one rigid transform.</summary>
internal sealed class RelayDemo : Game
{
    internal SdfRelayObject Shape { get; }

    public RelayDemo() : this(new SdfRelayObject(Vector3.Zero, Distance)
    {
        Material = StandardMaterials.Copper(roughness: 0.29f),
        // Each smooth union can expand the tighter envelope by up to width / 4.
        BoundsHalfSize = new(2.3f, 1.4f, 0.9f)
    }) { }

    private RelayDemo(SdfRelayObject shape) : base(CreatePipeline(shape), targetFps: 30)
    {
        Shape = shape;
        Shape.Rotate(Vector3.UnitX, 0.18f);
        Shape.Rotate(Vector3.UnitZ, -0.17f);
    }

    internal void ShowSteps()
    {
        if (Frames is FrameRenderer renderer)
            renderer.SetProfile(new RenderProfileBuilder().Replace("Trace", new SdfStepsPass()).Build());
    }

    protected override SceneChanges Update(GameTime time)
    {
        Shape.Time = (float)time.TotalSeconds;
        return SceneChanges.Geometry;
    }

    private static float Distance(Vector3 p, float time)
    {
        var (sin, cos) = MathF.SinCos(time);
        Vector3 center = new(1.55f * cos, 0.32f * sin, 0.12f);
        float ring = new Vector2(new Vector2(p.X, p.Y).Length() - 0.84f, p.Z).Length() - 0.25f;
        float first = (p - center).Length() - 0.52f;
        float second = (p + center).Length() - 0.45f;
        return SmoothMin(SmoothMin(ring, first), second);
    }

    private static float SmoothMin(float a, float b)
    {
        const float width = 0.45f;
        float overlap = Math.Max(width - MathF.Abs(a - b), 0);
        return Math.Min(a, b) - overlap * overlap / (4 * width);
    }

    private static RenderPipeline CreatePipeline(SdfRelayObject shape)
    {
        var floor = new SdfPlane(new(0, -1.32f, 0), Vector3.UnitY)
        {
            Material = StandardMaterials.Matte(new(0.045f, 0.068f, 0.12f))
        };
        var scene = new Scene([shape, floor],
        [
            new PointLight(new(-3, 5, -4), new(1, 0.94f, 0.87f), 25),
            new PointLight(new(3, 2, 1), new(0.46f, 0.76f, 1), 12)
        ]);
        var camera = new Camera { Position = new(0, 0.35f, -3.2f) };
        camera.SetRotation(0, -0.12f);
        var pipeline = new RenderPipeline(scene, camera) { Mode = RenderMode.Realtime };
        var renderer = pipeline.RealtimeRenderer;
        renderer.EnvironmentLight = new ConstantEnvironmentLight(new Vector3(0.16f));
        renderer.BackgroundColor = new(0.008f, 0.014f, 0.03f);
        renderer.SetEnvironmentFor(shape, new StudioReflections());
        return pipeline;
    }
}
