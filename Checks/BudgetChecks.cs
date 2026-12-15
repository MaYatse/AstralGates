using HybridSdfEngine.Input;
using HybridSdfEngine.SDF;

namespace AstralGates.Checks;

internal static class BudgetChecks
{
    internal static void Run()
    {
        CheckPolicy();
        CheckWindow();
        CheckQueue();
        CheckMenu();
        Console.WriteLine("Frame budget, output backpressure, rolling P95 and adaptive menu passed.");
    }

    private static void Repeat(RenderSettings settings, FrameCost cost, int frames)
    {
        for (int i = 0; i < frames; ++i) settings.Observe(cost);
    }

    private static void CheckPolicy()
    {
        var settings = new RenderSettings();
        var cpu = new FrameCost(1, 0, 18, new(1, 0, 12), 20);
        var output = new FrameCost(1, 0, 2, new(1, 16, 20000), 20);
        var cheap = new FrameCost(1, 0, 6, new(1, 0, 12), 8);

        Repeat(settings, cpu, 16);
        if (settings.ScalePercent != 100) throw new InvalidOperationException("Manual quality changed.");
        settings.ToggleAutoScale();
        Repeat(settings, output, 4);
        if (settings.ScalePercent != 100 || settings.Budget.SendInterval < 2)
            throw new InvalidOperationException("Blocked output decreased resolution.");
        Repeat(settings, cheap, 16);
        if (settings.Budget.SendInterval != 1) throw new InvalidOperationException("Output rate did not recover.");

        Repeat(settings, cpu, 3);
        if (settings.ScalePercent != 100) throw new InvalidOperationException("A short spike reduced quality.");
        settings.Observe(cpu);
        Repeat(settings, cheap, 15);
        if (settings.ScalePercent != 95) throw new InvalidOperationException("Unstable quality hysteresis.");
        settings.Observe(cheap);
        if (settings.ScalePercent != 100) throw new InvalidOperationException("Failed to restore resolution.");
        Repeat(settings, new FrameCost(3, 1, 12, new(1, 0, 20), 17), 4);
        if (settings.ScalePercent != 95) throw new InvalidOperationException("Frame overhead was ignored.");
        settings.ToggleMode();
        settings.ToggleProgressive();
        Repeat(settings, cpu, 12);
        if (settings.ScalePercent != 95) throw new InvalidOperationException("Accumulation changed resolution.");
    }

    private static void CheckWindow()
    {
        var stats = new FrameStatistics();
        var queue = new FrameQueue();
        for (int i = 0; i < FrameStatistics.Window; i++) stats.Record(new(0, 0, 1, default, i < 7 ? 23 : 8));
        stats.Refresh(1, queue);
        if (stats.Timing.OverBudget != 7 || stats.Timing.P95Ms < 22) throw new InvalidOperationException("P95 rank.");
        stats.Record(new(0, 0, 1, default, 8));
        stats.Refresh(1.5, queue);
        if (stats.Timing.OverBudget != 6 || stats.Timing.P95Ms > 9) throw new InvalidOperationException("Stale tail.");
        stats.Refresh(10, queue);
        if (stats.Timing.Fps != 0 || stats.Timing.OverBudget != 6 || stats.Timing.Count != FrameStatistics.Window)
            throw new InvalidOperationException("Paused wall time counted as a slow frame.");
    }

    private static void CheckQueue()
    {
        var queue = new FrameQueue();
        SceneChanges changes = SceneChanges.Transform;
        if (!queue.TryTake(0, 2, ref changes)) throw new InvalidOperationException("First frame delayed.");
        changes = SceneChanges.Lighting;
        if (queue.TryTake(10, 2, ref changes) || queue.Depth != 1) throw new InvalidOperationException("No throttling.");
        changes = SceneChanges.Transform;
        if (queue.TryTake(20, 2, ref changes) || queue.Dropped != 1) throw new InvalidOperationException("Drop count.");
        var stats = new FrameStatistics();
        stats.Refresh(1, queue);
        if (stats.Timing.Dropped != 1 || stats.Timing.QueueDepth != 1)
            throw new InvalidOperationException("Pending update missing from statistics.");
        changes = SceneChanges.None;
        if (!queue.TryTake(34, 2, ref changes) || queue.Depth != 0 ||
            changes != (SceneChanges.Lighting | SceneChanges.Transform))
            throw new InvalidOperationException("Lost pending update.");
        changes = SceneChanges.Transform;
        queue.TryTake(60, 1, ref changes, skippedUpdates: 2);
        stats.Refresh(1.5, queue);
        if (stats.Timing.Dropped != 2 || stats.Timing.QueueDepth != 0)
            throw new InvalidOperationException("Missed or duplicated skipped updates.");
    }

    private static void CheckMenu()
    {
        var menu = new DebugMenu();
        var input = new InputState();
        foreach (var key in new[] { InputKey.F2, InputKey.Down, InputKey.Enter, InputKey.Enter, InputKey.Enter })
        {
            input.SetKey(key, true);
            input.SetKey(key, false);
            menu.HandleInput(input.ReadFrame());
        }
        var settings = menu.Settings;
        if (!settings.AdaptiveSsaa) throw new InvalidOperationException("Missing adaptive SSAA.");
        settings.ToggleAutoScale();
        int cap = settings.Budget.AdaptivePercent;
        Repeat(settings, new(0, 0, 20, default, 20), 4);
        if (settings.Budget.AdaptivePercent >= cap || settings.ScalePercent != 100)
            throw new InvalidOperationException("Adaptive AA exceeded its ray budget.");
        settings.ToggleMode();
        if (settings.AdaptiveSsaa || settings.Ssaa != 0) throw new InvalidOperationException("Adaptive AA leaked into BSDF.");
    }
}
