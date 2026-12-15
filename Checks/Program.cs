using AstralGates.Checks;

if (args.Contains("--terminal"))
{
    await FrameBenchmarks.TerminalAsync();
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
await OverlayChecks.RunAsync();
await OutputChecks.RunAsync();
await GameChecks.RunAsync();
FrameReplay.Run(print: false);
if (args.Contains("--bench"))
{
    Benchmarks.Run();
    await FrameBenchmarks.RunAsync();
}
