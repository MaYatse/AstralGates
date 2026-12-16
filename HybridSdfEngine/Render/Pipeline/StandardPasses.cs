using System.Numerics;

namespace HybridSdfEngine.Render;

public sealed class TracePass : IRenderPass
{
    public string Name => "Trace";
    public FrameBuffers Inputs => FrameBuffers.None;
    public FrameBuffers Outputs => FrameBuffers.Linear | FrameBuffers.Surface | FrameBuffers.DiffuseAmbient;

    public void Execute(FrameContext frame)
    {
        var settings = frame.Settings;
        int limit = settings.AdaptiveSsaa ? (int)(frame.Linear.LongLength * settings.Budget.AdaptivePercent / 100) : 0;
        frame.Shader.RenderLinear(Math.Max(1, settings.Ssaa), settings.Progressive, limit,
            frame.CaptureGuides ? frame : null);
    }
}

public sealed class GammaPass : IRenderPass
{
    public string Name => "Gamma";
    public FrameBuffers Inputs => FrameBuffers.Linear;
    public FrameBuffers Outputs => FrameBuffers.Display;
    public void Execute(FrameContext frame) => Tiles.For(frame.Width, frame.Height, (x, y) =>
    {
        int i = y * frame.Width + x;
        frame.Display[i] = Shader.GammaCorrection(frame.Linear[i]);
    });
}

public sealed class DepthPass : IRenderPass
{
    private readonly float _far;
    public DepthPass(float far = 25)
    {
        if (!float.IsFinite(far) || far <= 0) throw new ArgumentOutOfRangeException(nameof(far));
        _far = far;
    }

    public string Name => "Depth";
    public FrameBuffers Inputs => FrameBuffers.Surface;
    public FrameBuffers Outputs => FrameBuffers.Linear;
    public void Execute(FrameContext frame) => Tiles.For(frame.Width, frame.Height, (x, y) =>
    {
        int i = y * frame.Width + x;
        var hit = frame.Surface[i];
        frame.Linear[i] = hit.Object == null ? Vector3.Zero : new Vector3(Math.Clamp(1 - hit.Depth / _far, 0, 1));
    });
}
