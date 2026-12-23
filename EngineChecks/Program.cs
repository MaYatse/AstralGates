using EngineChecks;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;

// This executable references only the engine. No terminal, window, FFmpeg or system input.
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var output = new SlowOutput();
var game = new ProbeGame(output);
await game.RunAsync(output, cancellationToken: timeout.Token);
if (!game.Stopped || output.Frames != 2 || game.UpdatesDuringWrite < 3)
    throw new InvalidOperationException("The fixed-step world stopped behind a slow device.");
Console.WriteLine("Independent game: lifecycle, fixed steps, overlay and slow output passed.");

var renderer = new FrameRenderer(game.Pipeline);
var preview = new RgbaOutput(24, 16);
var settings = new RenderSettings(30) { ScalePercent = 50 };
var result = await renderer.RenderToAsync(settings, preview, SceneChanges.All);
if (result?.Output.Bytes != 24 * 16 * 4 || renderer.Shader.ResolutionX != 12 || preview.Pixels[3] != 255)
    throw new InvalidOperationException("Preview dimensions, alpha or scaling failed.");
if (await renderer.RenderToAsync(settings, preview, SceneChanges.None) != null)
    throw new InvalidOperationException("A static frame was traced again.");
var second = new RgbaOutput(24, 16);
await renderer.RenderToAsync(settings, second, SceneChanges.None);
if (!preview.Pixels.SequenceEqual(second.Pixels))
    throw new InvalidOperationException("A new device did not receive the cached frame.");
var replacement = new Scene([]);
game.Pipeline.ReplaceScene(replacement);
if (await renderer.RenderToAsync(settings, second, SceneChanges.None) == null)
    throw new InvalidOperationException("A scene replacement did not invalidate the frame.");
Console.WriteLine("Independent game: RGBA preview, scaling, device and scene replacement passed.");

await PipelineChecks.RunAsync(timeout.Token);

PivotChecks.Run();
RelayChecks.Run();
TraceChecks.Run();
TextureChecks.Run();
MaterialPresetChecks.Run();
