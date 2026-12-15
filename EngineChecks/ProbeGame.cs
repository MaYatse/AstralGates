using HybridSdfEngine.Core;
using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using System.Numerics;

namespace EngineChecks;

internal sealed class ProbeGame(SlowOutput output)
    : Game(new RenderPipeline(new Scene([new SdfSphere(new(0, 0, 4), 1)]), new Camera()), updateRate: 120, targetFps: 30)
{
    public bool Stopped { get; private set; }
    public int UpdatesDuringWrite { get; private set; }

    protected override void Initialize() => Settings.ScalePercent = 75;

    protected override SceneChanges Update(GameTime time)
    {
        if (MathF.Abs(time.DeltaTime - 1f / 120) > 1e-7f || Math.Abs(time.TotalSeconds - time.Tick / 120d) > 1e-8)
            throw new InvalidOperationException("Simulation delta depends on presentation.");
        Pipeline.Camera.Position = new((float)time.TotalSeconds, 0, 0);
        if (output.Frames == 1 && ++UpdatesDuringWrite == 3) output.Release();
        if (output.Frames == 2) Exit();
        return SceneChanges.Transform;
    }

    protected override void Draw(Canvas canvas) => canvas.Pixels[0] = Vector3.UnitX;
    protected override void Shutdown() => Stopped = true;
}

internal sealed class SlowOutput : IFrameOutput
{
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Frames { get; private set; }

    public (int Width, int Height) GetResolution() => (32, 24);
    public void Release() => _gate.TrySetResult();

    public async ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
    {
        if (frame.Pixels.Span[0] != Vector3.UnitX || frame.Pixels.Length != 32 * 24)
            throw new InvalidOperationException("Missing UI or scaled image.");
        if (++Frames == 1)
        {
            var original = frame.Pixels.ToArray();
            await _gate.Task.WaitAsync(cancellationToken);
            if (!frame.Pixels.Span.SequenceEqual(original))
                throw new InvalidOperationException("The device buffer was overwritten while in use.");
        }
        return new OutputTiming(0, 0, frame.Pixels.Length * 12);
    }
}
