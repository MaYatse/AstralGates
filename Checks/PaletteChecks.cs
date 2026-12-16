using System.Numerics;

namespace AstralGates.Checks;

internal static class PaletteChecks
{
    internal static readonly TerminalPalette[] Palettes =
        [.. Enum.GetValues<TerminalColorMode>().Select(mode => new TerminalPalette(mode)),
            new(TerminalColorMode.Exact, 3)];

    internal static string Name(TerminalPalette palette) =>
        palette.Threshold == 0 ? palette.Mode.ToString() : $"Threshold{palette.Threshold}";

    internal static void Run()
    {
        CheckRedraw();
        foreach (var palette in Palettes)
        {
            CheckSlowChange(palette);
            CheckGradient(palette);
        }
    }

    private static void CheckRedraw()
    {
        using var output = new MemoryStream();
        using var display = new ConsoleDisplay(output) { DirtyTiles = true };
        var screen = new AnsiScreen(37, 11);
        var source = new Vector3[] { Vector3.Zero, Vector3.One };
        void Draw(int rgb)
        {
            display.ColoredGraphic(2, 1, source, 37, 11);
            display.OverlayRgb(16, 2, 1, 2, [0xFF0000, rgb]);
            display.Render();
        }

        foreach (var palette in Palettes.Append(default))
        {
            display.Palette = palette;
            Draw(0x0000FF);
            if (screen.Replay(output) != 37 * 6 || screen.Pixels[2 * 37 + 16] != 0xFF0000 ||
                screen.Pixels[3 * 37 + 16] != 0x0000FF || screen.Pixels[^1] != 0xFFFFFF)
                throw new InvalidOperationException($"Incomplete palette repaint for {Name(palette)}.");
            Draw(0x00FF00);
            if (screen.Replay(output) != 1 || screen.Pixels[3 * 37 + 16] != 0x00FF00 ||
                screen.Pixels[2 * 37 + 16] != 0xFF0000)
                throw new InvalidOperationException("Updating the lower half damaged the overlay.");
            Draw(0x00FF00);
            if (screen.Replay(output) != 0 || display.LastBytesWritten != 0)
                throw new InvalidOperationException("Static frame flickered.");
        }
    }

    private static void CheckSlowChange(TerminalPalette palette)
    {
        using var output = new MemoryStream();
        using var display = new ConsoleDisplay(output) { Palette = palette };
        var screen = new AnsiScreen(11, 9);
        var previous = new int[99];
        for (int value = 0; value < 256; value++)
        {
            display.ColoredGraphic(1, 1, [new Vector3(value / 255f)], 11, 9);
            display.Render();
            screen.Replay(output);
            for (int i = 0; i < previous.Length; i++)
            {
                int rgb = screen.Pixels[i], channel = rgb & 255;
                if (rgb != channel * 0x010101 || channel < previous[i] || Math.Abs(channel - value) > 8)
                    throw new InvalidOperationException($"Invalid grayscale transition for {Name(palette)}.");
                if (palette.Threshold > 0 && channel != value / 4 * 4)
                    throw new InvalidOperationException("Threshold drifted from last sent color.");
                if (palette == default && channel != value)
                    throw new InvalidOperationException("Exact RGB was altered.");
                previous[i] = channel;
            }
        }
    }

    // One 8x8 patch per input level, 0..63. Decode the actual terminal cells including both halves.
    private static void CheckGradient(TerminalPalette palette)
    {
        const int width = 512, height = 8;
        using var output = new MemoryStream();
        using var display = new ConsoleDisplay(output) { Palette = palette };
        var screen = new AnsiScreen(width, height);
        var gradient = Enumerable.Range(0, 64).Select(i => new Vector3(i / 255f)).ToArray();
        display.ColoredGraphic(64, 1, gradient, width, height);
        display.Render();
        screen.Replay(output);
        int firstBytes = display.LastBytesWritten;
        display.ColoredGraphic(64, 1, gradient, width, height);
        display.Render();
        if (display.LastBytesWritten != 0) throw new InvalidOperationException("Static gradient flickered.");

        int maxRun = 0;
        var (bias, grain) = PatchErrors(screen.Pixels, width);
        for (int i = 0, run = 0; i < screen.Pixels.Length; i++)
        {
            run = i % width == 0 || screen.Pixels[i] != screen.Pixels[i - 1] ? 1 : run + 1;
            maxRun = Math.Max(maxRun, run);
        }
        if (palette.Mode == TerminalColorMode.Shadows && (maxRun > 16 || bias > 0.5))
            throw new InvalidOperationException("Lost shadow detail in the dark gradient.");
        if (palette.Mode is TerminalColorMode.Bayer4 or TerminalColorMode.Bayer8 &&
            (bias > 0.3 || grain <= 0 || maxRun >= 64))
            throw new InvalidOperationException("Incorrect ordered dither coverage.");
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Gradient {Name(palette)}: maxRun={maxRun}px meanError={bias:F3} grain={grain:F3} bytes={firstBytes}"));
    }

    private static (double Bias, double Grain) PatchErrors(int[] pixels, int width)
    {
        double bias = 0, grain = 0;
        var values = new int[64];
        for (int level = 0; level < 64; level++)
        {
            for (int i = 0; i < values.Length; i++)
                values[i] = pixels[i / 8 * width + level * 8 + i % 8] & 255;
            double mean = values.Average();
            bias += Math.Abs(mean - level);
            foreach (int value in values) grain += Math.Abs(value - mean);
        }
        return (bias / 64, grain / pixels.Length);
    }
}
