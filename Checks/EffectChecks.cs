using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using System.Numerics;

namespace AstralGates.Checks;

internal static class EffectChecks
{
    private const string Gamma = "Gamma";
    internal static void Run()
    {
        CheckSmaa();
        CheckAmbient();
        CompareAmbient();
        CheckQuality();
        CheckSecondary();
    }

    private sealed class PatternRenderer(bool stripe) : IRayRenderer
    {
        public int Rays;
        public Vector3 RenderRay(Vector3 origin, Vector3 direction)
        {
            Interlocked.Increment(ref Rays);
            float line = (direction.X + 0.6f * direction.Y) / direction.Z * 48;
            bool lit = stripe ? MathF.Abs(line) < 0.65f : line >= 0;
            return lit ? Vector3.One : Vector3.Zero;
        }
        public RaySample RenderRaySample(Vector3 origin, Vector3 direction) => new(RenderRay(origin, direction), default, default);
    }

    private static void CheckSmaa()
    {
        const int count = 64 * 48;
        foreach (bool stripe in new[] { false, true })
        {
            var pattern = new PatternRenderer(stripe);
            var profile = new RenderProfileBuilder().WithRenderer(_ => pattern).Build();
            var renderer = new FrameRenderer(new RenderPipeline(new Scene([]), new Camera()), profile);
            var settings = new RenderSettings();
            Vector3[] Draw(AntiAliasing mode)
            {
                settings.AntiAliasing = mode;
                pattern.Rays = 0;
                var pixels = renderer.Render(settings, 64, 48, SceneChanges.All)!.ToArray();
                if (pattern.Rays != count * Math.Max(1, settings.Ssaa))
                    throw new InvalidOperationException("Unexpected ray count in AA pass.");
                return pixels;
            }
            var reference = Draw(AntiAliasing.Ssaa4);
            var two = Draw(AntiAliasing.Ssaa2);
            var single = Draw(AntiAliasing.Off);
            var aa = Draw(AntiAliasing.Smaa);
            if (!aa.Any(c => c.X is > 0 and < 1) || aa.Any(c => !float.IsFinite(c.X) || c.X < 0 || c.X > 1))
                throw new InvalidOperationException("Invalid morphology result.");
            settings.AntiAliasing = AntiAliasing.Off;
            if (!single.SequenceEqual(renderer.Render(settings, 64, 48, SceneChanges.None)!) || pattern.Rays != count)
                throw new InvalidOperationException("AA toggle retraced or changed the source image.");
            double Error(Vector3[] pixels) => pixels.Zip(reference, (a, b) => Math.Abs(a.X - b.X)).Average();
            Console.WriteLine($"AA {(stripe ? "thin line" : "diagonal")} MAE vs 4x: 1x={Error(single):F5} 2x={Error(two):F5} SMAA={Error(aa):F5}, {count} rays.");
        }
    }

    private sealed class AmbientRenderer : IRayRenderer
    {
        private readonly SdfSphere _surface = new(Vector3.Zero, 1);
        public Vector3 RenderRay(Vector3 origin, Vector3 direction) => Vector3.One;
        public RaySample RenderRaySample(Vector3 origin, Vector3 direction)
        {
            bool near = direction.X < 0;
            var guide = new SurfaceGuide(near ? 1f : 1.15f, near ? Vector3.UnitX : -Vector3.UnitX,
                Vector3.One, _surface, true);
            return new RaySample(Vector3.One, Vector3.UnitY, guide) { DiffuseAmbient = Vector3.UnitX };
        }
    }

    private static void CheckAmbient()
    {
        foreach (var scale in new[] { PassScale.Full, PassScale.Half })
        {
            var profile = new RenderProfileBuilder().WithRenderer(_ => new AmbientRenderer())
                .Before(Gamma, new OcclusionPass(scale)).Before(Gamma, new AmbientCompositePass()).Build();
            var renderer = new FrameRenderer(new RenderPipeline(new Scene([]), new Camera()), profile);
            var pixels = renderer.Render(new RenderSettings(), 17, 9, SceneChanges.All)!;
            int samples = scale == PassScale.Full ? 153 : 45;
            if (renderer.LastPasses[1].BufferBytes != samples * sizeof(float) + 153 * 12 || !pixels.Any(p => p.X < 0.99f) ||
                pixels.Any(p => MathF.Abs(p.Y - 1) + MathF.Abs(p.Z - 1) > 1e-6f))
                throw new InvalidOperationException("AO changed non-ambient radiance or used the wrong scale.");
        }
    }

    private static void CompareAmbient()
    {
        var demo = new DemoScene { IlluminateFloor = true };
        demo.Update(0);
        var pipeline = demo.CreatePipeline();
        var renderer = new FrameRenderer(pipeline);
        var settings = new RenderSettings();
        Vector3[] Draw(PassScale? scale)
        {
            var builder = new RenderProfileBuilder();
            if (scale.HasValue)
                builder.Before(Gamma, new OcclusionPass(scale.Value)).Before(Gamma, new AmbientCompositePass());
            renderer.SetProfile(builder.Build());
            return renderer.Render(settings, 321, 181, SceneChanges.All)!.ToArray();
        }

        demo.BakeEnvironment(pipeline.RealtimeRenderer);
        var reference = Draw(null);
        var full = Draw(PassScale.Full);
        var half = Draw(PassScale.Half);
        int affected = full.Zip(reference, (a, b) => a != b).Count(x => x);
        int upsampled = half.Zip(reference, (a, b) => a != b).Count(x => x);
        float error = half.Zip(full, (a, b) => Vector3.Dot(Vector3.Abs(a - b), Vector3.One) / 3).Average();
        Console.WriteLine($"AO, 321x181: full={affected} half={upsampled} changed pixels, RGB MAE={error:F7}.");
        if (affected == 0 || upsampled == 0 || !float.IsFinite(error))
            throw new InvalidOperationException("Screen occlusion did not alter a lit receiver.");
    }

    private sealed class AdjustablePass : IRenderPass
    {
        public string Name => "Test";
        public FrameBuffers Inputs => FrameBuffers.Linear;
        public FrameBuffers Outputs => FrameBuffers.Linear;
        public int QualityLevels => 3;
        public void Execute(FrameContext frame) => frame.Linear[0] = new Vector3(frame.Quality);
    }

    private static void CheckSecondary()
    {
        var settings = new RenderSettings { AutoScale = true };
        var pipe = new RenderPipeline(new Scene([]), new Camera());
        var renderer = new FrameRenderer(pipe);
        int start = pipe.RealtimeRenderer.MaxSecondaryRays;
        renderer.Render(settings, 8, 8, SceneChanges.All);
        for (int i = 0; i < 4; i++) settings.Observe(new FrameCost(1, 0, 20, default, 21));
        if (settings.Budget.SecondaryReduction != 1 || settings.ScalePercent != 100)
            throw new InvalidOperationException("Expected a secondary ray reduction before resolution.");
        renderer.Render(settings, 8, 8, SceneChanges.None);
        if (pipe.RealtimeRenderer.MaxSecondaryRays != start) throw new InvalidOperationException("A ray limit leaked out of the pass.");
        for (int i = 0; i < 16; i++) settings.Observe(new FrameCost(1, 0, 8, default, 9));
        if (settings.Budget.SecondaryReduction != 0) throw new InvalidOperationException("Secondary rays did not recover.");
    }

    private static void CheckQuality()
    {
        var settings = new RenderSettings { AutoScale = true };
        var pipe = new RenderPipeline(new Scene([]), new Camera());
        pipe.RealtimeRenderer.MaxSecondaryRays = 0;
        var renderer = new FrameRenderer(pipe, new RenderProfileBuilder().Before(Gamma, new AdjustablePass()).Build());
        void Overload()
        {
            renderer.Render(settings, 1, 1, SceneChanges.All);
            for (int i = 0; i < 4; i++) settings.Observe(new FrameCost(1, 0, 20, default, 21));
        }
        Overload();
        Overload();
        if (renderer.LastPasses[1].Quality != 1 || settings.ScalePercent != 100)
            throw new InvalidOperationException("Expected a single pass quality reduction.");
        Overload();
        if (renderer.LastPasses[1].Quality != 2 || settings.ScalePercent != 95)
            throw new InvalidOperationException("No rollback after an ineffective quality trial.");
    }
}
