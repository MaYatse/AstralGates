using System.Runtime.InteropServices;
using System.Security.Cryptography;
using HybridSdfEngine.SDF;

namespace AstralGates.Checks;

/// <summary>Stable inputs and pre-overlay float RGB fingerprints for comparisons across revisions.</summary>
internal static class FrameReplay
{
    internal static void Run(bool print)
    {
        foreach (var mode in new[] { RenderMode.Realtime, RenderMode.Bsdf })
        {
            var first = Capture(mode);
            var second = Capture(mode);
            if (!first.SequenceEqual(second)) throw new InvalidOperationException($"Unstable {mode} frame.");
            if (print) foreach (string line in first) Console.WriteLine(line);
        }
        Console.WriteLine("Fixed camera, motion, resize and paused BSDF replay passed.");
    }

    private static List<string> Capture(RenderMode mode)
    {
        var demo = new DemoScene { Time = 3, Angle = 10 };
        demo.Update(0);
        var pipeline = new RenderPipeline(demo);
        pipeline.Renderer.Seed = 12345;
        var settings = new RenderSettings();
        if (mode == RenderMode.Bsdf) settings.ToggleMode();
        else demo.BakeEnvironment(pipeline.RealtimeRenderer, 8, 8);
        var renderer = new FrameRenderer(pipeline);
        var hashes = new List<string>();
        foreach (int width in new[] { 160, 320, 640 })
        {
            int height = width * 9 / 16;
            void Record(string name, SceneChanges change = SceneChanges.None)
            {
                var pixels = renderer.Render(settings, width, height, change);
                if (pixels?.Length != width * height) throw new InvalidOperationException("Missing replay frame.");
                var bytes = MemoryMarshal.AsBytes(pixels.AsSpan());
                hashes.Add($"{mode} {width}x{height} {name} {Convert.ToHexString(SHA256.HashData(bytes))}");
            }

            pipeline.Camera.SetRotation(0, 0);
            Record("static");
            if (renderer.Render(settings, width, height, SceneChanges.None) != null)
                throw new InvalidOperationException("Static frame was traced twice.");
            demo.Update(1f / 60);
            pipeline.Camera.SetRotation(0.06f, -0.02f);
            Record("moving", SceneChanges.Transform);
            if (mode != RenderMode.Bsdf) continue;

            settings.ToggleProgressive();
            Record("paused-1");
            Record("paused-2");
            if (renderer.Shader.AccumulatedFrames != 2 || pipeline.Renderer.Seed != 12345)
                throw new InvalidOperationException("Unexpected replay history.");
            settings.TogglePause();
        }
        return hashes;
    }
}
