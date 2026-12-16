using System.Globalization;
using HybridSdfEngine.Render;
using HybridSdfEngine.Terminal;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Diagnostics;

namespace AstralGates;

/// <summary>Cached RGB strip, composed at the final console resolution after scene scaling.</summary>
internal sealed class DebugOverlay
{
    private const int Background = 0x0B1522, Text = 0xEFF5FF, Accent = 0x57E3CC;
    internal const int Highlight = 0xFFCA68;
    private const int Muted = 0x8FA6C0;
    private const int LineHeight = PixelFont.Height + 2;
    private const int Margin = 2;

    private readonly record struct Status(int Width, int Height, int RenderWidth, int RenderHeight,
        bool Input, int Scale, int Samples, RenderMode Mode, bool Filter, bool Auto, int Pass,
        bool Paused, bool Progressive, AntiAliasing Aa, TerminalPalette Palette, DebugMenu.Item? Selection, FrameTiming? Timing);

    private Status? _last;
    private int[] _pixels = [];
    private double _scale;
    private int _width, _column, _line, _columns, _lines;

    internal int Height { get; private set; }
    internal ReadOnlySpan<int> Pixels => _pixels.AsSpan(0, _width * Height);

    public void Draw(Canvas canvas)
    {
        if (Height > 0) canvas.DrawRgb(0, canvas.Height - Height, canvas.Width, Height, Pixels);
    }

    public bool Update(FrameInfo info, bool input, DebugMenu menu, FrameTiming timing)
    {
        if (menu.Hidden)
        {
            bool wasVisible = Height > 0;
            _last = null;
            Height = 0;
            return wasVisible;
        }

        var settings = menu.Settings;
        var status = new Status(info.Width, info.Height, info.RenderWidth, info.RenderHeight, input,
            settings.ScalePercent, settings.Ssaa, settings.Mode, settings.DenoisingEnabled,
            settings.AutoScale, info.AccumulatedFrames, menu.Paused,
            settings.Progressive, settings.AntiAliasing, menu.OutputPalette, menu.IsOpen ? menu.Selected : null,
            menu.ShowStats && !menu.IsOpen ? timing : null);
        if (_last == status) return false;
        _last = status;
        Layout(status, menu);
        return true;
    }

    private void Layout(Status status, DebugMenu menu)
    {
        _width = status.Width;
        Height = 0;
        if (_width < 12 || status.Height < LineHeight) return;

        // A 160x90 grid is the reference. Round glyph boundaries, not the scale itself.
        _scale = Math.Max(1, Math.Min(_width / 160d, status.Height / 90d));
        _columns = (int)(_width / _scale) - Margin;
        _lines = Math.Clamp((int)(status.Height / _scale) / 22, 1, 3);
        if (menu.IsOpen && status.Height >= 2 * LineHeight) _lines = Math.Max(2, _lines);
        if (!menu.IsOpen && status.Timing is null && _columns >= 148) _lines = 1;
        _column = Margin;
        _line = 0;
        int length = checked(_width * (int)Math.Round(_lines * LineHeight * _scale));
        if (_pixels.Length < length) _pixels = new int[length];
        _pixels.AsSpan(0, length).Fill(Background);

        bool compact = _columns < 148 || _lines < 3;
        if (menu.IsOpen) SettingsMenu(menu, status, compact);
        else if (status.Timing is { } timing) Statistics(status, timing, compact);
        else Summary(status);
        if (_column > Margin) Height = (int)Math.Round((_line + 1) * LineHeight * _scale);
    }

    private void Summary(Status status)
    {
        Add("F2 MENU", Accent);
        Add(status.Mode == RenderMode.Bsdf ? "BSDF" : "RT");
        if (status.Pass > 0) Add($"AVG {status.Pass}", Highlight);
        else if (status.Paused) Add("PAUSED", Highlight);
        Add($"{status.RenderWidth}X{status.RenderHeight}");
        if (status.Scale != 100) Add($"{status.Scale}%");
        Add("F1 CAM", status.Input ? Highlight : Text);
        Add("F9 FPS", Accent);
        Add("F10 HIDE", Accent);
    }

    private void SettingsMenu(DebugMenu menu, Status status, bool compact)
    {
        if (compact)
        {
            CompactMenu(menu);
            return;
        }

        for (int i = 0; i < menu.PageCount; i++)
        {
            string title = DebugMenu.TitleAt(i);
            if (title == menu.Title) Add($"← {title} →", Accent);
            else Add(title, Muted);
        }
        if (Fits("ESC BACK")) Add("ESC BACK");
        NextLine();
        foreach (var item in menu.Items) DrawItem(item, menu);
        NextLine();
        Add("↑↓ SELECT", Accent);
        if (menu.Selected.Available(menu.Settings)) Add("ENTER CHANGE");
        else Add("BSDF ONLY", Highlight);
        if (status.Pass > 0) Add($"AVG {status.Pass}", Highlight);
        else Add($"{status.RenderWidth}X{status.RenderHeight}", Muted);
    }

    private void DrawItem(DebugMenu.Item item, DebugMenu menu)
    {
        bool available = item.Available(menu.Settings);
        string value = available ? item.Value(menu) : "-";
        string text = $"{item.Label} {value}";
        if (item == menu.Selected) Add($"> {text}", Highlight);
        else Add(text, available ? Text : Muted);
    }

    private void CompactMenu(DebugMenu menu)
    {
        if (_lines > 1)
        {
            string title = $"← {menu.Title} →";
            Add(Fits(title) ? title : menu.Title, Accent);
            if (Fits("ESC")) Add("ESC");
            NextLine();
        }
        var item = menu.Selected;
        bool available = item.Available(menu.Settings);
        string value = available ? item.Value(menu) : "-";
        string text = $"{item.Label} {value}";
        string hint = $"↑↓ {text}";
        if (Fits(hint)) Add(hint, Highlight);
        else if (Fits(text)) Add(text, Highlight);
        else Add(value, Highlight);
        if (available) Add("ENTER", Accent);
        else Add(Fits("BSDF ONLY") ? "BSDF ONLY" : "BSDF", Muted);
    }

    private void Statistics(Status status, FrameTiming timing, bool compact)
    {
        Add(timing.Fps > 0 ? $"{timing.Fps} FPS" : "IDLE", Accent);
        if (timing.Count > 0) BudgetStats(timing, compact);
        if (compact) AddTimings(timing, "CPU");
        Add($"{status.RenderWidth}X{status.RenderHeight}");
        if (!compact && (status.Width != status.RenderWidth || status.Height != status.RenderHeight))
            Add($"GRID {status.Width}X{status.Height}");
        Add(status.Mode == RenderMode.Bsdf ? "BSDF" : "RT");
        Add("F9 BACK", Accent);
        if (!compact && timing.Fps > 0 && NextLine()) AddTimings(timing, "RENDER");
    }

    private void BudgetStats(FrameTiming timing, bool compact)
    {
        string p95 = string.Create(CultureInfo.InvariantCulture, $"P95 {timing.P95Ms:F1}");
        Add(compact ? p95 : p95 + "MS", Highlight);
        string late = compact ? $"L {timing.OverBudget}" : $"LATE {timing.OverBudget}/{timing.Count}";
        Add(late, timing.OverBudget > 0 ? Highlight : Text);
        Add(compact ? $"D {timing.Dropped}" : $"DROP {timing.Dropped}");
        if (timing.QueueDepth > 0) Add($"Q{timing.QueueDepth}", Highlight);
        if (!compact) NextLine();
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

    private bool Fits(string text) => _column + PixelFont.Measure(text) <= _columns;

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
        _column += width + 4;
    }
}
