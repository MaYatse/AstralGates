using HybridSdfEngine.Graphics;

namespace AstralGates.Checks;

internal sealed class CheckOverlay(DebugMenu menu, FrameTiming timing = default) : IFrameOverlay
{
    private readonly DebugOverlay _overlay = new();
    public bool Update(FrameInfo info) =>
        _overlay.Update(info, false, menu, timing);

    public void Draw(Canvas canvas) => _overlay.Draw(canvas);
}
