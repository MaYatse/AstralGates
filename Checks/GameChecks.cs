using HybridSdfEngine.Input;

namespace AstralGates.Checks;

internal static class GameChecks
{
    internal static async Task RunAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var input = new MenuInput();
        var output = new FirstFrame(timeout);
        var game = new AstralGatesGame();
        try { await game.RunAsync(output, input, timeout.Token); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            // The test output requests a normal stop after the first frame.
        }

        if (!input.Started || !output.MenuVisible || game.Settings.Mode != RenderMode.Realtime)
            throw new InvalidOperationException("The game did not start in Realtime with the requested menu.");
        Console.WriteLine("AstralGates startup, input, menu and cancellation passed without a system hook.");
    }

    private sealed class MenuInput : IInputSource
    {
        private readonly InputState _state = new();
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Started { get; private set; }
        public Task Completion => _completion.Task;

        public Task StartAsync()
        {
            Started = true;
            _state.SetKey(InputKey.F2, true);
            _state.SetKey(InputKey.F2, false);
            return Task.CompletedTask;
        }

        public InputFrame ReadFrame() => _state.ReadFrame();

        public ValueTask DisposeAsync()
        {
            _completion.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FirstFrame(CancellationTokenSource stop) : IFrameOutput
    {
        public bool MenuVisible { get; private set; }
        public (int Width, int Height) GetResolution() => (160, 90);

        public ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
        {
            var highlight = new System.Numerics.Vector3(255, 202, 104) / 255f;
            MenuVisible = frame.Pixels.Span.Contains(highlight);
            stop.Cancel();
            return ValueTask.FromResult(default(OutputTiming));
        }
    }
}
