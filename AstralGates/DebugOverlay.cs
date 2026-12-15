using System.Globalization;
using HybridSdfEngine.Render;

namespace AstralGates;

/// <summary>Cached RGB strip, composed at the final console resolution after scene scaling.</summary>
internal sealed class DebugOverlay
{
    private const int Background = 0x0B1522, Text = 0xEFF5FF, Accent = 0x57E3CC, Highlight = 0xFFCA68;
    private const int LineHeight = PixelFont.Height + 2;
    private const int Margin = 2;

    private readonly record struct Status(int Width, int Height, int RenderWidth, int RenderHeight,
        bool Input, int Scale, int Samples, RenderMode Mode, bool Filter, bool Auto, int Pass,
        bool Paused, FrameTiming? Timing);

    private Status? _last;
    private int[] _pixels = [];
    private double _scale;
    private int _width, _column, _line, _columns, _lines;

    internal int Height { get; private set; }
    internal ReadOnlySpan<int> Pixels => _pixels.AsSpan(0, _width * Height);

    public bool Update(int width, int height, Shader shader, bool input, RenderSettings settings, FrameTiming timing)
    {
        if (settings.HideOverlay)
        {
            bool wasVisible = Height > 0;
            _last = null;
            Height = 0;
            return wasVisible;
        }

        var status = new Status(width, height, shader.ResolutionX, shader.ResolutionY, input,
            settings.ScalePercent, settings.Ssaa, settings.Mode, settings.DenoisingEnabled,
            settings.AutoScale, shader.AccumulatedFrames, settings.Paused,
            settings.ShowStats ? timing : null);
        if (_last == status) return false;
        _last = status;
        Layout(status);
        return true;
    }

    private void Layout(Status status)
    {
        _width = status.Width;
        Height = 0;
        if (_width < 12 || status.Height < LineHeight) return;

        // A 160x90 grid is the reference. Round glyph boundaries, not the scale itself.
        _scale = Math.Max(1, Math.Min(_width / 160d, status.Height / 90d));
        _columns = (int)(_width / _scale) - Margin;
        _lines = Math.Clamp((int)(status.Height / _scale) / 22, 1, 3);
        _column = Margin;
        _line = 0;
        int length = checked(_width * (int)Math.Round(_lines * LineHeight * _scale));
        if (_pixels.Length < length) _pixels = new int[length];
        _pixels.AsSpan(0, length).Fill(Background);

        bool compact = _columns < 148 || _lines < 3;
        if (status.Timing is { } timing) Statistics(status, timing, compact);
        else Controls(status, compact);
        if (_column > Margin) Height = (int)Math.Round((_line + 1) * LineHeight * _scale);
    }

    private void Controls(Status status, bool compact)
    {
        string mode = status.Mode == RenderMode.Bsdf ? "BSDF" : "RT";
        Add(compact ? mode : $"F5 {mode}", Accent);
        Add($"{status.RenderWidth}X{status.RenderHeight}");
        Add(compact ? $"{status.Scale}%" : $"F3 {status.Scale}%");
        if (status.Paused) Add("PAUSED", Highlight);
        if (status.Pass > 0) Add($"F7 AVG {status.Pass}", Highlight);
        Add(compact ? $"CAM {OnOff(status.Input)}" : $"F1 CAM {OnOff(status.Input)}");
        Add(compact ? "F9 FPS" : "F9 STATS", Accent);
        Add("F10 HIDE", Accent);
        Add($"F2 AA {Math.Max(1, status.Samples)}X");
        Add($"F6 AUTO {OnOff(status.Auto)}");
        if (status.Mode == RenderMode.Bsdf)
        {
            Add($"F4 DN {OnOff(status.Filter)}");
            if (status.Pass == 0) Add("F7 AVG");
        }
        Add(status.Paused ? "F8 PLAY" : "F8 PAUSE");
        if (status.Input)
        {
            Add("WASD MOVE");
            Add("RMB LOOK");
            Add("ESC OFF");
        }
    }

    private void Statistics(Status status, FrameTiming timing, bool compact)
    {
        Add(timing.Fps > 0 ? $"{timing.Fps} FPS" : "IDLE", Accent);
        if (compact) AddTimings(timing, "CPU");
        Add($"{status.RenderWidth}X{status.RenderHeight}");
        if (!compact && (status.Width != status.RenderWidth || status.Height != status.RenderHeight))
            Add($"GRID {status.Width}X{status.Height}");
        Add(status.Mode == RenderMode.Bsdf ? "BSDF" : "RT");
        Add("F9 BACK", Accent);
        if (!compact && timing.Fps > 0 && NextLine()) AddTimings(timing, "RENDER");
    }

    private void AddTimings(FrameTiming timing, string label)
    {
        if (timing.Fps == 0) return;
        Add(Milliseconds(label, timing.RenderMs), Highlight);
        Add(Milliseconds("PRE", timing.PrepareMs));
        Add(Milliseconds("OUT", timing.PresentMs));
    }

    private static string Milliseconds(string label, double ms) =>
        string.Create(CultureInfo.InvariantCulture, $"{label} {ms:F2}MS");

    private static string OnOff(bool value) => value ? "ON" : "OFF";

    private bool NextLine()
    {
        if (_line + 1 >= _lines) return false;
        _line++;
        _column = Margin;
        return true;
    }

    // Wrap whole fields and omit lower-priority fields when a small window is full.
    private void Add(string text, int color = Text)
    {
        int width = PixelFont.Measure(text);
        if (Margin + width > _columns) return;
        if (_column + width > _columns && !NextLine()) return;
        PixelFont.Draw(_pixels, _width, _column, _line * LineHeight + 1, _scale, text, color);
        _column += width + 5;
    }
}
