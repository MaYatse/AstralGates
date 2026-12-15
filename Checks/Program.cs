using AstralGates.Checks;

if (args.Contains("--terminal"))
{
    FrameBenchmarks.Terminal();
    return;
}
if (args.Contains("--frames"))
{
    FrameReplay.Run(print: true);
    return;
}

GeometryChecks.Run();
LightingChecks.Run();
new RenderChecks().Run();
BudgetChecks.Run();
AdaptiveChecks.Run();
MenuChecks.Run();
OverlayChecks.Run();
FrameReplay.Run(print: false);
if (args.Contains("--bench"))
{
    Benchmarks.Run();
    FrameBenchmarks.Run();
}
