using System.Diagnostics;
using System.Numerics;
using HybridSdfEngine.Render;

namespace AstralGates;

/// <summary>Compose the debug strip on the scaled frame, keeping the shader's history clean.</summary>
internal sealed class ConsoleRenderer : IDisposable
{
    private readonly ConsoleDisplay _display;
    private readonly DebugOverlay _overlay = new();
    private Vector3[]? _scene;

    public ConsoleRenderer() => _display = new ConsoleDisplay();
    internal ConsoleRenderer(Stream output) => _display = new ConsoleDisplay(output);

    public OutputTiming Present(int width, int height, Shader shader, Vector3[]? pixels,
        bool input, DebugMenu menu, FrameTiming timing)
    {
        long start = Stopwatch.GetTimestamp();
        bool changed = _overlay.Update(width, height, shader, input, menu, timing);
        if (pixels is null && !changed) return default;
        _scene = pixels ?? _scene;
        if (_scene is null) return default;

        _display.ColoredGraphic(shader.ResolutionX, shader.ResolutionY, _scene, width, height);
        if (_overlay.Height > 0)
            _display.OverlayRgb(0, height - _overlay.Height, width, _overlay.Height, _overlay.Pixels);
        _display.Render();
        double total = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return new(total - _display.LastWriteMs, _display.LastWriteMs, _display.LastBytesWritten);
    }

    public void Dispose() => _display.Dispose();

    public static (int Width, int Height) GetResolution() =>
        (Math.Max(1, Console.WindowWidth - 1), Math.Max(1, Console.WindowHeight - 1) * 2);
}
