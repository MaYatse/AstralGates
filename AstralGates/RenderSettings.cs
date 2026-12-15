using HybridSdfEngine.Input;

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
    public bool ShowStats { get; private set; }
    public bool HideOverlay { get; private set; }

    public void HandleInput(InputFrame input)
    {
        if (input.WasPressed(InputKey.F2)) Ssaa = Ssaa switch { 0 => 2, 2 => 4, _ => 0 };
        if (input.WasPressed(InputKey.F3))
        {
            AutoScale = false;
            ScalePercent = ScalePercent switch { 100 => 75, 75 => 50, _ => 100 };
        }
        if (input.WasPressed(InputKey.F5))
        {
            Mode = Mode == RenderMode.Realtime ? RenderMode.Bsdf : RenderMode.Realtime;
            Progressive = false;
        }
        if (input.WasPressed(InputKey.F4) && Mode == RenderMode.Bsdf) SpatialDenoising = !SpatialDenoising;
        if (input.WasPressed(InputKey.F6)) AutoScale = !AutoScale;
        HandlePlayback(input);
        if (input.WasPressed(InputKey.F9)) ShowStats = !ShowStats;
        if (input.WasPressed(InputKey.F10)) HideOverlay = !HideOverlay;
    }

    private void HandlePlayback(InputFrame input)
    {
        if (input.WasPressed(InputKey.F7) && Mode == RenderMode.Bsdf)
        {
            Progressive = !Progressive;
            if (Progressive) Paused = true;
        }
        if (input.WasPressed(InputKey.F8))
        {
            Paused = !Paused;
            if (!Paused) Progressive = false;
        }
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
