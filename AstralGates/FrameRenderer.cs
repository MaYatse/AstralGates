using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using System.Diagnostics;
using System.Numerics;

namespace AstralGates;

/// <summary>One owner for frame boundaries, history invalidation and quality settings.</summary>
internal sealed class FrameRenderer(RenderPipeline pipeline)
{
    private readonly record struct View(Scene Scene, Vector3 Position, float Yaw, float Pitch,
        int Width, int Height, int Scale, int Samples, int AdaptivePercent, RenderMode Mode, bool Filter, bool Progressive, uint Seed);

    private View? _previous;
    public Shader Shader { get; } = new(1, 1, pipeline.RenderPixel, pipeline.RenderSample);
    public double PreparationMs { get; private set; }
    public double RenderMs { get; private set; }

    public Vector3[]? Render(RenderSettings settings, int width, int height, SceneChanges changes)
    {
        var camera = pipeline.Camera;
        var view = new View(pipeline.Scene, camera.Position, camera.Yaw, camera.Pitch, width, height,
            settings.ScalePercent, Math.Max(1, settings.Ssaa), settings.AdaptiveSsaa ? settings.Budget.AdaptivePercent : 0,
            settings.Mode, settings.DenoisingEnabled,
            settings.Progressive, pipeline.Renderer.Seed);
        bool dirty = changes != SceneChanges.None || view != _previous;
        if (!dirty && (!view.Progressive || Shader.Converged)) return null;

        long start = Stopwatch.GetTimestamp();
        pipeline.Mode = view.Mode;
        Shader.SetResolution(settings.Scale(width), settings.Scale(height));
        Shader.SpatialDenoisingEnabled = view.Filter;
        if (dirty) Shader.ResetHistory();

        using var frame = pipeline.PrepareFrame(changes);
        long ready = Stopwatch.GetTimestamp();
        PreparationMs = Stopwatch.GetElapsedTime(start, ready).TotalMilliseconds;
        try
        {
            if (view.Progressive)
                pipeline.Renderer.Seed = unchecked(view.Seed + (uint)Shader.AccumulatedFrames * 0x9E3779B9u);
            var pixels = RenderPixels(view);
            RenderMs = Stopwatch.GetElapsedTime(ready).TotalMilliseconds;
            _previous = view;
            return pixels;
        }
        finally { pipeline.Renderer.Seed = view.Seed; }
    }

    private Vector3[] RenderPixels(View view)
    {
        if (view.Progressive) return Shader.RenderProgressive(view.Samples);
        if (view.AdaptivePercent > 0)
        {
            int limit = (int)((long)Shader.ResolutionX * Shader.ResolutionY * view.AdaptivePercent / 100);
            return Shader.RenderWithGammaAdaptive(limit);
        }
        return view.Samples switch
        {
            2 => Shader.RenderWithGammaSsaa2(),
            4 => Shader.RenderWithGammaSsaa4(),
            _ => Shader.RenderWithGamma()
        };
    }
}
