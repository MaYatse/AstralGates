using System.Numerics;
using System.Runtime.CompilerServices;

namespace HybridSdfEngine.Render;

/// <summary>Buffers belong to one renderer. Consume them synchronously inside Execute.</summary>
public sealed class FrameContext
{
    private Vector3[] _work = [];
    internal RenderPipeline Pipeline { get; }

    internal FrameContext(RenderPipeline pipeline) => Pipeline = pipeline;

    /// <summary>Camera-relative hit point. Depth stores the distance along a unit primary ray.</summary>
    public Vector3 PositionAt(int x, int y)
    {
        float u = (x + 0.5f - Width * 0.5f) / Height;
        float v = (Height * 0.5f - y - 0.5f) / Height;
        return Pipeline.Camera.GetRayDirection(new Vector2(u, v)) * Surface[y * Width + x].Depth;
    }
    private readonly Dictionary<string, Vector3[]> _histories = new();
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int PassWidth { get; private set; }
    public int PassHeight { get; private set; }
    public int Quality { get; private set; }
    public Vector3[] History { get; private set; } = [];
    public bool HistoryValid { get; private set; }
    public Vector3[] Linear { get; private set; } = [];
    public Vector3[] Display { get; private set; } = [];
    public Vector3[] DiffuseAmbient { get; private set; } = [];
    public SurfaceGuide[] Surface { get; private set; } = [];
    public float[] Occlusion { get; private set; } = [];
    public int OcclusionWidth { get; private set; }
    public int OcclusionHeight { get; private set; }
    internal Shader Shader { get; private set; } = null!;
    internal RenderSettings Settings { get; private set; } = null!;
    internal bool CaptureGuides => Surface.Length > 0 || DiffuseAmbient.Length > 0;

    private static T[] Size<T>(T[] data, int length) => data.Length == length ? data : new T[length];

    internal void Begin(Shader shader, RenderSettings settings, RenderProfile profile)
    {
        Shader = shader;
        Settings = settings;
        Width = shader.ResolutionX;
        Height = shader.ResolutionY;
        Linear = shader.Buffer;
        int n = Linear.Length;
        Display = Size(Display, n);
        Surface = profile.Required.HasFlag(FrameBuffers.Surface) ? Size(Surface, n) : [];
        DiffuseAmbient = profile.Required.HasFlag(FrameBuffers.DiffuseAmbient) ? Size(DiffuseAmbient, n) : [];
        if (!profile.WritesLinear) _work = [];
        if (!profile.Required.HasFlag(FrameBuffers.Occlusion)) Occlusion = [];
    }

    internal void CopyLinear()
    {
        _work = Size(_work, Linear.Length);
        Linear.CopyTo(_work, 0);
        Linear = _work;
    }

    internal void BeginPass(IRenderPass pass, HistoryChanges reset, int quality)
    {
        int divisor = (int)pass.Scale;
        PassWidth = (Width - 1) / divisor + 1;
        PassHeight = (Height - 1) / divisor + 1;
        Quality = quality;
        if (pass.Outputs.HasFlag(FrameBuffers.Occlusion))
        {
            OcclusionWidth = PassWidth;
            OcclusionHeight = PassHeight;
            Occlusion = Size(Occlusion, PassWidth * PassHeight);
        }
        History = [];
        HistoryValid = false;
        if (pass.ResetHistoryOn == HistoryChanges.None) return;
        int count = PassWidth * PassHeight;
        if (!_histories.TryGetValue(pass.Name, out var buffer) || buffer.Length != count)
            _histories[pass.Name] = buffer = new Vector3[count];
        else if ((reset & pass.ResetHistoryOn) != 0) Array.Clear(buffer);
        else HistoryValid = true;
        History = buffer;
    }

    internal void ResetHistories() => _histories.Clear();

    internal long Bytes(IRenderPass pass)
    {
        FrameBuffers outputs = pass.Outputs;
        long bytes = pass.ScratchBytes + History.LongLength * Unsafe.SizeOf<Vector3>();
        if (pass is TracePass) bytes += Shader.ScratchBytes;
        if (outputs.HasFlag(FrameBuffers.Linear)) bytes += Linear.LongLength * Unsafe.SizeOf<Vector3>();
        if (outputs.HasFlag(FrameBuffers.Display)) bytes += Display.LongLength * Unsafe.SizeOf<Vector3>();
        if (outputs.HasFlag(FrameBuffers.Surface)) bytes += Surface.LongLength * Unsafe.SizeOf<SurfaceGuide>();
        if (outputs.HasFlag(FrameBuffers.DiffuseAmbient)) bytes += DiffuseAmbient.LongLength * Unsafe.SizeOf<Vector3>();
        if (outputs.HasFlag(FrameBuffers.Occlusion)) bytes += Occlusion.LongLength * sizeof(float);
        return bytes;
    }

    internal void Capture(int index, SurfaceGuide guide, Vector3 ambient)
    {
        if (Surface.Length > 0) Surface[index] = guide;
        if (DiffuseAmbient.Length > 0) DiffuseAmbient[index] = ambient;
    }

    internal Vector3 Sample(Func<Vector2, Vector2, RaySample> sample, Vector2 resolution, int x, int y, int count)
    {
        var first = sample(Shader.SamplePosition(x, y, count, 0), resolution);
        Vector3 color = first.Color, ambient = first.DiffuseAmbient;
        for (int i = 1; i < count; i++)
        {
            var next = sample(Shader.SamplePosition(x, y, count, i), resolution);
            color += next.Color;
            ambient += next.DiffuseAmbient;
        }
        Capture(y * Width + x, first.Surface, ambient / count);
        return color / count;
    }
}
