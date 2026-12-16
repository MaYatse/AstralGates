using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>Short screen-space obscurance kernel. A half-size tap represents a 2x2 block.</summary>
public sealed class OcclusionPass(PassScale scale = PassScale.Half) : IRenderPass
{
    private static readonly (int X, int Y)[] Offsets =
        [(2, 0), (0, 2), (-2, 0), (0, -2), (3, 3), (-3, 3), (-3, -3), (3, -3),
         (5, 1), (-1, 5), (-5, -1), (1, -5), (2, 5), (-5, 2), (-2, -5), (5, -2)];

    private Vector3[] _positions = [];
    public long ScratchBytes => _positions.LongLength * 12;
    public string Name => "Occlusion";
    public FrameBuffers Inputs => FrameBuffers.Surface;
    public FrameBuffers Outputs => FrameBuffers.Occlusion;
    public PassScale Scale => scale;
    public int QualityLevels => 3;

    public void Execute(FrameContext frame)
    {
        if (_positions.Length != frame.Surface.Length) _positions = new Vector3[frame.Surface.Length];
        Tiles.For(frame.Width, frame.Height, (x, y) =>
        {
            int i = y * frame.Width + x;
            if (frame.Surface[i].Object != null) _positions[i] = frame.PositionAt(x, y);
        });
        int step = (int)Scale;
        int taps = 4 << frame.Quality;
        Tiles.For(frame.PassWidth, frame.PassHeight, (x, y) =>
        {
            frame.Occlusion[y * frame.PassWidth + x] = Estimate(frame, x * step, y * step, taps);
        });
    }

    private float Estimate(FrameContext frame, int x, int y, int taps)
    {
        ref readonly var center = ref frame.Surface[y * frame.Width + x];
        if (center.Object == null) return 0;
        const float radius = 1.5f;
        Vector3 position = _positions[y * frame.Width + x];
        int step = Math.Clamp((int)(0.18f * frame.Height / Math.Max(0.01f, center.Depth)), 1, 16);
        float sum = 0;
        for (int i = 0; i < taps; i++)
        {
            var (dx, dy) = Offsets[i];
            int u = x + dx * step, v = y + dy * step;
            if ((uint)u >= frame.Width || (uint)v >= frame.Height) continue;
            ref readonly var other = ref frame.Surface[v * frame.Width + u];
            if (other.Object == null) continue;
            Vector3 delta = _positions[v * frame.Width + u] - position;
            float d2 = delta.LengthSquared();
            if (d2 < 1e-8f || d2 >= radius * radius) continue;
            float horizon = Vector3.Dot(center.Normal, delta) / MathF.Sqrt(d2);
            sum += Math.Max(0, horizon - 0.04f) * (1 - d2 / (radius * radius));
        }
        return sum / taps;
    }
}

/// <summary>Reconstruct occlusion with full-resolution guides and attenuate only diffuse ambient light.</summary>
public sealed class AmbientCompositePass : IRenderPass
{
    public string Name => "AmbientComposite";
    public FrameBuffers Inputs => FrameBuffers.Linear | FrameBuffers.DiffuseAmbient | FrameBuffers.Surface | FrameBuffers.Occlusion;
    public FrameBuffers Outputs => FrameBuffers.Linear;

    public void Execute(FrameContext frame) => Tiles.For(frame.Width, frame.Height, (x, y) =>
    {
        int i = y * frame.Width + x;
        Vector3 ambient = frame.DiffuseAmbient[i];
        if (ambient == Vector3.Zero) return;
        float occlusion = frame.OcclusionWidth == frame.Width && frame.OcclusionHeight == frame.Height
            ? frame.Occlusion[i] : Reconstruct(frame, x, y);
        frame.Linear[i] = Vector3.Max(Vector3.Zero, frame.Linear[i] - ambient * occlusion);
    });

    private static float Reconstruct(FrameContext frame, int x, int y)
    {
        ref readonly var center = ref frame.Surface[y * frame.Width + x];
        float sum = 0, weights = 0;
        for (int v = y / 2; v <= (y + 1) / 2 && v < frame.OcclusionHeight; v++)
        {
            for (int u = x / 2; u <= (x + 1) / 2 && u < frame.OcclusionWidth; u++)
            {
                ref readonly var guide = ref frame.Surface[(v * frame.Width + u) * 2];
                if (!ReferenceEquals(center.Object, guide.Object)) continue;
                float normal = Math.Max(0, Vector3.Dot(center.Normal, guide.Normal));
                float dz = (center.Depth - guide.Depth) / Math.Max(0.001f, center.Depth * 0.02f);
                float weight = normal * normal * normal * normal / (1 + dz * dz);
                weights += weight;
                sum += frame.Occlusion[v * frame.OcclusionWidth + u] * weight;
            }
        }
        return weights > 0 ? sum / weights : 0;
    }
}
