using System.Diagnostics;
using HybridSdfEngine.Input;
using HybridSdfEngine.SDF;
using AstralGates.Input;

namespace AstralGates;

internal sealed class GameLoop
{
    public async Task Start()
    {
        using var display = new ConsoleRenderer();
        using var cancellation = new CancellationTokenSource();
        void OnCancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += OnCancel;
        try
        {
            await using IInputSource input = new SharpHookInputSource();
            await input.StartAsync();
            var demo = new DemoScene { Angle = 10f };
            var pipeline = new RenderPipeline(demo);
            var controller = new FlyCameraController(pipeline.Camera);
            demo.Update(0);
            demo.BakeEnvironment(pipeline.RealtimeRenderer);
            var menu = new DebugMenu();
            var settings = menu.Settings;
            var renderer = new FrameRenderer(pipeline);
            var stats = new FrameStatistics();
            var queue = new FrameQueue();
            var time = Stopwatch.StartNew();
            double lastTime = 0, accumulated = 0;
            while (!cancellation.IsCancellationRequested)
            {
                if (input.Completion.IsCompleted)
                {
                    await input.Completion;
                    throw new InvalidOperationException("The input hook stopped unexpectedly.");
                }
                long start = Stopwatch.GetTimestamp();
                var (width, height) = ConsoleRenderer.GetResolution();
                double now = time.Elapsed.TotalSeconds;
                float deltaTime = (float)Math.Min(now - lastTime, 0.1);
                lastTime = now;
                var inputFrame = input.ReadFrame();
                if (!menu.HandleInput(inputFrame)) controller.Update(inputFrame, deltaTime);
                var changes = AdvanceScene(demo, deltaTime, settings.Paused, ref accumulated, out int skipped);
                stats.Refresh(now, queue);
                if (!queue.TryTake(now * 1000, settings.Budget.SendInterval, ref changes, skipped))
                {
                    DrainConsoleInput();
                    await Task.Delay(1);
                    continue;
                }
                double updateMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

                var pixels = renderer.Render(settings, width, height, changes);
                var output = display.Present(width, height, renderer.Shader, pixels, controller.Enabled, menu, stats.Timing);
                DrainConsoleInput();
                if (pixels is null)
                {
                    await Task.Delay(settings.Paused ? 8 : 1);
                    continue;
                }

                var cost = new FrameCost(updateMs, renderer.PreparationMs, renderer.RenderMs, output,
                    Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                stats.Record(cost);
                settings.Observe(cost);
            }
        }
        finally { Console.CancelKeyPress -= OnCancel; }
    }

    private static SceneChanges AdvanceScene(DemoScene demo, float dt, bool paused, ref double elapsed, out int skipped)
    {
        const double fixedStep = 1.0 / 60.0;
        skipped = 0;
        elapsed = paused ? 0 : elapsed + dt;
        if (elapsed < fixedStep) return SceneChanges.None;

        int steps = 0;
        while (elapsed >= fixedStep)
        {
            demo.Update((float)fixedStep);
            elapsed -= fixedStep;
            steps++;
        }
        skipped = steps - 1;
        return SceneChanges.Transform;
    }

    private static void DrainConsoleInput()
    {
        if (Console.IsInputRedirected) return;
        while (Console.KeyAvailable) Console.ReadKey(intercept: true);
    }
}
