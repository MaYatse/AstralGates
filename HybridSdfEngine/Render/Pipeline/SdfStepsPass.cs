using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>Diagnostic replacement for Trace. One central ray per pixel, without lighting or secondary rays.</summary>
public sealed class SdfStepsPass : IRenderPass
{
    public string Name => "SdfSteps";
    public FrameBuffers Inputs => FrameBuffers.None;
    public FrameBuffers Outputs => FrameBuffers.Linear;

    public void Execute(FrameContext frame)
    {
        var pipeline = frame.Pipeline;
        RayRendererBase renderer = pipeline.Mode == RenderMode.Realtime ? pipeline.RealtimeRenderer : pipeline.Renderer;
        var size = new Vector2(frame.Width, frame.Height);
        Tiles.For(frame.Width, frame.Height, (x, y) =>
        {
            var direction = pipeline.GetRayDirection(new Vector2(x, y), size);
            var hit = renderer.Tracer.Trace(pipeline.Camera.Position, direction, renderer.MaxDistance, renderer.MaxSteps);
            frame.Linear[y * frame.Width + x] = hit.StepLimitReached ? new(1, 0, 1) : Color(hit.SdfSteps, renderer.MaxSteps);
        });
    }

    // A logarithmic scale separates short marches while still showing near-limit grazing rays.
    private static Vector3 Color(int steps, int limit)
    {
        if (steps == 0) return Vector3.Zero;
        float t = MathF.Log2(1f + steps) / MathF.Log2(1f + limit);
        return new(Math.Clamp(3 * t - 1, 0, 1), Math.Clamp(1 - MathF.Abs(3 * t - 1.5f), 0, 1),
            Math.Clamp(1 - 2 * t, 0, 1));
    }
}
