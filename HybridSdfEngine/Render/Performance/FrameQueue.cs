using HybridSdfEngine.SDF;

namespace HybridSdfEngine.Render;

/// <summary>Coalesce pending scene changes before tracing. Retain at most the latest scene state.</summary>
public sealed class FrameQueue(double targetMs = FrameBudget.DefaultTargetMs)
{
    private SceneChanges _pending;
    private double _lastStart = double.NegativeInfinity;
    public int Depth => _pending == SceneChanges.None ? 0 : 1;
    public int Dropped { get; private set; }

    public void Enqueue(SceneChanges changes)
    {
        if (changes != SceneChanges.None && _pending != SceneChanges.None) Dropped++;
        _pending |= changes;
    }

    /// <summary>Zero interval bypasses pacing for paused UI and accumulation.</summary>
    public bool TryTake(double nowMs, int interval, out SceneChanges changes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(interval);
        double due = _lastStart + interval * targetMs;
        if (interval > 0 && nowMs < due)
        {
            changes = SceneChanges.None;
            return false;
        }

        // Preserve the cadence through small scheduler delays, without a burst after a stall.
        _lastStart = interval == 0 || nowMs - due > targetMs * 0.5 ? nowMs : due;
        changes = _pending;
        _pending = SceneChanges.None;
        return true;
    }
}
