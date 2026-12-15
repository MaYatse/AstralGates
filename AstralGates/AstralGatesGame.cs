using AstralGates.Input;
using HybridSdfEngine.Core;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Input;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;

namespace AstralGates;

internal sealed class AstralGatesGame : Game
{
    private readonly DemoScene _demo;
    private readonly FlyCameraController _controller;
    private readonly DebugOverlay _overlay = new();
    private readonly DebugMenu _menu;

    public AstralGatesGame() : this(new DemoScene { Angle = 10f }) { }

    private AstralGatesGame(DemoScene demo) : base(demo.CreatePipeline())
    {
        _demo = demo;
        _controller = new FlyCameraController(Pipeline.Camera);
        _menu = new DebugMenu(Settings);
    }

    protected override bool Paused => _menu.Paused;

    protected override void Initialize()
    {
        _demo.Update(0);
        _demo.BakeEnvironment(Pipeline.RealtimeRenderer);
    }

    protected override void HandleInput(InputFrame input, float deltaTime)
    {
        if (!_menu.HandleInput(input)) _controller.Update(input, deltaTime);
    }

    protected override SceneChanges Update(GameTime time)
    {
        _demo.Update(time.DeltaTime);
        return SceneChanges.Transform;
    }

    protected override bool UpdateOverlay(FrameInfo info) =>
        _overlay.Update(info, _controller.Enabled, _menu, Timing);

    protected override void Draw(Canvas canvas) => _overlay.Draw(canvas);
}
