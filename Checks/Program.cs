using AstralGates.Checks;

GeometryChecks.Run();
LightingChecks.Run();
new RenderChecks().Run();
MenuChecks.Run();
OverlayChecks.Run();
if (args.Contains("--bench")) Benchmarks.Run();
