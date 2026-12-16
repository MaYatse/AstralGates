using HybridSdfEngine.Core;
using HybridSdfEngine.Render;
using HybridSdfEngine.Input;

namespace HybridSdfEngine.Terminal;

public readonly record struct TerminalOptions(bool DirtyTiles = false, bool Quantize = false,
    byte ColorThreshold = 0, bool Buffered = false)
{
    /// <summary>Optional runtime override for Quantize and ColorThreshold. Called on the submitting thread.</summary>
    public Func<TerminalPalette>? GetPalette { get; init; }
}

public static class TerminalHost
{
    private sealed class TerminalInput : IInputSource
    {
        private readonly SharpHookInputSource _hook = new();
        public Task Completion => _hook.Completion;
        public Task StartAsync() => _hook.StartAsync();
        public ValueTask DisposeAsync() => _hook.DisposeAsync();

        public InputFrame ReadFrame()
        {
            if (!Console.IsInputRedirected)
                while (Console.KeyAvailable) Console.ReadKey(intercept: true);
            return _hook.ReadFrame();
        }
    }

    /// <summary>Runs a console game with global input until the game exits or Ctrl+C is pressed.</summary>
    public static async Task RunAsync(Game game, TerminalOptions options = default)
    {
        using var display = new ConsoleOutput(options);
        await using var buffer = options.Buffered ? new BufferedTerminal(display) : null;
        IFrameOutput output = buffer == null ? display : buffer;
        await using var input = new TerminalInput();
        using var cancellation = new CancellationTokenSource();
        void OnCancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += OnCancel;
        try { await game.RunAsync(output, input, cancellation.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Ctrl+C is a normal exit for the terminal host.
        }
        finally { Console.CancelKeyPress -= OnCancel; }
    }
}
