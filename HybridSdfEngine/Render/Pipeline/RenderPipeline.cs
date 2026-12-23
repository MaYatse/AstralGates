using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Tracing;
using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>Connects a camera and scene to the available ray renderers.</summary>
public class RenderPipeline
{
    public Scene Scene => Renderer.Tracer.Scene;
    public BsdfRenderer Renderer { get; }
    public RealtimeRenderer RealtimeRenderer { get; }
    public RenderMode Mode { get; set; } = RenderMode.Bsdf;
    private Func<SceneTracer, IRayRenderer>? _factory;
    private IRayRenderer? _custom;
    public IRayRenderer ActiveRenderer => _custom ?? (Mode == RenderMode.Realtime ? RealtimeRenderer : Renderer);
    public Camera Camera { get; }

    public RenderPipeline(Scene scene, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Camera = camera ?? throw new ArgumentNullException(nameof(camera));
        Renderer = new BsdfRenderer(scene);
        RealtimeRenderer = new RealtimeRenderer(Renderer.Tracer);
    }

    public IDisposable PrepareFrame(SceneChanges changes = SceneChanges.All)
        => Renderer.Tracer.PrepareFrame(changes);

    internal void SetFactory(Func<SceneTracer, IRayRenderer>? factory)
    {
        if (Renderer.Tracer.InFrame) throw new InvalidOperationException("Cannot replace the renderer during a frame.");
        if (ReferenceEquals(_factory, factory)) return;
        _custom = CreateRenderer(factory, Renderer.Tracer);
        _factory = factory;
    }

    private static IRayRenderer? CreateRenderer(Func<SceneTracer, IRayRenderer>? factory, SceneTracer tracer) =>
        factory == null ? null : factory(tracer) ?? throw new InvalidOperationException("Renderer factory returned null.");

    public void ReplaceScene(Scene scene)
    {
        if (Renderer.Tracer.InFrame) throw new InvalidOperationException("Cannot replace a scene during a frame.");
        var tracer = new SceneTracer(scene)
        {
            UseAcceleration = Renderer.Tracer.UseAcceleration
        };
        _custom = CreateRenderer(_factory, tracer);
        Renderer.BindTracer(tracer);
        RealtimeRenderer.BindTracer(tracer);
    }

    public Vector3 RenderPixel(Vector2 pixel, Vector2 resolution)
        => ActiveRenderer.RenderRay(Camera.Position, GetRayDirection(pixel, resolution));

    public RaySample RenderSample(Vector2 pixel, Vector2 resolution)
        => ActiveRenderer.RenderRaySample(Camera.Position, GetRayDirection(pixel, resolution));

    // Retain existing shader delegates for callers using the original API.
    public Vector3 ShDr(Vector2 fragCord, Vector2 resolution) => RenderPixel(fragCord, resolution);
    public RaySample ShDrSample(Vector2 fragCord, Vector2 resolution) => RenderSample(fragCord, resolution);

    internal Vector3 GetRayDirection(Vector2 pixel, Vector2 resolution)
    {
        var uv = (pixel + new Vector2(0.5f) - resolution * 0.5f) / resolution.Y;
        uv.Y = -uv.Y;

        return Camera.GetRayDirection(uv);
    }
}
