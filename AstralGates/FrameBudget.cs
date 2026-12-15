using HybridSdfEngine.SDF;

namespace AstralGates;

internal readonly record struct OutputTiming(double EncodeMs, double WriteMs, int Bytes)
{
    public double TotalMs => EncodeMs + WriteMs;
}

internal readonly record struct FrameCost(double UpdateMs, double PrepareMs, double RenderMs,
    OutputTiming Output, double TotalMs);

/// <summary>Adjust one control at a time. Never trade image quality for a blocked output stream.</summary>
internal sealed class FrameBudget
{
    internal const double TargetMs = 1000d / 60;
    private const double ReserveMs = 1;
    private const int DownFrames = 4, UpFrames = 16;
    public const int MaxAdaptivePercent = 10;
    private const int AdaptiveStep = 2;
    private int _cpuSlow, _outputSlow, _fast;
    public int SendInterval { get; private set; } = 1;
    public int AdaptivePercent { get; private set; } = MaxAdaptivePercent;

    public void Reset()
    {
        SendInterval = 1;
        AdaptivePercent = MaxAdaptivePercent;
        ClearStreaks();
    }

    private void ClearStreaks() => _cpuSlow = _outputSlow = _fast = 0;

    // Return the change in resolution percentage, if scaling is the appropriate control.
    public int Observe(FrameCost cost, bool adaptive, int scale)
    {
        bool overloaded = cost.TotalMs > TargetMs - ReserveMs;
        bool outputBound = overloaded && cost.Output.TotalMs >= Math.Max(TargetMs * 0.5, cost.RenderMs);
        _outputSlow = outputBound ? _outputSlow + 1 : 0;
        _cpuSlow = overloaded && !outputBound ? _cpuSlow + 1 : 0;
        double recoveryMs = SendInterval > 1 ? TargetMs - ReserveMs : TargetMs * 0.75;
        _fast = cost.TotalMs < recoveryMs ? _fast + 1 : 0;

        if (_outputSlow >= DownFrames)
        {
            SendInterval = Math.Clamp((int)Math.Ceiling((cost.TotalMs + ReserveMs) / TargetMs), 2, 6);
            ClearStreaks();
        }
        if (_cpuSlow >= DownFrames)
        {
            ClearStreaks();
            if (!adaptive || AdaptivePercent == 0) return -5;
            AdaptivePercent -= AdaptiveStep;
        }
        if (_fast < UpFrames) return 0;

        ClearStreaks();
        if (SendInterval > 1) SendInterval--;
        else if (scale < 100) return 5;
        else if (adaptive) AdaptivePercent = Math.Min(MaxAdaptivePercent, AdaptivePercent + AdaptiveStep);
        return 0;
    }
}

/// <summary>Coalesce pending scene changes before tracing. Retain at most the latest scene state.</summary>
internal sealed class FrameQueue
{
    private SceneChanges _pending;
    private double _lastStart = double.NegativeInfinity;
    public int Depth => _pending == SceneChanges.None ? 0 : 1;
    public int Dropped { get; private set; }

    public bool TryTake(double nowMs, int interval, ref SceneChanges changes, int skippedUpdates = 0)
    {
        Dropped += skippedUpdates;
        if (changes != SceneChanges.None && _pending != SceneChanges.None) Dropped++;
        _pending |= changes;
        if (interval > 1 && nowMs - _lastStart < interval * FrameBudget.TargetMs)
            return false;

        changes = _pending;
        _pending = SceneChanges.None;
        if (changes != SceneChanges.None || interval > 1) _lastStart = nowMs;
        return true;
    }
}
