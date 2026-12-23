using HybridSdfEngine.Materials;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Tracing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace AstralGates.Checks;

internal static partial class FrameBenchmarks
{
    // Reference images and verification renders are never included in the measured interval.
    private sealed class GlassMask : IRenderPass
    {
        public string Name => "GlassMask";
        public FrameBuffers Inputs => FrameBuffers.Surface;
        public FrameBuffers Outputs => FrameBuffers.None;
        public bool[] Pixels { get; private set; } = [];

        public void Execute(FrameContext frame)
        {
            Pixels = Array.ConvertAll(frame.Surface, hit => hit.Object?.Material is DielectricMaterial);
        }
    }

    private sealed record Reference(Vector3[] Pixels, bool[] Glass);
    private readonly record struct Errors(double Rgb, double? Glass);

    private static Reference ReferenceFrame(Workload scene, int frame)
    {
        var world = scene.Create();
        for (int i = 0; i <= frame; i++) world.Update(i);
        var mask = new GlassMask();
        var profile = new RenderProfileBuilder().Before("Gamma", mask).Build();
        var renderer = new FrameRenderer(world.Pipeline, profile);
        var settings = new RenderSettings { AntiAliasing = AntiAliasing.Ssaa4 };
        var pixels = renderer.Render(settings, scene.Width, scene.Height, SceneChanges.All)!;
        return new(pixels, mask.Pixels);
    }

    private static Errors CompareImage(Reference reference, Workload scene, FrameRenderer renderer)
    {
        int width = renderer.Shader.ResolutionX, height = renderer.Shader.ResolutionY;
        var pixels = renderer.LastImage.Span;
        double total = 0, glass = 0;
        int count = 0;
        for (int y = 0; y < scene.Height; y++)
        {
            int row = y * height / scene.Height * width;
            for (int x = 0; x < scene.Width; x++)
            {
                int i = y * scene.Width + x;
                // Same nearest-neighbour scaling as Canvas, before overlay and ANSI encoding.
                var delta = Vector3.Abs(pixels[row + x * width / scene.Width] - reference.Pixels[i]);
                double error = (delta.X + delta.Y + delta.Z) / 3;
                if (!double.IsFinite(error)) throw new InvalidOperationException("Non-finite comparison pixel.");
                total += error;
                if (!reference.Glass[i]) continue;
                count++;
                glass += error;
            }
        }
        return new(total / reference.Pixels.Length, count == 0 ? null : glass / count);
    }

    private static string Fingerprint(FrameRenderer renderer) =>
        Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(renderer.LastImage.Span)));

    private static TraceSnapshot Counts(TraceSnapshot stats) =>
        stats with { IntersectionMs = 0, ShadowMs = 0, MaterialMs = 0 };

    private static void VerifyFixed(Trial trial, TraceSnapshot? original, string hash)
    {
        var scene = trial.Scene;
        var world = scene.Create();
        var renderer = new FrameRenderer(world.Pipeline);
        // Replay updates and refits so the BVH topology matches even when objects have moved.
        int last = trial.Skip + trial.Count - 1;
        for (int i = 0; i < last; i++)
        {
            var changes = world.Update(i);
            using var frame = world.Pipeline.PrepareFrame(changes);
        }
        using var counters = original.HasValue ? new TraceCounters() : null;
        world.Pipeline.Renderer.Tracer.Counters = counters;
        var settings = new RenderSettings { AntiAliasing = trial.Aa };
        renderer.Render(settings, scene.Width, scene.Height, world.Update(last));
        var repeat = counters?.Snapshot();
        if (Fingerprint(renderer) != hash ||
            (original.HasValue && Counts(original.Value) != Counts(repeat!.Value)))
            throw new InvalidOperationException($"Changed RGB or ray counts on replay of {scene.Name}/{trial.Profile}.");
    }
}
