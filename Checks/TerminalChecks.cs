using HybridSdfEngine.SDF;
using System.Numerics;

namespace AstralGates.Checks;

internal static class TerminalChecks
{
    internal static async Task RunAsync()
    {
        CompareTiles();
        CompareColorPolicies();
        PaletteChecks.Run();
        await CheckBufferingAsync();
        await CheckBufferedColorsAsync();
        Console.WriteLine("ANSI tiles, accumulated color deltas, slow writes and resize passed.");
    }

    private static void CompareTiles()
    {
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        using var exact = new ConsoleDisplay(a);
        using var tiles = new ConsoleDisplay(b) { DirtyTiles = true };
        var pixels = new Vector3[67 * 19];
        for (int i = 0; i < 80; i++)
        {
            pixels[(i * 331) % pixels.Length] = new Vector3(i / 80f, 0.1f, 0.8f);
            int height = i % 8 == 0 ? 18 : 19;
            foreach (var target in new[] { exact, tiles })
            {
                target.ColoredGraphic(67, height, pixels);
                target.OverlayRgb(16, 1, 1, 1, [i % 2 == 0 ? 0x123456 : 0x654321]);
                target.Render();
            }
        }
        if (!a.ToArray().SequenceEqual(b.ToArray())) throw new InvalidOperationException("Tile comparison changed ANSI.");
    }

    private static void CompareColorPolicies()
    {
        static int Encode(bool quantize, byte threshold)
        {
            using var display = new ConsoleDisplay(Stream.Null) { Quantize = quantize, ColorThreshold = threshold };
            int bytes = 0;
            var gradient = new Vector3[128];
            for (int frame = 0; frame < 16; frame++)
            {
                for (int i = 0; i < gradient.Length; i++) gradient[i] = new Vector3((i + frame) / 255f);
                display.ColoredGraphic(128, 1, gradient);
                display.Render();
                bytes += display.LastBytesWritten;
                if (threshold == 3 && (frame == 1 && display.LastBytesWritten > 0 || frame == 4 && display.LastBytesWritten == 0))
                    throw new InvalidOperationException("Threshold did not compare with the last sent color.");
            }
            return bytes;
        }
        int exact = Encode(false, 0), reduced = Encode(true, 0), tolerant = Encode(false, 3);
        if (reduced >= exact || tolerant >= exact) throw new InvalidOperationException("Gradient output did not shrink.");
        Console.WriteLine($"Moving gradient bytes: exact={exact} 5-bit={reduced} threshold-3={tolerant}.");
    }

    private static async Task CheckBufferingAsync()
    {
        var device = new DelayedOutput();
        var output = new BufferedTerminal(device);
        var pipeline = new RenderPipeline(new Scene([]), new Camera());
        var renderer = new FrameRenderer(pipeline);
        var settings = new RenderSettings();
        try
        {
            await renderer.RenderToAsync(settings, output, SceneChanges.All);
            await device.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            pipeline.RealtimeRenderer.BackgroundColor = Vector3.UnitX;
            await renderer.RenderToAsync(settings, output, SceneChanges.Lighting);
            device.Width = 31;
            pipeline.RealtimeRenderer.BackgroundColor = Vector3.UnitY;
            await renderer.RenderToAsync(settings, output, SceneChanges.Lighting);
            if (output.Dropped != 1 || output.Depth != 1)
                throw new InvalidOperationException("The terminal did not retain only the latest frame.");
        }
        finally
        {
            device.Release.TrySetResult();
            await output.DisposeAsync();
        }
        if (device.Frames != 2 || device.LastWidth != 31 || device.LastColor != Vector3.UnitY)
            throw new InvalidOperationException("Lost the pending resized frame.");
    }

    private static async Task CheckBufferedColorsAsync()
    {
        using var stream = new SlowStream();
        var palette = new TerminalPalette(TerminalColorMode.Rgb555);
        using var device = new ConsoleOutput(stream, 2, 1, new TerminalOptions { GetPalette = () => palette });
        var output = new BufferedTerminal(device);
        var frame = new FrameImage(2, 1, new[] { new Vector3(13f / 255), Vector3.One });
        try
        {
            await output.PresentAsync(frame, CancellationToken.None);
            await stream.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            palette = new TerminalPalette(TerminalColorMode.Bayer4);
            await output.PresentAsync(frame, CancellationToken.None);
            palette = default;
            await output.PresentAsync(frame, CancellationToken.None);
            palette = new TerminalPalette(TerminalColorMode.Rgb555);
        }
        finally
        {
            stream.Release.Set();
            await output.DisposeAsync();
        }

        var screen = new AnsiScreen(2, 1);
        if (output.Dropped != 1 || screen.Replay(stream) != 4 || screen.Pixels[0] != 0x0D0D0D)
            throw new InvalidOperationException("The waiting image lost its exact palette.");
    }

    private sealed class SlowStream : MemoryStream
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim Release { get; } = new();

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Started.TrySetResult();
            if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Blocked terminal write.");
            base.Write(buffer);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Release.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class DelayedOutput : IFrameOutput
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Width { get; set; } = 16;
        public int LastWidth { get; private set; }
        public Vector3 LastColor { get; private set; }
        public int Frames { get; private set; }
        public (int Width, int Height) GetResolution() => (Width, 10);
        public async ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
        {
            Frames++;
            var original = frame.Pixels.ToArray();
            Started.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            if (!frame.Pixels.Span.SequenceEqual(original)) throw new InvalidOperationException("Busy buffer was reused.");
            LastWidth = frame.Width;
            LastColor = original[0];
            return default;
        }
    }
}
