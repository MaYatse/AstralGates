using HybridSdfEngine.Input;
using HybridSdfEngine.SDF;

namespace AstralGates.Checks;

internal static class BudgetChecks
{
    internal static void Run()
    {
        CheckPolicy();
        CheckDecisionLog();
        CheckWindow();
        CheckQueue();
        CheckCadence();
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
        settings.AutoScale = true;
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
        settings.Mode = RenderMode.Bsdf;
        settings.Progressive = true;
        Repeat(settings, cpu, 12);
        if (settings.ScalePercent != 95) throw new InvalidOperationException("Accumulation changed resolution.");
    }

    private static void CheckDecisionLog()
    {
        var settings = new RenderSettings { AntiAliasing = AntiAliasing.Adaptive, AutoScale = true };
        var cpu = new FrameCost(1, 0, 18, new(1, 0, 12), 20);
        var budget = settings.Budget;
        Repeat(settings, cpu, 4);
        if (budget.LastDecision != BudgetDecision.ReducePass || budget.DecisionPass != "$adaptive")
            throw new InvalidOperationException("Missing adaptive trial.");
        Repeat(settings, cpu, 4);
        if (budget.LastDecision != BudgetDecision.TrialReverted || budget.AdaptivePercent != 10)
            throw new InvalidOperationException("Missing adaptive rollback.");
        Repeat(settings, new FrameCost(1, 0, 1, new(1, 20, 12), 23), 4);
        if (budget.LastDecision != BudgetDecision.SlowOutput || budget.DecisionPass != null)
            throw new InvalidOperationException("Unexpected control for slow output.");
        settings.AutoScale = false;
        if (budget.LastDecision != BudgetDecision.None) throw new InvalidOperationException("Stale decision.");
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
        queue.Enqueue(SceneChanges.Transform);
        if (!queue.TryTake(0, 2, out _)) throw new InvalidOperationException("First frame delayed.");
        queue.Enqueue(SceneChanges.Lighting);
        if (queue.TryTake(10, 2, out _) || queue.Depth != 1) throw new InvalidOperationException("No throttling.");
        queue.Enqueue(SceneChanges.Transform);
        if (queue.TryTake(20, 2, out _) || queue.Dropped != 1) throw new InvalidOperationException("Drop count.");
        var stats = new FrameStatistics();
        stats.Refresh(1, queue);
        if (stats.Timing.Dropped != 1 || stats.Timing.QueueDepth != 1)
            throw new InvalidOperationException("Pending update missing from statistics.");
        if (!queue.TryTake(34, 2, out var changes) || queue.Depth != 0 ||
            changes != (SceneChanges.Lighting | SceneChanges.Transform))
            throw new InvalidOperationException("Lost pending update.");
        for (int i = 0; i < 3; i++) queue.Enqueue(SceneChanges.Transform);
        if (!queue.TryTake(60, 1, out _)) throw new InvalidOperationException("Throttled after recovery.");
        stats.Refresh(1.5, queue);
        if (stats.Timing.Dropped != 2 || stats.Timing.QueueDepth != 0)
            throw new InvalidOperationException("Missed or duplicated skipped updates.");
    }

    private static void CheckCadence()
    {
        var budget = new FrameBudget(30);
        var queue = new FrameQueue(budget.TargetMs);
        int presented = 0;
        for (int tick = 0; tick < 120; tick++)
        {
            queue.Enqueue(SceneChanges.Transform);
            if (queue.TryTake(Math.Ceiling(tick * 1000d / 120), 1, out _)) presented++;
        }
        if (presented != 30 || queue.Dropped + presented + queue.Depth != 120)
            throw new InvalidOperationException("Simulation and output frequencies are coupled.");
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
        input.SetKey(InputKey.Enter, true);
        input.SetKey(InputKey.Enter, false);
        menu.HandleInput(input.ReadFrame());
        if (settings.AntiAliasing != AntiAliasing.Smaa) throw new InvalidOperationException("Missing SMAA.");
        settings.AntiAliasing = AntiAliasing.Adaptive;
        settings.AutoScale = true;
        int cap = settings.Budget.AdaptivePercent;
        Repeat(settings, new(0, 0, 20, default, 20), 4);
        if (settings.Budget.AdaptivePercent >= cap || settings.ScalePercent != 100)
            throw new InvalidOperationException("Adaptive AA exceeded its ray budget.");
        settings.Mode = RenderMode.Bsdf;
        if (settings.AdaptiveSsaa || settings.Ssaa != 0) throw new InvalidOperationException("Adaptive AA leaked into BSDF.");
    }
}
