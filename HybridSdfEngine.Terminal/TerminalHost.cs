using HybridSdfEngine.Core;
using HybridSdfEngine.Input;

namespace HybridSdfEngine.Terminal;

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
    public static async Task RunAsync(Game game)
    {
        using var display = new ConsoleOutput();
        await using var input = new TerminalInput();
        using var cancellation = new CancellationTokenSource();
        void OnCancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += OnCancel;
        try { await game.RunAsync(display, input, cancellation.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Ctrl+C is a normal exit for the terminal host.
        }
        finally { Console.CancelKeyPress -= OnCancel; }
    }
}
