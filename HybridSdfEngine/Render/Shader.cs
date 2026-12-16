using System.Numerics;

namespace HybridSdfEngine.Render;

public class Shader(
    int resolutionX,
    int resolutionY,
    Func<Vector2, Vector2, Vector3> attachedShader,
    Func<Vector2, Vector2, RaySample>? sampleShader = null)
{
    private const float BaseGamma = 1f / 2.2f;
    private Vector3[] _buffer = new Vector3[PixelCount(resolutionX, resolutionY)];
    private Vector3[]? _spare;
    private Vector2 _resolution = new(resolutionX, resolutionY);
    private readonly DenoisedFrameRenderer _denoisedRenderer = new();
    private TemporalAccumulator? _history;
    private int _lastSamples;
    private AdaptiveSampler? _adaptive;
    public AdaptiveMetrics LastAdaptive { get; private set; }

    public int ResolutionX => resolutionX;
    public int ResolutionY => resolutionY;
    public bool SpatialDenoisingEnabled
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (!value) _denoisedRenderer.Reset();
            ResetHistory();
        }
    }
    public int AccumulatedFrames => _history?.Pass ?? 0;
    public bool Converged => _history?.Complete == true;

    private static int PixelCount(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return checked(width * height);
    }

    public void SetResolution(int x, int y)
    {
        if (x == resolutionX && y == resolutionY) return;
        int count = PixelCount(x, y);
        // Keep only the previous exact-size output for alternating quality levels.
        if (count != _buffer.Length)
        {
            var next = _spare?.Length == count ? _spare : new Vector3[count];
            _spare = _buffer;
            _buffer = next;
        }
        _adaptive = null;
        resolutionX = x;
        resolutionY = y;
        _resolution = new(x, y);
        _denoisedRenderer.Reset();
        ResetHistory();
    }

    public void ResetHistory() => _history?.Reset();

    public Vector3[] SimpleRender() => Render(1, false, false);
    public Vector3[] RenderWithGamma() => Render(1, true, false);
    public Vector3[] RenderWithGammaSsaa4() => Render(4, true, false);
    public Vector3[] RenderWithGammaSsaa2() => Render(2, true, false);

    /// <summary>Standalone spatial AA for real-time frames. Each refined pixel costs four extra rays.</summary>
    public Vector3[] RenderWithGammaAdaptive(int maxRefinedPixels) => Adaptive(maxRefinedPixels, true, null);

    internal Vector3[] Buffer => _buffer;
    internal long ScratchBytes => (_adaptive?.Bytes ?? 0) + (_history?.Bytes ?? 0) + _denoisedRenderer.Bytes;

    internal void RenderLinear(int samples, bool progressive, int limit, FrameContext? targets)
    {
        if (limit > 0) Adaptive(limit, false, targets);
        else Render(samples, false, progressive, targets);
    }

    private Vector3[] Adaptive(int maxRefinedPixels, bool gamma, FrameContext? targets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRefinedPixels);
        if (SpatialDenoisingEnabled || sampleShader is null)
            throw new InvalidOperationException("Adaptive AA requires surface samples and no spatial denoising.");
        ResetHistory();
        if (maxRefinedPixels == 0) return RenderWithGamma();
        _adaptive ??= new AdaptiveSampler();
        LastAdaptive = _adaptive.Render(_buffer, (resolutionX, resolutionY), maxRefinedPixels, sampleShader, attachedShader, gamma, targets);
        return _buffer;
    }

    /// <summary>One linear accumulation pass followed by display gamma. Vary the path seed
    /// between passes and reset history whenever the scene, camera or integrator changes.</summary>
    public Vector3[] RenderProgressive(int samples = 1) => Render(samples, true, true);

    private Vector3[] Render(int samples, bool gamma, bool progressive, FrameContext? targets = null)
    {
        if (samples is not (1 or 2 or 4)) throw new ArgumentOutOfRangeException(nameof(samples));
        _adaptive = null;
        LastAdaptive = default;
        if (!progressive || samples != _lastSamples)
            ResetHistory();
        _lastSamples = samples;
        var history = progressive ? _history ??= new TemporalAccumulator() : null;
        if (history?.Complete == true) return _buffer;
        if (SpatialDenoisingEnabled && sampleShader is null)
            throw new InvalidOperationException("Spatial denoising requires a shader that returns RaySample data.");
        history?.Begin(_buffer.Length);
        if (SpatialDenoisingEnabled)
        {
            _denoisedRenderer.Render(_buffer, (resolutionX, resolutionY), sampleShader!, samples, gamma, history, targets);
        }
        else
        {
            RenderPixels(samples, gamma, history, targets);
        }
        history?.Finish(_buffer.Length);
        return _buffer;
    }

    private void RenderPixels(int samples, bool gamma, TemporalAccumulator? history, FrameContext? targets)
    {
        Tiles.For(resolutionX, resolutionY, (x, y) =>
        {
            int index = y * resolutionX + x;
            if (history?.IsDone(index) == true) return;
            Vector3 value = targets == null ? SamplePixel(x, y, samples)
                : targets.Sample(sampleShader!, _resolution, x, y, samples);
            if (history != null) value = history.Add(index, value);
            _buffer[index] = gamma ? GammaCorrection(value) : value;
        });
    }

    private Vector3 SamplePixel(int x, int y, int samples)
    {
        Vector3 value = attachedShader(SamplePosition(x, y, samples, 0), _resolution);
        for (int i = 1; i < samples; i++)
            value += attachedShader(SamplePosition(x, y, samples, i), _resolution);
        return samples == 1 ? value : value * (1f / samples);
    }

    internal static Vector2 SamplePosition(int x, int y, int samples, int i) => samples switch
    {
        2 => i == 0 ? new(x - 0.25f, y - 0.25f) : new(x + 0.25f, y + 0.25f),
        4 => new(x + ((i & 1) == 0 ? -0.25f : 0.25f), y + (i < 2 ? -0.25f : 0.25f)),
        _ => new(x, y)
    };

    internal static Vector3 GammaCorrection(Vector3 color) => new(
        MathF.Pow(color.X, BaseGamma), MathF.Pow(color.Y, BaseGamma), MathF.Pow(color.Z, BaseGamma));
}
