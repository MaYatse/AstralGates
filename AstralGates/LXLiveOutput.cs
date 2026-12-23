using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Input;
using HybridSdfEngine.Render;
using LX;
using System.Diagnostics;

namespace AstralGates;

/// <summary>The game writes RGBA on its worker. Only the LXUI thread creates or releases images.</summary>
internal sealed class LXLiveOutput(int width, int height) : IFrameOutput
{
    private readonly RgbaOutput _rgba = new(width, height);
    private TaskCompletionSource? _pending;

    public (int Width, int Height) GetResolution() => (width, height);

    public async ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
    {
        var timing = await _rgba.PresentAsync(frame, cancellationToken).ConfigureAwait(false);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        long start = Stopwatch.GetTimestamp();
        Volatile.Write(ref _pending, ready);
        await ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return timing with { WriteMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds };
    }

    private void Show(PictureBox view)
    {
        var ready = Interlocked.Exchange(ref _pending, null);
        if (ready is null) return;
        try
        {
            var previous = view.Image;
            view.Image = Image.LoadFromRGBA(width, height, _rgba.Pixels);
            previous.Dispose();
            ready.SetResult();
        }
        catch (Exception error) { ready.SetException(error); }
    }

    internal static async Task PlayAsync(IFrameOutput output, CancellationToken token)
    {
        await using var input = new SharpHookInputSource();
        await new AstralGatesGame().RunAsync(output, input, token).ConfigureAwait(false);
    }

    internal static void Run(int width, int height, Func<IFrameOutput, CancellationToken, Task> play,
        string title = "AstralGates · Realtime")
    {
        using var stop = new CancellationTokenSource();
        var output = new LXLiveOutput(width, height);
        PictureBox? view = null;
        Task game = Task.CompletedTask;
        void Open()
        {
            Window.Title = title;
            Window.Size = new SizeF(Math.Max(width, 480), Math.Max(height, 270));
            view = new PictureBox(Image.LoadFromRGBA(width, height, output._rgba.Pixels)) { ImageAlignment = Alignment.Zoom };
            view.AddToRoot(Alignment.Fill);
            // Start the session on the LXUI thread. The first asynchronous presentation yields to its timer.
            game = play(output, stop.Token);
            var timer = view.StartTimer(4, null);
            timer.Tick += (_, _) =>
            {
                output.Show(view);
                if (game.IsCompleted) App.Exit();
            };
        }

        App.OnRun += Open;
        try { App.Run(); }
        finally
        {
            App.OnRun -= Open;
            stop.Cancel();
            view?.Image.Dispose();
            try { game.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // Closing the window cancels an outstanding presentation.
            }
        }
    }
}
