using HybridSdfEngine.Core;
using HybridSdfEngine.Diagnostics;
using HybridSdfEngine.Graphics;
using HybridSdfEngine.Render;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;
using System.Numerics;

namespace EngineChecks;

internal static class PipelineChecks
{
    private const string Gamma = "Gamma";
    internal static async Task RunAsync(CancellationToken token)
    {
        var whole = new Replacement();
        await new TestGame(whole).RunAsync(new RgbaOutput(4, 4), cancellationToken: token);
        if (!whole.Called) throw new InvalidOperationException("The selected frame pipeline was ignored.");
        CheckValidation();
        CheckFactory();
        CheckHistory();
        Console.WriteLine("Pipeline replacement, validation, depth, factory rebinding and history passed.");
    }

    private sealed class TestGame(IFramePipeline frames)
        : Game(new RenderPipeline(new Scene([]), new Camera()), frames: frames)
    {
        protected override SceneChanges Update(GameTime time)
        {
            Exit();
            return SceneChanges.None;
        }
    }

    private sealed class Replacement : IFramePipeline
    {
        public bool Called { get; private set; }

        public ValueTask<FrameCost?> RenderToAsync(RenderSettings settings, IFrameOutput output,
            SceneChanges changes, IFrameOverlay? overlay = null, double updateMs = 0, CancellationToken cancellationToken = default)
        {
            Called = true;
            return ValueTask.FromResult<FrameCost?>(null);
        }
    }

    private static void CheckValidation()
    {
        static void Reject(RenderProfileBuilder builder, string pass, string input)
        {
            try { builder.Build(); }
            catch (ArgumentException e) when (e.Message.Contains(pass) && e.Message.Contains(input)) { return; }
            throw new InvalidOperationException($"Failed to reject invalid pass {pass} / {input}.");
        }
        Reject(new RenderProfileBuilder().Before(Gamma, new AmbientCompositePass()), "AmbientComposite", "Occlusion");
        Reject(new RenderProfileBuilder().After(Gamma, new DepthPass()), "Depth", "Linear");
        Reject(new RenderProfileBuilder().Disable(Gamma), "SMAA", "Display");
        Reject(new RenderProfileBuilder().Before(Gamma, new GammaPass()), Gamma, "duplicate");
    }

    private sealed class ProbeRenderer(SceneTracer tracer) : IRayRenderer
    {
        private int _calls;
        public int Samples => _calls;
        public Vector3 RenderRay(Vector3 origin, Vector3 direction) => throw new InvalidOperationException("Missing guides.");
        public RaySample RenderRaySample(Vector3 origin, Vector3 direction)
        {
            Interlocked.Increment(ref _calls);
            var hit = tracer.Trace(origin, direction);
            return new RaySample(Vector3.UnitX, default,
                new SurfaceGuide(hit.Dist, Vector3.UnitZ, default, hit.ClosestObject, false));
        }
    }

    private static void CheckFactory()
    {
        var scene = new Scene([new SdfSphere(new(0, 0, 4), 1)]);
        var pipe = new RenderPipeline(scene, new Camera());
        int created = 0;
        var builder = new RenderProfileBuilder().WithRenderer(tracer => { created++; return new ProbeRenderer(tracer); })
            .After("Trace", new DepthPass()).Disable("SMAA");
        var renderer = new FrameRenderer(pipe, builder.Build());
        var settings = new RenderSettings();
        var pixels = renderer.Render(settings, 11, 9, SceneChanges.All)!;
        if (pixels[49].Y <= 0 || pipe.ActiveRenderer is not ProbeRenderer { Samples: 99 })
            throw new InvalidOperationException("Depth must come from the original ray.");
        renderer.SetProfile(builder.Replace("Depth", new DepthPass(10)).Build());
        float last = pixels[49].Y;
        if (renderer.Render(settings, 11, 9, SceneChanges.None)![49].Y >= last ||
            pipe.ActiveRenderer is not ProbeRenderer { Samples: 99 })
            throw new InvalidOperationException("Post-only change retraced a static scene.");
        pipe.ReplaceScene(new Scene([]));
        if (renderer.Render(settings, 11, 9, SceneChanges.None)!.Any(p => p != Vector3.Zero) || created != 2)
            throw new InvalidOperationException("Factory retained a previous scene.");
        renderer.SetProfile(new RenderProfileBuilder().Build());
        if (pipe.ActiveRenderer is ProbeRenderer) throw new InvalidOperationException("Renderer was not detached.");
    }

    private sealed class HistoryPass : IRenderPass
    {
        public string Name => "History";
        public FrameBuffers Inputs => FrameBuffers.Display;
        public FrameBuffers Outputs => FrameBuffers.Display;
        public HistoryChanges ResetHistoryOn => HistoryChanges.All;
        public bool Reused { get; private set; }

        public void Execute(FrameContext frame)
        {
            Reused = frame.HistoryValid && frame.History[0] == Vector3.One;
            frame.History[0] = Vector3.One;
        }
    }

    private static void CheckHistory()
    {
        var history = new HistoryPass();
        var pipe = new RenderPipeline(new Scene([]), new Camera());
        var profile = new RenderProfileBuilder().After(Gamma, history).Build();
        var renderer = new FrameRenderer(pipe, profile);
        var settings = new RenderSettings { Mode = RenderMode.Bsdf, Progressive = true };
        renderer.Render(settings, 10, 9, SceneChanges.All);
        renderer.Render(settings, 10, 9, SceneChanges.None);
        if (!history.Reused) throw new InvalidOperationException("Pass history was discarded.");
        pipe.Camera.Position = Vector3.One;
        renderer.Render(settings, 10, 9, SceneChanges.None);
        if (history.Reused || renderer.Shader.AccumulatedFrames != 1)
            throw new InvalidOperationException("Stale camera history.");
        renderer.Render(settings, 9, 10, SceneChanges.None);
        if (history.Reused) throw new InvalidOperationException("Stale resized history.");
        settings.AntiAliasing = AntiAliasing.Ssaa2;
        renderer.Render(settings, 9, 10, SceneChanges.None);
        if (history.Reused) throw new InvalidOperationException("Stale sampling history.");
    }
}
