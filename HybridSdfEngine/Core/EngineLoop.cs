using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Input;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using System.Diagnostics;

namespace HybridSdfEngine.Core;

/// <summary>One writer to the world. Simulation can advance while a device consumes finished pixels.</summary>
internal sealed class EngineLoop(Game game, IFrameOutput output, IInputSource? input)
{
    private readonly IFramePipeline _renderer = game.Frames;
    private readonly FrameQueue _queue = new(game.Settings.Budget.TargetMs);
    private readonly FrameStatistics _stats = new(game.Settings.Budget.TargetMs);
    private readonly double _step = 1d / game.UpdateRate;
    private readonly Stopwatch _clock = new();
    private double _lastTime, _accumulated;
    private long _tick;

    public async Task RunAsync(CancellationToken token)
    {
        _clock.Start();
        while (!game.Exiting && !token.IsCancellationRequested)
        {
            long start = Stopwatch.GetTimestamp();
            if (input?.Completion.IsCompleted == true)
            {
                await input.Completion.ConfigureAwait(false);
                throw new InvalidOperationException("The input source stopped unexpectedly.");
            }

            Advance();
            if (game.Exiting) break;
            double now = _clock.Elapsed.TotalSeconds;
            _stats.Refresh(now, _queue, output as IOutputQueue);
            game.Timing = _stats.Timing;
            int interval = game.Paused ? 0 : game.Settings.Budget.SendInterval;
            if (!_queue.TryTake(now * 1000, interval, out var changes))
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                continue;
            }

            double updateMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            await RenderAsync(changes, updateMs, token).ConfigureAwait(false);
        }
    }

    private async ValueTask RenderAsync(SceneChanges changes, double updateMs, CancellationToken token)
    {
        var cost = await PresentAsync(changes, updateMs, token).ConfigureAwait(false);
        if (cost.HasValue)
        {
            _stats.Record(cost.Value);
            if (!game.Paused) game.Settings.Observe(cost.Value);
        }
        else if (!game.Exiting)
            await Task.Delay(game.Paused ? 8 : 1, token).ConfigureAwait(false);
    }

    private async ValueTask<FrameCost?> PresentAsync(SceneChanges changes, double updateMs, CancellationToken token)
    {
        var pending = _renderer.RenderToAsync(game.Settings, output, changes, game, updateMs, token);
        if (pending.IsCompleted) return await pending.ConfigureAwait(false);
        return await WaitForOutputAsync(pending.AsTask(), token).ConfigureAwait(false);
    }

    private async Task<FrameCost?> WaitForOutputAsync(Task<FrameCost?> pending, CancellationToken token)
    {
        FrameCost? cost;
        try
        {
            while (!pending.IsCompleted && !game.Exiting && !token.IsCancellationRequested)
            {
                double remaining = _step - _accumulated - (_clock.Elapsed.TotalSeconds - _lastTime);
                if (remaining > 0)
                    await Task.WhenAny(pending, Task.Delay(Math.Max(1, (int)Math.Ceiling(remaining * 1000)), token))
                        .ConfigureAwait(false);
                if (!pending.IsCompleted && !token.IsCancellationRequested) Advance();
            }
        }
        finally
        {
            // The caller can safely dispose the device even after an exception in input or simulation.
            cost = await pending.ConfigureAwait(false);
        }
        return cost;
    }

    private void Advance()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double delta = Math.Min(now - _lastTime, 0.1);
        _lastTime = now;
        if (input != null) game.HandleInput(input.ReadFrame(), (float)delta);
        _accumulated = game.Paused ? 0 : _accumulated + delta;
        while (_accumulated >= _step && !game.Exiting)
        {
            _accumulated -= _step;
            _tick++;
            _queue.Enqueue(game.Update(new GameTime((float)_step, _tick * _step, _tick)));
        }
    }
}
