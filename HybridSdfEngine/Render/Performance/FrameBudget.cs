using HybridSdfEngine.Diagnostics;

namespace HybridSdfEngine.Render;

/// <summary>Adjust one control at a time. Never trade image quality for a blocked output stream.</summary>
public sealed partial class FrameBudget
{
    public const double DefaultTargetMs = 1000d / 60;
    public double TargetMs { get; }

    public FrameBudget(int targetFps = 60)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetFps);
        TargetMs = 1000d / targetFps;
    }
    private double ReserveMs => Math.Min(1, TargetMs * 0.1);
    private const int DownFrames = 4, UpFrames = 16;
    public const int MaxAdaptivePercent = 10;
    private const int AdaptiveStep = 2;
    private int _cpuSlow, _outputSlow, _fast;
    public int SendInterval { get; private set; } = 1;
    public int AdaptivePercent { get; private set; } = MaxAdaptivePercent;

    public void Reset()
    {
        ResetPasses();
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

        if (!outputBound && CheckTrial(cost.RenderMs)) return 0;
        if (_outputSlow >= DownFrames)
        {
            SendInterval = Math.Clamp((int)Math.Ceiling((cost.TotalMs + ReserveMs) / TargetMs), 2, 6);
            ClearStreaks();
        }
        if (_cpuSlow >= DownFrames)
        {
            ClearStreaks();
            if (ReducePass(adaptive, cost.RenderMs)) return 0;
            return -5;
        }
        return Recover(scale);
    }

    private int Recover(int scale)
    {
        if (_fast < UpFrames) return 0;

        ClearStreaks();
        if (SendInterval > 1) SendInterval--;
        else if (scale < 100) return 5;
        else RestorePass();
        return 0;
    }
}
