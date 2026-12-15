using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;
using System.Numerics;

namespace AstralGates.Checks;

internal static class AdaptiveChecks
{
    internal static void Run()
    {
        CheckMask();
        CheckContrast();
        CheckTracer();
        CheckThinLine();
        CheckMotion();
    }

    private static void CheckMask()
    {
        var sphere = new SdfSphere(Vector3.Zero, 1);
        var flat = new SurfaceGuide(1, Vector3.UnitZ, Vector3.One, sphere, false);
        foreach (var right in new[] { flat, flat with { Depth = 2 }, flat with { Normal = Vector3.UnitX },
                     flat with { Object = null } })
        {
            var shader = new Shader(10, 4, (_, _) => Vector3.One,
                (p, _) => new(Vector3.Zero, default, p.X < 5 ? flat : right));
            var first = shader.RenderWithGammaAdaptive(3).ToArray();
            int edges = right == flat ? 0 : 8;
            if (shader.LastAdaptive.Candidates != edges || first.Count(v => v.X > 0) != Math.Min(edges, 3))
                throw new InvalidOperationException("Bad edge mask or pixel budget.");
            if (!first.SequenceEqual(shader.RenderWithGammaAdaptive(3)))
                throw new InvalidOperationException("Unstable adaptive mask.");
        }
    }

    private static void CheckContrast()
    {
        static Vector3 Edge(Vector2 p, Vector2 _) => p.X > 4.1f ? Vector3.One : Vector3.Zero;
        var shader = new Shader(10, 4, Edge, (p, r) => new(Edge(p, r), default, default));
        var center = shader.RenderWithGamma().ToArray();
        var reference = shader.RenderWithGammaSsaa4().ToArray();
        if (center.SequenceEqual(reference) || !center.SequenceEqual(shader.RenderWithGammaAdaptive(0)))
            throw new InvalidOperationException("Bad zero-budget fallback.");
        var refined = shader.RenderWithGammaAdaptive(8);
        if (shader.LastAdaptive.Refined != 8 || !reference.SequenceEqual(refined))
            throw new InvalidOperationException("Luminance edge does not match the SSAA reference.");
    }

    private static void CheckTracer()
    {
        var scene = new Scene([new SdfTorus(new Vector3(0, 0, 5), 2, 0.5f)], lights: null);
        var pipeline = new RenderPipeline(scene, new Camera()) { Mode = RenderMode.Realtime };
        using var counters = new TraceCounters();
        pipeline.Renderer.Tracer.Counters = counters;
        var shader = new Shader(32, 24, pipeline.RenderPixel, pipeline.RenderSample);
        using var frame = pipeline.PrepareFrame();
        shader.RenderWithGammaAdaptive(12);
        var totals = counters.Totals();
        if (totals.Primary != 32 * 24 + 4 * shader.LastAdaptive.Refined || totals.SdfSteps <= 0)
            throw new InvalidOperationException("Incorrect trace counters.");
    }

    private static void CheckThinLine()
    {
        // A center-only pass can miss an isolated stripe located between all sample centers.
        static Vector3 Stripe(Vector2 p, Vector2 _) => Math.Abs(p.X - 8.25f) < 0.08f ? Vector3.One : Vector3.Zero;
        var shader = new Shader(16, 8, Stripe, (p, r) => new(Stripe(p, r), default, default));
        var aa = shader.RenderWithGammaAdaptive(128).ToArray();
        var reference = shader.RenderWithGammaSsaa4();
        if (reference.Count(v => v.X > 0) != 8) throw new InvalidOperationException("Unexpected subpixel reference.");
        int missed = reference.Zip(aa).Count(v => v.First.X > 0 && v.Second.X == 0);
        Console.WriteLine($"Subpixel stripe, 16x8: missed {missed} pixels vs 4x (no center hit).");
    }

    private static void CheckMotion()
    {
        const int width = 160, height = 90, frames = 10;
        var demo = new DemoScene { Time = 7.5f, Angle = 10 };
        var pipeline = new RenderPipeline(demo) { Mode = RenderMode.Realtime };
        demo.Update(0);
        demo.BakeEnvironment(pipeline.RealtimeRenderer, 8, 8);
        var shader = new Shader(width, height, pipeline.RenderPixel, pipeline.RenderSample);
        var single = new ErrorSeries(width * height);
        var two = new ErrorSeries(width * height);
        var adaptive = new ErrorSeries(width * height);
        var reduced = new ErrorSeries(width * height);
        for (int i = 0; i < frames; i++)
        {
            demo.Update(1f / 60);
            pipeline.Camera.SetRotation(i * 0.002f, 0);
            using var frame = pipeline.PrepareFrame(SceneChanges.Transform);
            var reference = shader.RenderWithGammaSsaa4().ToArray();
            single.Add(shader.RenderWithGamma(), reference);
            two.Add(shader.RenderWithGammaSsaa2(), reference);
            adaptive.Add(shader.RenderWithGammaAdaptive(width * height * FrameBudget.MaxAdaptivePercent / 100), reference);
            reduced.Add(shader.RenderWithGammaAdaptive(width * height * 2 / 100), reference);
        }
        Console.WriteLine($"Glass, highlights and floor vs 4x, RGB MAE / temporal MAE: 1x {single}, 2x {two}, adaptive {FrameBudget.MaxAdaptivePercent}% {adaptive}, 2% {reduced}.");
        if (adaptive.Error >= single.Error || adaptive.Temporal >= single.Temporal)
            throw new InvalidOperationException("Adaptive AA did not improve the moving demo.");
    }

    private sealed class ErrorSeries(int count)
    {
        private readonly Vector3[] _previous = new Vector3[count];
        private int _frames;
        public double Error { get; private set; }
        public double Temporal { get; private set; }

        public void Add(Vector3[] pixels, Vector3[] reference)
        {
            for (int i = 0; i < pixels.Length; ++i)
            {
                var error = pixels[i] - reference[i];
                if (!float.IsFinite(error.LengthSquared())) throw new InvalidOperationException("Invalid adaptive pixel.");
                Error += Vector3.Dot(Vector3.Abs(error), Vector3.One);
                if (_frames > 0) Temporal += Vector3.Dot(Vector3.Abs(error - _previous[i]), Vector3.One);
                _previous[i] = error;
            }
            _frames++;
        }

        public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{Error / (3 * count * _frames):F5}/{Temporal / (3 * count * (_frames - 1)):F5}");
    }
}
