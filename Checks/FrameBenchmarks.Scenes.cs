using HybridSdfEngine.Materials;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Light;
using HybridSdfEngine.SDF.Objects;
using System.Numerics;

namespace AstralGates.Checks;

internal static partial class FrameBenchmarks
{
    private sealed record Workload(string Name, int Width, int Height, Func<World> Create);
    private sealed record World(RenderPipeline Pipeline, Func<int, SceneChanges> Update);

    private static readonly Workload Demo = new("demo", 640, 360, () => DemoWorld());
    private static readonly Workload Relay = new("relay", 480, 300, () => RelayWorld());
    private static readonly Workload Mixed = new("mixed64", 160, 90, () => MixedWorld(64));

    // Each variant changes a single parameter relative to the named scene's diagnostic run.
    private static IEnumerable<Workload> Variants()
    {
        yield return Demo with { Name = "demo-fixed", Create = () => DemoWorld(moving: false) };
        yield return Demo with { Name = "demo-simple", Create = () => DemoWorld(simple: true) };
        yield return Demo with { Name = "demo-glass1", Create = () => DemoWorld(secondary: 1) };
        yield return Demo with { Name = "demo-glass0", Create = () => DemoWorld(secondary: 0) };
        yield return Relay with { Name = "relay-no-shadows", Create = () => RelayWorld(false) };
        yield return Relay with { Name = "sphere-numeric", Create = () => NormalWorld(false) };
        yield return Relay with { Name = "sphere-gradient", Create = () => NormalWorld(true) };
        yield return Mixed with { Name = "mixed3", Create = () => MixedWorld(3) };
        yield return Mixed with { Name = "mixed256", Create = () => MixedWorld(256) };
        yield return Mixed with { Name = "mixed64-static", Create = () => MixedWorld(64, movingEvery: 0) };
        yield return Mixed with { Name = "mixed64-moving", Create = () => MixedWorld(64, movingEvery: 1) };
        yield return Mixed with { Name = "mixed64-analytic", Create = () => MixedWorld(64, kind: 0) };
        yield return Mixed with { Name = "mixed64-tori", Create = () => MixedWorld(64, kind: 1) };
        yield return Mixed with { Name = "mixed64-fields", Create = () => MixedWorld(64, kind: 2) };
        yield return Mixed with { Name = "mixed64-lights", Create = () => MixedWorld(64, lamps: 4) };
    }

    private static World DemoWorld(bool moving = true, bool simple = false, int secondary = 2)
    {
        var (demo, pipeline) = CreateScene(new Profile(Demo.Width, Demo.Height));
        if (simple) pipeline.Scene.Objects.OfType<SdfSphere>().Single().Material = StandardMaterials.Gold();
        pipeline.RealtimeRenderer.MaxSecondaryRays = secondary;
        return new(pipeline, frame =>
        {
            Advance(demo, pipeline, frame, moving);
            return SceneChanges.Transform;
        });
    }

    private static World RelayWorld(bool shadows = true)
    {
        var demo = new RelayDemo();
        demo.Pipeline.RealtimeRenderer.ShadowsEnabled = shadows;
        return new(demo.Pipeline, frame =>
        {
            demo.Shape.Time = frame / 60f;
            return SceneChanges.Geometry;
        });
    }

    private static World NormalWorld(bool gradient)
    {
        var sphere = new SdfRelayObject(static p => p.Length() - 1)
        {
            NormalFunction = gradient ? static (p, _) => p : null,
            Material = StandardMaterials.Copper(),
            BoundsHalfSize = Vector3.One
        };
        var scene = new Scene([sphere], [new PointLight(new(2, 4, -2), Vector3.One, 20)]);
        return new(new RenderPipeline(scene, new Camera { Position = new(0, 0, -3) }), frame =>
        {
            sphere.Set(new(0.25f * MathF.Sin(frame / 60f), 0, 0));
            return SceneChanges.Transform;
        });
    }

    private static World MixedWorld(int count, int movingEvery = 4, int? kind = null, int lamps = 1)
    {
        var items = new SdfObject[count];
        var moving = new List<(SdfObject Shape, Vector3 Center)>();
        var material = StandardMaterials.Matte(new(0.45f, 0.6f, 0.78f));
        for (int i = 0; i < items.Length; i++)
        {
            // Fixed spacing and center-out rings keep the first N objects identical as the scene grows.
            Vector3 center = GridPosition(i);
            items[i] = MixedShape(kind ?? i % 3, center);
            items[i].Material = material;
            if (movingEvery > 0 && i % movingEvery == 0) moving.Add((items[i], center));
        }
        var lights = Enumerable.Range(0, lamps).Select(i =>
            new PointLight(new(4 - 3 * i, 5, -6), Vector3.One, 65));
        var scene = new Scene(items, lights, moving.Select(p => p.Shape));
        var camera = new Camera { Position = new(0, 0, -13) };
        return new(new RenderPipeline(scene, camera), frame =>
        {
            foreach (var (shape, center) in moving)
                shape.Set(center + new Vector3(0, 0.15f * MathF.Sin(frame / 30f + center.X), 0));
            camera.SetRotation(frame * 0.001f, 0);
            return moving.Count > 0 ? SceneChanges.Transform : SceneChanges.None;
        });
    }

    private static Vector3 GridPosition(int i)
    {
        int side = (int)Math.Sqrt(i);
        int edge = i - side * side;
        int x = edge < side ? edge : side;
        int y = edge < side ? side : edge - side;
        static int Centered(int k) => (k % 2 == 0 ? -1 : 1) * ((k + 1) / 2);
        return new(Centered(x), Centered(y), i % 5 * 0.35f);
    }

    private static SdfObject MixedShape(int kind, Vector3 center)
    {
        if (kind == 0) return new SdfSphere(center, 0.4f);
        if (kind == 2) return new SdfRelayObject(center, static p => p.Length() - 0.4f)
        {
            BoundsHalfSize = new Vector3(0.4f),
            NormalFunction = static (p, _) => p
        };
        var torus = new SdfTorus(center, 0.29f, 0.11f);
        torus.Rotate(Vector3.UnitX, 1.1f);
        return torus;
    }
}
