using AstralGates.Checks;

if (args.Contains("--compare"))
{
    await FrameBenchmarks.CompareAsync(args.Contains("--quick"), args.Contains("--free"));
    return;
}
if (args.Contains("--terminal"))
{
    await FrameBenchmarks.TerminalAsync(args.Contains("--colors"));
    return;
}
if (args.Contains("--colors"))
{
    await TerminalChecks.RunAsync();
    await FrameBenchmarks.CompareColorsAsync();
    return;
}
if (args.Contains("--lxui"))
{
    if (OperatingSystem.IsWindows())
    {
        var ui = new Thread(FrameBenchmarks.Lxui);
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
    }
    else FrameBenchmarks.Lxui();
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
EffectChecks.Run();
MenuChecks.Run();
await OverlayChecks.RunAsync();
await TerminalChecks.RunAsync();
await OutputChecks.RunAsync();
await GameChecks.RunAsync();
FrameReplay.Run(print: false);
if (args.Contains("--bench"))
{
    Benchmarks.Run();
    await FrameBenchmarks.RunAsync();
}
