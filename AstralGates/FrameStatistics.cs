namespace AstralGates;

internal readonly record struct FrameTiming(int Fps, double PrepareMs, double RenderMs, double PresentMs);

internal sealed class FrameStatistics
{
    private int _frames;
    private double _start, _prepare, _render, _present;
    public FrameTiming Timing { get; private set; }

    public void Record(FrameRenderer renderer, double presentMs)
    {
        _frames++;
        _prepare += renderer.PreparationMs;
        _render += renderer.RenderMs;
        _present += presentMs;
    }

    public void Refresh(double now)
    {
        double seconds = now - _start;
        if (seconds < 0.5) return;
        _start = now;
        Timing = _frames == 0 ? default : new(Math.Max(1, (int)Math.Round(_frames / seconds)),
            _prepare / _frames, _render / _frames, _present / _frames);
        _frames = 0;
        _prepare = _render = _present = 0;
    }
}
