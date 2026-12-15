namespace AstralGates;

/// <summary>Interactive quality settings. Automatic scaling targets a 60 Hz render budget.</summary>
internal sealed class RenderSettings
{
    private int _frames;
    private double _elapsed;
    public int Ssaa { get; private set; }
    public int ScalePercent { get; private set; } = 100;
    public bool SpatialDenoising { get; private set; }
    public RenderMode Mode { get; private set; } = RenderMode.Realtime;
    public bool DenoisingEnabled => SpatialDenoising && Mode == RenderMode.Bsdf;
    public bool AutoScale { get; private set; }
    public bool Paused { get; private set; }
    public bool Progressive { get; private set; }

    public void CycleSsaa() => Ssaa = Ssaa switch { 0 => 2, 2 => 4, _ => 0 };

    public void CycleScale()
    {
        AutoScale = false;
        ScalePercent = ScalePercent switch { 100 => 75, 75 => 50, _ => 100 };
    }

    public void ToggleMode()
    {
        Mode = Mode == RenderMode.Realtime ? RenderMode.Bsdf : RenderMode.Realtime;
        Progressive = false;
    }

    public void ToggleDenoising() => SpatialDenoising = !SpatialDenoising;

    public void ToggleAutoScale() => AutoScale = !AutoScale;

    public void ToggleProgressive()
    {
        if (Mode != RenderMode.Bsdf) return;
        Progressive = !Progressive;
        if (Progressive) Paused = true;
    }

    public void TogglePause()
    {
        Paused = !Paused;
        if (!Paused) Progressive = false;
    }

    public void Observe(double renderMs)
    {
        // Freeze resolution during accumulation, with hysteresis for stable real-time rendering.
        if (!AutoScale || Progressive)
        {
            _frames = 0;
            _elapsed = 0;
            return;
        }
        _elapsed += renderMs;
        if (++_frames < 16) return;
        double average = _elapsed / _frames;
        _elapsed = 0;
        _frames = 0;
        if (average > 17.5) ScalePercent = Math.Max(50, ScalePercent - 5);
        else if (average < 12.5) ScalePercent = Math.Min(100, ScalePercent + 5);
    }

    public int Scale(int size) => Math.Max(1, (int)(((long)size * ScalePercent + 50) / 100));
}
