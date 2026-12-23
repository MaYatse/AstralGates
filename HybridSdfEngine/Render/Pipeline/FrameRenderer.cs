using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.SDF;
using System.Diagnostics;
using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>One owner for frame boundaries, history invalidation and quality settings.</summary>
public sealed class FrameRenderer : IFramePipeline
{
    private readonly record struct View(object Tracer, Vector3 Position, Vector2 Rotation,
        int Width, int Height, int Scale, int Samples, int AdaptivePercent, RenderMode Mode, bool Filter,
        bool Progressive, uint Seed, int Secondary, int SourceQuality);

    private readonly RenderPipeline _pipeline;
    private readonly FrameContext _context;
    private RenderProfile _profile;
    private PassMetrics[] _metrics;
    private bool _postDirty;
    private int _busy, _qualityVersion;
    private bool _smaa;

    public FrameRenderer(RenderPipeline pipeline, RenderProfile? profile = null)
    {
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        _context = new FrameContext(pipeline);
        _profile = profile ?? new RenderProfileBuilder().Build();
        _metrics = new PassMetrics[_profile.Passes.Count];
        Shader = new Shader(1, 1, pipeline.RenderPixel, pipeline.RenderSample);
        _pipeline.SetFactory(_profile.RendererFactory);
    }

    /// <summary>Display RGB before resizing and overlays. Read between frames, valid until the next render.</summary>
    public ReadOnlyMemory<Vector3> LastImage => _scene;

    public IReadOnlyList<PassMetrics> LastPasses => _metrics;
    public RenderProfile Profile => _profile;

    public void SetProfile(RenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Enter();
        try
        {
            _pipeline.SetFactory(profile.RendererFactory);
            const FrameBuffers guides = FrameBuffers.Surface | FrameBuffers.DiffuseAmbient;
            if (!ReferenceEquals(profile.RendererFactory, _profile.RendererFactory)
                || (profile.Required & guides & ~_profile.Required) != 0
                || !SameSource(_profile.Passes[0], profile.Passes[0]))
                _previous = null;
            _profile = profile;
            _metrics = new PassMetrics[profile.Passes.Count];
            _context.ResetHistories();
            _postDirty = true;
        }
        finally { Release(); }
    }

    private static bool SameSource(IRenderPass first, IRenderPass second) =>
        ReferenceEquals(first, second) || (first is TracePass && second is TracePass);

    private void Enter()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0)
            throw new InvalidOperationException("The frame is still being rendered or presented.");
    }

    private void Release() => Volatile.Write(ref _busy, 0);

    private View? _previous;
    private Vector3[]? _scene;
    private readonly Canvas _canvas = new();
    private IFrameOutput? _output;
    private IFrameOverlay? _overlay;
    public Shader Shader { get; }
    public double PreparationMs { get; private set; }
    public double RenderMs { get; private set; }

    /// <summary>Await completion before rendering another frame. UI-only writes do not enter frame statistics.</summary>
    public async ValueTask<FrameCost?> RenderToAsync(RenderSettings settings, IFrameOutput output,
        SceneChanges changes, IFrameOverlay? overlay = null, double updateMs = 0, CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            return await PresentAsync(settings, output, changes, overlay, updateMs, cancellationToken).ConfigureAwait(false);
        }
        finally { Release(); }
    }

    private async ValueTask<FrameCost?> PresentAsync(RenderSettings settings, IFrameOutput output,
        SceneChanges changes, IFrameOverlay? overlay, double updateMs, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long start = Stopwatch.GetTimestamp();
        var (width, height) = output.GetResolution();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var pixels = RenderCore(settings, width, height, changes);
        long present = Stopwatch.GetTimestamp();
        var info = new FrameInfo(width, height, Shader.ResolutionX, Shader.ResolutionY, Shader.AccumulatedFrames);
        bool dirty = overlay?.Update(info) ?? false;
        if (pixels is null && !dirty && ReferenceEquals(output, _output) && ReferenceEquals(overlay, _overlay))
            return null;

        _canvas.Begin(width, height, Shader.ResolutionX, Shader.ResolutionY, _scene!);
        overlay?.Draw(_canvas);
        var timing = await output.PresentAsync(_canvas.Image, cancellationToken).ConfigureAwait(false);
        _output = output;
        _overlay = overlay;
        if (pixels is null) return null;
        long end = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(present, end).TotalMilliseconds;
        timing = timing with { EncodeMs = Math.Max(0, elapsed - timing.WriteMs) };
        return new FrameCost(updateMs, PreparationMs, RenderMs, timing,
            updateMs + Stopwatch.GetElapsedTime(start, end).TotalMilliseconds);
    }

    public Vector3[]? Render(RenderSettings settings, int width, int height, SceneChanges changes)
    {
        Enter();
        try { return RenderCore(settings, width, height, changes); }
        finally { Release(); }
    }

    private View CaptureView(RenderSettings settings, int width, int height)
    {
        _pipeline.SetFactory(_profile.RendererFactory);
        var camera = _pipeline.Camera;
        var budget = settings.Budget;
        budget.Bind(_profile);
        int secondary = _pipeline.RealtimeRenderer.MaxSecondaryRays;
        if (settings.AutoScale && settings.Mode == RenderMode.Realtime)
            secondary = Math.Max(0, secondary - budget.SecondaryReduction);
        return new View(_pipeline.Renderer.Tracer, camera.Position, new Vector2(camera.Yaw, camera.Pitch), width, height,
            settings.ScalePercent, Math.Max(1, settings.Ssaa), settings.AdaptiveSsaa ? budget.AdaptivePercent : 0,
            settings.Mode, settings.DenoisingEnabled, settings.Progressive, _pipeline.Renderer.Seed, secondary, budget.Quality(_profile.Passes[0]));
    }

    private Vector3[]? RenderCore(RenderSettings settings, int width, int height, SceneChanges changes)
    {
        var view = CaptureView(settings, width, height);
        var budget = settings.Budget;
        HistoryChanges reset = Changes(view, changes);
        bool smaa = settings.AntiAliasing == AntiAliasing.Smaa;
        bool post = _postDirty || smaa != _smaa || budget.QualityVersion != _qualityVersion;
        bool trace = reset != HistoryChanges.None || (!post && view.Progressive && !Shader.Converged);
        if (!trace && !post) return null;
        if (budget.QualityVersion != _qualityVersion) reset |= HistoryChanges.Quality;

        long start = Stopwatch.GetTimestamp();
        _pipeline.Mode = view.Mode;
        Shader.SetResolution(settings.Scale(width), settings.Scale(height));
        Shader.SpatialDenoisingEnabled = view.Filter;
        if (trace && reset != HistoryChanges.None) Shader.ResetHistory();
        _context.Begin(Shader, settings, _profile);
        if (trace) Trace(view, changes, reset, start);
        else
        {
            PreparationMs = 0;
            var source = _profile.Passes[0];
            _metrics[0] = new(source.Name, 0, _context.Bytes(source), view.SourceQuality, source.QualityLevels);
        }

        if (_profile.WritesLinear) _context.CopyLinear();
        for (int i = 1; i < _profile.Passes.Count; i++)
            Execute(i, reset);
        RenderMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds - PreparationMs;
        _smaa = smaa;
        _qualityVersion = budget.QualityVersion;
        _postDirty = false;
        _scene = _context.Display;
        _output = null;
        _previous = view;
        budget.Report(_metrics, view.Mode == RenderMode.Realtime && _profile.RendererFactory == null ? view.Secondary : 0);
        return _scene;
    }

    private HistoryChanges Changes(View view, SceneChanges changes)
    {
        if (_previous is not { } last) return HistoryChanges.All;
        var reset = HistoryChanges.None;
        if (changes != SceneChanges.None || view.Tracer != last.Tracer) reset |= HistoryChanges.Scene;
        if (view.Position != last.Position || view.Rotation != last.Rotation)
            reset |= HistoryChanges.Camera;
        if (view.Width != last.Width || view.Height != last.Height || view.Scale != last.Scale)
            reset |= HistoryChanges.Resolution;
        if (view.Mode != last.Mode || view.Secondary != last.Secondary) reset |= HistoryChanges.Renderer;
        if (view.SourceQuality != last.SourceQuality) reset |= HistoryChanges.Quality;
        if (view.Seed != last.Seed || view.Filter != last.Filter || view.Progressive != last.Progressive ||
            view.Samples != last.Samples || view.AdaptivePercent != last.AdaptivePercent) reset |= HistoryChanges.Sampling;
        return reset;
    }

    private void Trace(View view, SceneChanges changes, HistoryChanges reset, long start)
    {
        using var frame = _pipeline.PrepareFrame(changes);
        PreparationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        int previous = _pipeline.RealtimeRenderer.MaxSecondaryRays;
        try
        {
            _pipeline.RealtimeRenderer.MaxSecondaryRays = view.Secondary;
            if (view.Progressive)
                _pipeline.Renderer.Seed = unchecked(view.Seed + (uint)Shader.AccumulatedFrames * 0x9E3779B9u);
            Execute(0, reset);
        }
        finally
        {
            _pipeline.Renderer.Seed = view.Seed;
            _pipeline.RealtimeRenderer.MaxSecondaryRays = previous;
        }
    }

    private void Execute(int index, HistoryChanges reset)
    {
        var pass = _profile.Passes[index];
        if (pass is SmaaPass && _context.Settings.AntiAliasing != AntiAliasing.Smaa)
        {
            _metrics[index] = new(pass.Name, 0, 0, 0, 1);
            return;
        }
        long start = Stopwatch.GetTimestamp();
        int quality = _context.Settings.Budget.Quality(pass);
        _context.BeginPass(pass, reset, quality);
        pass.Execute(_context);
        _metrics[index] = new(pass.Name, Stopwatch.GetElapsedTime(start).TotalMilliseconds,
            _context.Bytes(pass), quality, pass.QualityLevels);
    }
}
