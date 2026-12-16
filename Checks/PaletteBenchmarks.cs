using System.Diagnostics;
using System.Numerics;

namespace AstralGates.Checks;

/// <summary>Encode each composed image with every palette. Replay and error analysis are outside the timer.</summary>
internal sealed class PaletteBenchmarks(int width, int height, int warmup) : IFrameOutput, IDisposable
{
    private readonly Capture[] _captures = PaletteChecks.Palettes.Select(p => new Capture(p, width, height)).ToArray();
    private int _frame;
    private Capture Exact => _captures[0]; // TerminalColorMode.Exact is the first palette and has no threshold.

    public (int Width, int Height) GetResolution() => (width, height);

    public async ValueTask<OutputTiming> PresentAsync(FrameImage frame, CancellationToken cancellationToken)
    {
        bool measure = _frame++ >= warmup;
        // Rotate the order so every encoder gets a turn with cold caches.
        for (int i = 0; i < _captures.Length; i++)
            await _captures[(i + _frame) % _captures.Length].EncodeAsync(frame, measure, cancellationToken);
        foreach (var capture in _captures) capture.Compare(Exact.Screen.Pixels, frame.Pixels.Span, measure);
        return default;
    }

    internal void Report(AntiAliasing aa)
    {
        foreach (var capture in _captures) capture.Report(aa);
        var shadows = _captures.Single(p => p.Mode == TerminalColorMode.Shadows);
        var rgb555 = _captures.Single(p => p.Mode == TerminalColorMode.Rgb555);
        if (shadows.Bytes >= Exact.Bytes || shadows.Change >= rgb555.Change)
            throw new InvalidOperationException("Shadow palette lost its traffic or temporal stability advantage.");
    }

    public void Dispose()
    {
        foreach (var capture in _captures) capture.Dispose();
    }

    private sealed class Capture : IDisposable
    {
        private readonly MemoryStream _stream = new();
        private readonly ConsoleOutput _output;
        private readonly TerminalPalette _palette;
        private readonly List<double> _bytes = [], _encode = [];
        private readonly float[] _previous;
        private readonly int _start;
        private double _error, _change;
        internal AnsiScreen Screen { get; }
        internal TerminalColorMode Mode => _palette.Mode;
        internal double Bytes => Median(_bytes);
        internal double Change => _change / (_bytes.Count * (double)_previous.Length);

        internal Capture(TerminalPalette palette, int width, int height)
        {
            _palette = palette;
            Screen = new AnsiScreen(width, height);
            _output = new ConsoleOutput(_stream, width, height, new TerminalOptions { GetPalette = () => palette });
            // The lower quarter above the HUD contains the moving checkerboard and shadows.
            _start = height * 3 / 5 * width;
            _previous = new float[height / 4 * width];
        }

        internal async ValueTask EncodeAsync(FrameImage frame, bool measure, CancellationToken token)
        {
            long start = Stopwatch.GetTimestamp();
            var timing = await _output.PresentAsync(frame, token);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds - timing.WriteMs;
            if (measure)
            {
                _bytes.Add(timing.Bytes);
                _encode.Add(ms);
            }
            Screen.Replay(_stream);
        }

        internal void Compare(int[] exact, ReadOnlySpan<Vector3> source, bool measure)
        {
            if (_palette == default) VerifyExact(exact, source);
            for (int i = 0; i < _previous.Length; i++)
            {
                int rgb = Screen.Pixels[_start + i], expected = exact[_start + i];
                float error = Luma(rgb) - Luma(expected);
                if (measure)
                {
                    _error += Math.Abs(error);
                    _change += Math.Abs(error - _previous[i]);
                }
                _previous[i] = error;
            }
        }

        private static float Luma(int rgb) =>
            0.2126f * (rgb >> 16) + 0.7152f * ((rgb >> 8) & 255) + 0.0722f * (rgb & 255);

        private static void VerifyExact(int[] exact, ReadOnlySpan<Vector3> source)
        {
            static int Channel(float v) => (int)(Math.Clamp(v, 0, 1) * 255);
            for (int i = 0; i < source.Length; i++)
            {
                var rgb = source[i];
                int packed = (Channel(rgb.X) << 16) | (Channel(rgb.Y) << 8) | Channel(rgb.Z);
                if (packed != exact[i]) throw new InvalidOperationException($"ANSI mismatch at pixel {i}.");
            }
        }

        internal void Report(AntiAliasing aa)
        {
            double encode = Median(_encode);
            int n = _bytes.Count;
            double count = n * (double)_previous.Length;
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{aa} {PaletteChecks.Name(_palette)}: bytes={Bytes:F0} encode={encode:F3}ms p95={_encode[(int)Math.Ceiling(0.95 * n) - 1]:F3}ms luma={_error / count:F3} change={Change:F3}"));
        }

        private static double Median(List<double> values)
        {
            values.Sort();
            return (values[(values.Count - 1) / 2] + values[values.Count / 2]) / 2;
        }

        public void Dispose()
        {
            _output.Dispose();
            _stream.Dispose();
        }
    }
}
