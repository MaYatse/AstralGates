using HybridSdfEngine.Render;

namespace HybridSdfEngine.Diagnostics;

public readonly record struct FrameTiming(int Fps, double PrepareMs, double RenderMs, double PresentMs,
    double P95Ms = 0, int OverBudget = 0, int Count = 0, int Dropped = 0, int QueueDepth = 0);

public sealed class FrameStatistics(double targetMs = FrameBudget.DefaultTargetMs)
{
    public const int Window = 120;
    private readonly double[] _times = new double[Window], _sorted = new double[Window];
    private int _next, _count, _late, _frames, _lastDropped;
    private double _start, _prepare, _render, _present;
    public FrameTiming Timing { get; private set; }

    public void Record(FrameCost cost)
    {
        _frames++;
        _prepare += cost.PrepareMs;
        _render += cost.RenderMs;
        _present += cost.Output.TotalMs;
        if (_times[_next] > targetMs) _late--;
        if (cost.TotalMs > targetMs) _late++;
        _times[_next] = cost.TotalMs;
        _next = (_next + 1) % Window;
        _count = Math.Min(Window, _count + 1);
    }

    public void Refresh(double now, FrameQueue queue, IOutputQueue? output = null)
    {
        double seconds = now - _start;
        if (seconds < 0.5) return;
        _start = now;
        _times.AsSpan(0, _count).CopyTo(_sorted);
        Array.Sort(_sorted, 0, _count);
        double p95 = _count == 0 ? 0 : _sorted[(int)Math.Ceiling(_count * 0.95) - 1];
        int divisor = Math.Max(1, _frames);
        int fps = _frames == 0 ? 0 : Math.Max(1, (int)Math.Round(_frames / seconds));
        int dropped = queue.Dropped + (output?.Dropped ?? 0);
        Timing = new(fps, _prepare / divisor, _render / divisor,
            _present / divisor, p95, _late, _count, dropped - _lastDropped, queue.Depth + (output?.Depth ?? 0));
        _lastDropped = dropped;
        _frames = 0;
        _prepare = _render = _present = 0;
    }
}
