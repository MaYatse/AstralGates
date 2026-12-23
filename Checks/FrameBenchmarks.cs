using System.Diagnostics;
using System.Globalization;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Tracing;

namespace AstralGates.Checks;

internal static partial class FrameBenchmarks
{
    private const int Warmup = 24, Frames = 120;

    private readonly record struct Profile(int Width, int Height, int Aa = 1, int Scale = 100,
        bool Moving = true, bool Bsdf = false, bool Auto = false, PassScale? Ao = null, bool Ambient = false, TerminalOptions Output = default);

    private readonly record struct Sample(FrameCost Cost, double MaskMs, int Refined);

    public static async Task RunAsync()
    {
        Console.WriteLine($"Demo, {Environment.ProcessorCount} logical processors, {Warmup} warmup + {Frames} frames, counting sink.");
        foreach (int width in new[] { 160, 320, 640 })
        {
            int height = width * 9 / 16;
            Console.WriteLine(await MeasureAsync(new(width, height)));
            Console.WriteLine(await MeasureAsync(new(width, height, Bsdf: true)));
        }
        Console.WriteLine(await MeasureAsync(new(640, 360, Moving: false)));
        foreach (int scale in new[] { 75, 50 }) Console.WriteLine(await MeasureAsync(new(640, 360, Scale: scale)));
        foreach (int aa in new[] { 2, 4, 0, -1 }) Console.WriteLine(await MeasureAsync(new(640, 360, aa)));
        foreach (var option in new[] { new TerminalOptions(DirtyTiles: true), new TerminalOptions(Quantize: true), new TerminalOptions(ColorThreshold: 3) })
            Console.WriteLine(await MeasureAsync(new(640, 360, Output: option)));
        Console.WriteLine(await MeasureAsync(new(640, 360, Ambient: true)));
        foreach (var scale in new[] { PassScale.Full, PassScale.Half })
            Console.WriteLine(await MeasureAsync(new(640, 360, Ao: scale)));
        Console.WriteLine(await MeasureAsync(new(640, 360, Aa: 0, Auto: true), pace: true));
    }

    // Only the explicit terminal benchmark writes frames to an interactive console.
    public static async Task TerminalAsync(bool colors = false)
    {
        if (Console.IsOutputRedirected)
        {
            await Console.Error.WriteLineAsync("--terminal requires a real terminal and unredirected stdout.");
            Environment.ExitCode = 2;
            return;
        }
        var (w, h) = ConsoleOutput.TerminalSize();
        var profile = new Profile(w, h);
        var reports = new List<string>();
        if (colors)
        {
            foreach (int aa in new[] { 1, -1 })
            {
                foreach (var palette in PaletteChecks.Palettes)
                {
                    var options = new TerminalOptions { GetPalette = () => palette };
                    reports.Add(await MeasureAsync(profile with { Aa = aa, Output = options }, pace: true, terminal: true));
                }
            }
        }
        else
        {
            reports.Add(await MeasureAsync(profile, pace: true));
            reports.Add(await MeasureAsync(profile, pace: true, terminal: true));
        }
        Console.WriteLine();
        Console.WriteLine($"Terminal {Console.WindowWidth}x{Console.WindowHeight}, {Frames} frames, 60 Hz target");
        foreach (string report in reports) Console.WriteLine(report);
    }

    internal static void Lxui()
    {
        var (w, h) = Console.IsOutputRedirected ? (79, 46) : ConsoleOutput.TerminalSize();
        string? report = null;
        LXLiveOutput.Run(w, h, async (output, token) =>
        {
            report = await MeasureAsync(new Profile(w, h), pace: true, window: output, token: token);
        });
        if (report != null) Console.WriteLine(report);
    }

    private static DebugMenu Configure(Profile profile)
    {
        var menu = new DebugMenu();
        var settings = menu.Settings;
        settings.Mode = profile.Bsdf ? RenderMode.Bsdf : RenderMode.Realtime;
        settings.ScalePercent = profile.Scale;
        settings.AntiAliasing = profile.Aa switch
        {
            2 => AntiAliasing.Ssaa2,
            4 => AntiAliasing.Ssaa4,
            0 => AntiAliasing.Adaptive,
            -1 => AntiAliasing.Smaa,
            _ => AntiAliasing.Off
        };
        settings.AutoScale = profile.Auto;
        return menu;
    }

    private static ConsoleOutput? CreateOutput(Profile profile, bool terminal, IFrameOutput? window)
    {
        if (window != null) return null;
        return terminal ? new ConsoleOutput(profile.Output) : new ConsoleOutput(Stream.Null, profile.Width, profile.Height, profile.Output);
    }

    private static (DemoScene, RenderPipeline) CreateScene(Profile profile)
    {
        var demo = new DemoScene { Angle = 10f, IlluminateFloor = profile.Ao.HasValue || profile.Ambient };
        var pipeline = demo.CreatePipeline();
        demo.Update(0);
        if (!profile.Bsdf) demo.BakeEnvironment(pipeline.RealtimeRenderer);
        pipeline.Renderer.Seed = 12345;
        return (demo, pipeline);
    }

    private static void Advance(DemoScene demo, RenderPipeline pipeline, int frame, bool moving)
    {
        demo.Time = 3f + frame / 60f;
        demo.Update(1f / 60);
        pipeline.Camera.SetRotation(moving ? frame * 0.001f : 0f, 0);
    }

    internal static async Task CompareColorsAsync()
    {
        Console.WriteLine($"RT 640x360 pan, {Warmup} warmup + {Frames} frames, encoding only.");
        foreach (int aa in new[] { 1, -1 })
        {
            var profile = new Profile(640, 360, aa);
            var (demo, pipeline) = CreateScene(profile);
            var renderer = CreateRenderer(profile, pipeline);
            var menu = Configure(profile);
            var overlay = new CheckOverlay(menu);
            using var output = new PaletteBenchmarks(profile.Width, profile.Height, Warmup);
            for (int frame = 0; frame < Warmup + Frames; frame++)
            {
                Advance(demo, pipeline, frame, profile.Moving);
                await renderer.RenderToAsync(menu.Settings, output, SceneChanges.Transform, overlay);
            }
            output.Report(menu.Settings.AntiAliasing);
        }
    }

    private static async Task<string> MeasureAsync(Profile profile, bool pace = false, bool terminal = false,
        IFrameOutput? window = null, CancellationToken token = default)
    {
        var (demo, pipeline) = CreateScene(profile);
        var renderer = CreateRenderer(profile, pipeline);
        double[,] times = new double[renderer.Profile.Passes.Count, Frames];
        var menu = Configure(profile);

        var overlay = new CheckOverlay(menu);
        using var console = CreateOutput(profile, terminal, window);
        IFrameOutput display = window ?? console!;
        using var counters = new TraceCounters();
        pipeline.Renderer.Tracer.Counters = counters;
        var samples = new Sample[Frames];

        async ValueTask<Sample> DrawAsync(int frame)
        {
            long start = Stopwatch.GetTimestamp();
            Advance(demo, pipeline, frame, profile.Moving);
            double update = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var cost = await renderer.RenderToAsync(menu.Settings, display, SceneChanges.Transform, overlay, update, token)
                ?? throw new InvalidOperationException("Missing animated frame.");
            menu.Settings.Observe(cost);
            if (frame >= Warmup)
                for (int i = 0; i < renderer.LastPasses.Count; i++)
                    times[i, frame - Warmup] = renderer.LastPasses[i].Milliseconds;
            var aa = renderer.Shader.LastAdaptive;
            return new(cost, aa.MaskMs, aa.Refined);
        }

        for (int i = 0; i < Warmup; i++) await DrawAsync(i);
        var before = counters.Totals();
        long allocation = GC.GetTotalAllocatedBytes(true);
        long origin = Stopwatch.GetTimestamp();
        for (int i = 0; i < Frames; i++)
        {
            samples[i] = await DrawAsync(i + Warmup);
            if (pace) Pace(origin, i + 1);
        }
        double elapsed = Stopwatch.GetElapsedTime(origin).TotalSeconds;
        long allocated = GC.GetTotalAllocatedBytes(true) - allocation;
        var after = counters.Totals();
        pipeline.Renderer.Tracer.Counters = null;
        string rays = $"rays/frame P={(after.Primary - before.Primary) / Frames} S={(after.Secondary - before.Secondary) / Frames} shadow={(after.Shadows - before.Shadows) / Frames} SDF={(after.SdfSteps - before.SdfSteps) / Frames}";
        string quality = profile.Auto ? $" auto (final {menu.Settings.ScalePercent}% scale, {menu.Settings.Budget.AdaptivePercent}% AA)" : "";
        string costs = string.Join(" ", renderer.LastPasses.Select((pass, index) =>
        {
            var ordered = Enumerable.Range(0, Frames).Select(i => times[index, i]).Order().ToArray();
            double ms = (ordered[Frames / 2 - 1] + ordered[Frames / 2]) * 0.5;
            return string.Create(CultureInfo.InvariantCulture, $"{pass.Name}={ms:F3}ms/{pass.BufferBytes}B");
        }));
        string device = terminal ? "TTY" : "sink";
        return Report(profile, samples, allocated, elapsed, window != null ? "LXUI" : device) + " " + rays + quality + " " + costs;
    }

    private static FrameRenderer CreateRenderer(Profile profile, RenderPipeline pipeline)
    {
        var builder = new RenderProfileBuilder();
        if (profile.Ao is { } scale)
            builder.Before("Gamma", new OcclusionPass(scale)).Before("Gamma", new AmbientCompositePass());
        return new FrameRenderer(pipeline, builder.Build());
    }

    private static void Pace(long origin, int frame)
    {
        double deadline = frame * FrameBudget.DefaultTargetMs;
        double remaining = deadline - Stopwatch.GetElapsedTime(origin).TotalMilliseconds;
        if (remaining > 2) Thread.Sleep((int)remaining - 1);
        while (Stopwatch.GetElapsedTime(origin).TotalMilliseconds < deadline) Thread.Yield();
    }

    private static string Report(Profile p, Sample[] samples, long allocation, double elapsed, string device)
    {
        double Median(Func<Sample, double> metric)
        {
            double[] values = samples.Select(metric).Order().ToArray();
            return (values[Frames / 2 - 1] + values[Frames / 2]) * 0.5;
        }

        int late = samples.Count(x => x.Cost.TotalMs > FrameBudget.DefaultTargetMs);
        int writes = samples.Count(x => x.Cost.Output.Bytes > 0);
        double p95 = samples.Select(x => x.Cost.TotalMs).Order().ElementAt((int)Math.Ceiling(Frames * 0.95) - 1);
        string aa = p.Aa switch { 0 => "adaptive", -1 => "SMAA", _ => $"{p.Aa}x" };
        if (p.Ambient) aa += " Ambient";
        if (p.Ao.HasValue) aa += $" AO-{p.Ao}";
        if (p.Output.GetPalette != null) aa += $" {PaletteChecks.Name(p.Output.GetPalette())}";
        else if (p.Output != default) aa += $" {p.Output}";
        string name = $"{device} {(p.Bsdf ? "BSDF" : "RT")} {p.Width}x{p.Height} {p.Scale}% {aa} {(p.Moving ? "pan" : "fixed")}";
        return string.Create(CultureInfo.InvariantCulture,
            $"{name}: median={Median(x => x.Cost.TotalMs):F3}ms p95={p95:F3} late={late}/{Frames} ({100d * late / Frames:F1}%) writes/s={writes / elapsed:F1} " +
            $"update={Median(x => x.Cost.UpdateMs):F3} prep={Median(x => x.Cost.PrepareMs):F3} render={Median(x => x.Cost.RenderMs):F3} " +
            $"mask={Median(x => x.MaskMs):F3} refined={Median(x => x.Refined):F0} ansi={Median(x => x.Cost.Output.EncodeMs):F3} " +
            $"write={Median(x => x.Cost.Output.WriteMs):F3} bytes={Median(x => x.Cost.Output.Bytes):F0} alloc/frame={allocation / Frames}");
    }
}
