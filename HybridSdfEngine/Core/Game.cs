using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Input;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;

namespace HybridSdfEngine.Core;

public readonly record struct GameTime(float DeltaTime, double TotalSeconds, long Tick);

/// <summary>Single game session. The caller owns the output and optional input source.</summary>
public abstract class Game : IFrameOverlay
{
    private bool _started;
    protected Game(RenderPipeline pipeline, int updateRate = 60, int targetFps = 60, IFramePipeline? frames = null)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(updateRate);
        Pipeline = pipeline;
        Frames = frames ?? new FrameRenderer(pipeline);
        Settings = new RenderSettings(targetFps);
        UpdateRate = updateRate;
    }

    public RenderPipeline Pipeline { get; }
    public IFramePipeline Frames { get; }
    public RenderSettings Settings { get; }
    public int UpdateRate { get; }
    public FrameTiming Timing { get; internal set; }
    internal bool Exiting { get; private set; }
    protected void Exit() => Exiting = true;
    protected internal virtual bool Paused => false;
    protected virtual void Initialize() { }
    protected internal virtual void HandleInput(InputFrame input, float deltaTime) { }
    protected internal abstract SceneChanges Update(GameTime time);
    protected virtual bool UpdateOverlay(FrameInfo info) => false;
    protected virtual void Draw(Canvas canvas) { }
    protected virtual void Shutdown() { }

    bool IFrameOverlay.Update(FrameInfo info) => UpdateOverlay(info);
    void IFrameOverlay.Draw(Canvas canvas) => Draw(canvas);

    public async Task RunAsync(IFrameOutput output, IInputSource? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_started) throw new InvalidOperationException("This game has already started.");
        cancellationToken.ThrowIfCancellationRequested();
        _started = true;
        try
        {
            Initialize();
            if (input != null) await input.StartAsync().ConfigureAwait(false);
            await new EngineLoop(this, output, input).RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally { Shutdown(); }
    }
}
