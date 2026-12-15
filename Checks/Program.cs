using AstralGates.Checks;

GeometryChecks.Run();
LightingChecks.Run();
new RenderChecks().Run();
OverlayChecks.Run();
if (args.Contains("--bench")) Benchmarks.Run();
