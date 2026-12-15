using System.Numerics;
using HybridSdfEngine.Input;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;

namespace AstralGates.Checks;

internal sealed class RenderChecks
{
    private readonly RenderSettings _settings = new();
    private readonly InputState _input = new();
    private readonly RenderPipeline _pipeline = new();
    private readonly FrameRenderer _renderer;

    public RenderChecks() => _renderer = new FrameRenderer(_pipeline);

    internal void Run()
    {
        CheckFrameScheduling();
        CheckHistoryReset();
        CheckConvergence();
        CheckAdaptiveSampling();
        CheckDepthTolerance();
        CheckDisplay();
        Console.WriteLine("Frames: input, duplicate suppression, scale, history, adaptive sampling and filtering passed.");
    }

    private void Press(InputKey key)
    {
        _input.SetKey(key, true);
        _input.SetKey(key, false);
        _settings.HandleInput(_input.ReadFrame());
    }

    private Vector3[]? Render(SceneChanges changes = SceneChanges.None) =>
        _renderer.Render(_settings, 67, 37, changes);

    private void CheckFrameScheduling()
    {
        if (Render()?.Length != 67 * 37 || Render() != null) throw new InvalidOperationException("Duplicate frame.");
        if (Render(SceneChanges.Transform) == null) throw new InvalidOperationException("Dropped update.");
        Press(InputKey.F6);
        for (int i = 0; i < 16 * 12; ++i) _settings.Observe(30);
        if (_settings.ScalePercent != 50 || Render()?.Length != 34 * 19) throw new InvalidOperationException("Scale down.");
        for (int i = 0; i < 16 * 12; ++i) _settings.Observe(5);
        if (_settings.ScalePercent != 100 || Render()?.Length != 67 * 37) throw new InvalidOperationException("Scale up.");
        Press(InputKey.F3);
        if (_settings.AutoScale || _settings.ScalePercent != 75) throw new InvalidOperationException("Manual scale.");
    }

    private void CheckHistoryReset()
    {
        Press(InputKey.F5);
        Press(InputKey.F7);
        if (!_settings.Paused || !_settings.Progressive) throw new InvalidOperationException("Static accumulation.");
        uint seed = _pipeline.Renderer.Seed;
        var first = Render()!.ToArray();
        Render();
        if (_renderer.Shader.AccumulatedFrames != 2 || _pipeline.Renderer.Seed != seed)
            throw new InvalidOperationException("Seed leak.");
        if (!first.SequenceEqual(Render(SceneChanges.Lighting)!) || _renderer.Shader.AccumulatedFrames != 1)
            throw new InvalidOperationException("Lighting reset.");
        _pipeline.Camera.Position += Vector3.UnitX;
        if (Render() == null || _renderer.Shader.AccumulatedFrames != 1) throw new InvalidOperationException("Camera reset.");
    }

    private void CheckConvergence()
    {
        Press(InputKey.F2);
        Press(InputKey.F4);
        for (int i = 0; i < 64; ++i)
        {
            var pixels = Render();
            if (pixels is null) break;
            if (pixels.Any(p => !float.IsFinite(p.LengthSquared()))) throw new InvalidOperationException("Invalid progressive result.");
        }
        if (!_renderer.Shader.Converged || Render() != null) throw new InvalidOperationException("No convergence.");
        Press(InputKey.F8);
        if (_settings.Progressive || _settings.Paused || Render() == null || _renderer.Shader.AccumulatedFrames != 0)
            throw new InvalidOperationException("Animation restart.");
    }

    private static void CheckAdaptiveSampling()
    {
        // Constant samples stop at pass eight. Variable samples continue, in linear space.
        int pass = 0, calls = 0;
        var shader = new Shader(2, 1, (p, _) =>
        {
            if (p.X == 0) { Interlocked.Increment(ref calls); return new Vector3(0.25f); }
            return new Vector3(pass % 2);
        });
        for (; pass < 64; ++pass) shader.RenderProgressive();
        if (calls != 8 || MathF.Abs(shader.RenderProgressive()[1].X - MathF.Pow(0.5f, 1f / 2.2f)) > 1e-5f)
            throw new InvalidOperationException("Adaptive sampling or gamma order.");
        shader.SetResolution(1, 2);
        if (shader.Converged || shader.AccumulatedFrames != 0) throw new InvalidOperationException("History resize.");
    }

    private static void CheckDepthTolerance()
    {
        var surface = new SdfSphere(Vector3.Zero, 1);
        var guide = new SurfaceGuide(1, Vector3.UnitZ, Vector3.One, surface, true);
        SurfaceGuide[] guides = [guide, guide with { Depth = 1.01f }];
        Vector3[] source = [Vector3.Zero, Vector3.One];
        var output = new Vector3[2];
        new SpatialDenoiser().Filter(source, guides, output, 2, 1);
        if (output[0].X <= 0) throw new InvalidOperationException("Nearby surfaces were not filtered.");
        new SpatialDenoiser(0).Filter(source, guides, output, 2, 1);
        if (!source.SequenceEqual(output)) throw new InvalidOperationException("Depth edge was blurred.");
    }

    private static void CheckDisplay()
    {
        var demo = new DemoScene();
        var exportPipeline = new RenderPipeline(demo);
        using var output = new MemoryStream();
        using var display = new ConsoleDisplay(output);
        var exported = new Shader(80, 45, exportPipeline.RenderPixel);
        long bytes = 0;
        for (int i = 0; i < 2; i++)
        {
            demo.Update(1f / 25f);
            using var frame = exportPipeline.PrepareFrame(SceneChanges.Transform);
            var pixels = exported.RenderWithGammaSsaa4();
            display.ColoredGraphic(80, 45, pixels, 160, 90);
            display.Render();
            if (output.Length <= bytes || !pixels.Any(v => v.LengthSquared() > 0))
                throw new InvalidOperationException("Missing animated SSAA frame.");
            bytes = output.Length;
            display.ColoredGraphic(80, 45, pixels, 160, 90);
            display.Render();
            if (output.Length != bytes) throw new InvalidOperationException("Wrote unchanged pixels.");
        }
    }
}
