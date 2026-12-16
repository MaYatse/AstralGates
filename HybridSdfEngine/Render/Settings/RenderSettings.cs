using HybridSdfEngine.Diagnostics;

namespace HybridSdfEngine.Render;

public enum AntiAliasing { Off, Ssaa2, Ssaa4, Adaptive, Smaa }

/// <summary>Render policy shared by interactive games, previews and offline exports.</summary>
public sealed class RenderSettings(int targetFps = 60)
{
    public FrameBudget Budget { get; } = new(targetFps);
    public RenderMode Mode
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Progressive = false;
            if (AdaptiveSsaa || AntiAliasing == AntiAliasing.Smaa) AntiAliasing = AntiAliasing.Off;
            Budget.Reset();
        }
    } = RenderMode.Realtime;
    public AntiAliasing AntiAliasing
    {
        get;
        set
        {
            if (value is AntiAliasing.Adaptive or AntiAliasing.Smaa && Mode != RenderMode.Realtime)
                throw new InvalidOperationException("Adaptive SSAA and SMAA require Realtime.");
            field = value;
            Budget.Reset();
        }
    }
    public bool AdaptiveSsaa => AntiAliasing == AntiAliasing.Adaptive;
    public int Ssaa => AntiAliasing switch { AntiAliasing.Ssaa2 => 2, AntiAliasing.Ssaa4 => 4, _ => 0 };
    public bool SpatialDenoising { get; set; }
    public bool DenoisingEnabled => SpatialDenoising && Mode == RenderMode.Bsdf;
    public bool Progressive
    {
        get;
        set
        {
            if (value && Mode != RenderMode.Bsdf)
                throw new InvalidOperationException("Progressive rendering requires BSDF.");
            field = value;
            Budget.Reset();
        }
    }
    public bool AutoScale
    {
        get;
        set
        {
            field = value;
            Budget.Reset();
        }
    }
    private int _scalePercent = 100;
    public int ScalePercent
    {
        get => _scalePercent;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 50);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
            _scalePercent = value;
            AutoScale = false;
        }
    }

    public void Observe(FrameCost cost)
    {
        if (!AutoScale || Progressive) return;
        int change = Budget.Observe(cost, AdaptiveSsaa, _scalePercent);
        _scalePercent = Math.Clamp(_scalePercent + change, 50, 100);
    }

    public int Scale(int size) => Math.Max(1, (int)(((long)size * ScalePercent + 50) / 100));
}
