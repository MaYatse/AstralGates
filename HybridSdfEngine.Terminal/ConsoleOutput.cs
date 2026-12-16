using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Render;

namespace HybridSdfEngine.Terminal;

/// <summary>Serial ANSI output. Live writes run off the game thread while the frame is borrowed.</summary>
public sealed class ConsoleOutput : IFrameOutput, IDisposable
{
    private readonly ConsoleDisplay _display;
    private readonly (int Width, int Height)? _fixedSize;

    public ConsoleOutput(TerminalOptions options = default) : this(new ConsoleDisplay(), options) { }

    private ConsoleOutput(ConsoleDisplay display, TerminalOptions options)
    {
        _display = display;
        _display.DirtyTiles = options.DirtyTiles;
        _display.Quantize = options.Quantize;
        _display.ColorThreshold = options.ColorThreshold;
    }

    public ConsoleOutput(Stream stream, int width, int height, TerminalOptions options = default)
        : this(new ConsoleDisplay(stream), options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _fixedSize = (width, height);
    }

    public (int Width, int Height) GetResolution() => _fixedSize ?? TerminalSize();

    public static (int Width, int Height) TerminalSize() =>
        (Math.Max(1, Console.WindowWidth - 1), Math.Max(1, Console.WindowHeight - 1) * 2);

    public ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_fixedSize.HasValue) return ValueTask.FromResult(Write(frame));
        return new ValueTask<OutputTiming>(Task.Run(() => Write(frame), cancellationToken));
    }

    private OutputTiming Write(FrameImage frame)
    {
        _display.ColoredGraphic(frame.Width, frame.Height, frame.Pixels.Span, frame.Width, frame.Height);
        _display.Render();
        return new OutputTiming(0, _display.LastWriteMs, _display.LastBytesWritten);
    }

    public void Dispose() => _display.Dispose();
}
