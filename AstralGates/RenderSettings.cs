namespace AstralGates;

/// <summary>Interactive quality settings. Automatic scaling targets a 60 Hz render budget.</summary>
internal sealed class RenderSettings
{
    public FrameBudget Budget { get; } = new();
    public bool AdaptiveSsaa { get; private set; }
    public int Ssaa { get; private set; }
    public int ScalePercent { get; private set; } = 100;
    public bool SpatialDenoising { get; private set; }
    public RenderMode Mode { get; private set; } = RenderMode.Realtime;
    public bool DenoisingEnabled => SpatialDenoising && Mode == RenderMode.Bsdf;
    public bool AutoScale { get; private set; }
    public bool Paused { get; private set; }
    public bool Progressive { get; private set; }

    public void CycleSsaa()
    {
        bool adaptive = Mode == RenderMode.Realtime && Ssaa == 4;
        Ssaa = AdaptiveSsaa ? 0 : Ssaa switch { 0 => 2, 2 => 4, _ => 0 };
        AdaptiveSsaa = adaptive;
        Budget.Reset();
    }

    public void CycleScale()
    {
        Budget.Reset();
        AutoScale = false;
        ScalePercent = ScalePercent switch { 100 => 75, 75 => 50, _ => 100 };
    }

    public void ToggleMode()
    {
        Budget.Reset();
        AdaptiveSsaa = false;
        Mode = Mode == RenderMode.Realtime ? RenderMode.Bsdf : RenderMode.Realtime;
        Progressive = false;
    }

    public void ToggleDenoising() => SpatialDenoising = !SpatialDenoising;

    public void ToggleAutoScale()
    {
        AutoScale = !AutoScale;
        Budget.Reset();
    }

    public void ToggleProgressive()
    {
        if (Mode != RenderMode.Bsdf) return;
        Budget.Reset();
        Progressive = !Progressive;
        if (Progressive) Paused = true;
    }

    public void TogglePause()
    {
        Budget.Reset();
        Paused = !Paused;
        if (!Paused) Progressive = false;
    }

    public void Observe(FrameCost cost)
    {
        if (!AutoScale || Paused || Progressive) return;
        int change = Budget.Observe(cost, AdaptiveSsaa, ScalePercent);
        ScalePercent = Math.Clamp(ScalePercent + change, 50, 100);
    }

    public int Scale(int size) => Math.Max(1, (int)(((long)size * ScalePercent + 50) / 100));
}
