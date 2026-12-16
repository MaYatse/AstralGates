using System.Numerics;
using System.Text;
using HybridSdfEngine.Input;
using HybridSdfEngine.SDF;

namespace AstralGates.Checks;

internal static class OverlayChecks
{
    internal static async Task RunAsync()
    {
        CheckScaling();
        CheckSmallWindows();
        CheckMenuRendering();
        CheckComposition();
        await CheckPausedFrameAsync();
        await CheckPausedColorsAsync();
        Console.WriteLine("Overlay scaling, clipping and paused frame updates passed.");
    }

    private static void Press(DebugMenu menu, InputKey key)
    {
        var input = new InputState();
        input.SetKey(key, true);
        input.SetKey(key, false);
        menu.HandleInput(input.ReadFrame());
    }

    private static FrameInfo Info(int width, int height, Shader shader) =>
        new(width, height, shader.ResolutionX, shader.ResolutionY, shader.AccumulatedFrames);

    private static void CheckScaling()
    {
        var overlay = new DebugOverlay();
        var shader = new Shader(160, 90, (_, _) => Vector3.Zero);
        var menu = new DebugMenu();
        foreach (int scale in new[] { 1, 2, 4 })
        {
            int width = 160 * scale, height = 90 * scale;
            shader.SetResolution(menu.Settings.Scale(width), menu.Settings.Scale(height));
            overlay.Update(Info(width, height, shader), false, menu, default);
            CheckFontHeight(overlay, width, scale);
            menu.Settings.ScalePercent = scale == 1 ? 75 : 50;
            shader.SetResolution(menu.Settings.Scale(width), menu.Settings.Scale(height));
            overlay.Update(Info(width, height, shader), false, menu, default);
            CheckFontHeight(overlay, width, scale);
        }
    }

    private static void CheckFontHeight(DebugOverlay overlay, int width, int scale)
    {
        // The F in F2 has a continuous vertical stroke down its left edge.
        int ink = 0;
        for (int y = 0; y < 7 * scale; y++)
            if (overlay.Pixels[y * width + 2 * scale] != overlay.Pixels[0]) ink++;
        if (ink != 5 * scale) throw new InvalidOperationException("Unexpected overlay font size.");
    }

    private static void CheckSmallWindows()
    {
        var overlay = new DebugOverlay();
        var menu = new DebugMenu();
        var shader = new Shader(1, 1, (_, _) => Vector3.Zero);
        menu.Settings.Mode = RenderMode.Bsdf;
        menu.Settings.Progressive = true;
        foreach (var (w, h) in new[] { (1, 1), (12, 7), (80, 44), (120, 60), (239, 134), (523, 96) })
        {
            for (int i = 0; i < 2; i++)
            {
                overlay.Update(Info(w, h, shader), true, menu, new FrameTiming(60, 0.1, 12.34, 1.5, 16.78, 12, 120, 4, 1));
                if (overlay.Height > h || overlay.Pixels.Length != w * overlay.Height || (w >= 80 && overlay.Height == 0))
                    throw new InvalidOperationException("Overlay did not fit the output grid.");
                Press(menu, InputKey.F9);
            }
        }
    }

    private static void CheckMenuRendering()
    {
        var menu = new DebugMenu(terminal: new TerminalPalette());
        var overlay = new DebugOverlay();
        var shader = new Shader(80, 45, (_, _) => Vector3.Zero);
        foreach (var (w, h) in new[] { (1, 1), (64, 32), (80, 44), (160, 90), (239, 134), (640, 360) })
        {
            overlay.Update(Info(w, h, shader), false, menu, default);
            if (w == 160 && overlay.Height != 7) throw new InvalidOperationException("Expanded status strip.");
            Press(menu, InputKey.F2);
            for (int page = 0; page < menu.PageCount; page++)
            {
                CheckPage(menu, overlay, shader, w, h);
                Press(menu, InputKey.Right);
            }
            Press(menu, InputKey.Escape);
        }
    }

    private static void CheckPage(DebugMenu menu, DebugOverlay overlay, Shader shader, int width, int height)
    {
        for (int i = 0; i < menu.Items.Length; i++)
        {
            if (!overlay.Update(Info(width, height, shader), false, menu, default) || overlay.Height > height)
                throw new InvalidOperationException("Menu update or clipping failed.");
            if (width >= 64 && !overlay.Pixels.Contains(DebugOverlay.Highlight))
                throw new InvalidOperationException($"Missing {menu.Title} selection at {width}x{height}.");
            if (overlay.Update(Info(width, height, shader), false, menu, default))
                throw new InvalidOperationException("Rebuilt unchanged menu.");
            Press(menu, InputKey.Down);
        }
    }

    private static void CheckComposition()
    {
        using var output = new MemoryStream();
        using var display = new ConsoleDisplay(output);
        display.ColoredGraphic(1, 1, [Vector3.Zero], 4, 4);
        display.OverlayRgb(1, 1, 2, 2, [0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF]);
        display.Render();
        long bytes = output.Length;
        if (display.LastBytesWritten != bytes || display.LastWriteMs < 0)
            throw new InvalidOperationException("Incorrect output measurement.");

        // A precomposed frame must be identical, including both halves of each terminal cell.
        var expected = new Vector3[16];
        expected[5] = Vector3.UnitX;
        expected[6] = Vector3.UnitY;
        expected[9] = Vector3.UnitZ;
        expected[10] = Vector3.One;
        display.ColoredGraphic(4, 4, expected);
        display.Render();
        if (bytes == 0 || output.Length != bytes) throw new InvalidOperationException("Overlay position or color mismatch.");
        if (display.LastBytesWritten != 0 || display.LastWriteMs != 0)
            throw new InvalidOperationException("Counted a skipped write.");
    }

    private static async Task CheckPausedColorsAsync()
    {
        const int width = 160, height = 90;
        using var output = new MemoryStream();
        var menu = new DebugMenu(terminal: new TerminalPalette(TerminalColorMode.Rgb555, 3));
        using var display = new ConsoleOutput(output, width, height, new TerminalOptions { GetPalette = () => menu.OutputPalette });
        var screen = new AnsiScreen(width, height);
        var pipeline = new DemoScene().CreatePipeline();
        using var counters = new HybridSdfEngine.SDF.Tracing.TraceCounters();
        pipeline.Renderer.Tracer.Counters = counters;
        var renderer = new FrameRenderer(pipeline);
        var overlay = new CheckOverlay(menu);
        ValueTask<FrameCost?> Present() => renderer.RenderToAsync(menu.Settings, display, SceneChanges.None, overlay);

        foreach (var key in new[] { InputKey.F2, InputKey.Left, InputKey.Left, InputKey.Enter, InputKey.Right })
            Press(menu, key);
        if (!menu.Paused || menu.Title != "OUTPUT") throw new InvalidOperationException("Cannot reach paused output menu.");
        await Present();
        screen.Replay(output);
        int[] first = (int[])screen.Pixels.Clone();
        var counts = counters.Totals();
        foreach (bool exact in new[] { true, false })
        {
            Press(menu, InputKey.Enter);
            if (await Present() != null || counters.Totals() != counts || screen.Replay(output) != width * height / 2)
                throw new InvalidOperationException("Palette change must repaint the whole cached scene without tracing.");
            if ((menu.OutputPalette == default) != exact || first.SequenceEqual(screen.Pixels) == exact)
                throw new InvalidOperationException("Exact comparison did not restore the selected palette and threshold.");
        }
        await Present();
        if (output.Length != 0) throw new InvalidOperationException("Repeated paused palette repaint.");
    }

    private static async Task CheckPausedFrameAsync()
    {
        using var output = new MemoryStream();
        using var display = new ConsoleOutput(output, 160, 90);
        var menu = new DebugMenu();
        var settings = menu.Settings;
        settings.Mode = RenderMode.Bsdf;
        settings.Progressive = true;
        settings.ScalePercent = 50;
        var pipeline = new RenderPipeline(new Scene([]), new Camera());
        pipeline.Renderer.BackgroundColor = Vector3.Zero;
        var renderer = new FrameRenderer(pipeline);
        var shader = renderer.Shader;
        var overlay = new CheckOverlay(menu, new FrameTiming(60, 0.1, 12.34, 1.5));
        ValueTask<FrameCost?> Present() => renderer.RenderToAsync(settings, display, SceneChanges.None, overlay);
        for (int i = 0; i < 64 && !shader.Converged; i++) await Present();
        int passes = shader.AccumulatedFrames;
        if (output.Length == 0 || !shader.Converged || shader.RenderProgressive().Any(pixel => pixel != Vector3.Zero))
            throw new InvalidOperationException("Missing frame or changed source pixels.");

        output.SetLength(0);
        await Present();
        if (output.Length != 0) throw new InvalidOperationException("Unchanged overlay was sent twice.");
        Press(menu, InputKey.F2);
        await Present();
        if (output.Length == 0) throw new InvalidOperationException("Missing menu on paused frame.");
        output.SetLength(0);
        Press(menu, InputKey.Right);
        await Present();
        if (output.Length == 0) throw new InvalidOperationException("Missing page on paused frame.");
        output.SetLength(0);
        Press(menu, InputKey.F9);
        await Present();
        if (output.Length == 0) throw new InvalidOperationException("Missing paused statistics.");

        output.SetLength(0);
        Press(menu, InputKey.F10);
        await Present();
        var cleared = Encoding.UTF8.GetString(output.ToArray());
        if (!cleared.Contains("38;2;0;0;0m", StringComparison.Ordinal) || shader.AccumulatedFrames != passes)
            throw new InvalidOperationException("Hiding the overlay did not restore the paused frame.");
        output.SetLength(0);
        Press(menu, InputKey.F10);
        await Present();
        if (output.Length == 0) throw new InvalidOperationException("Overlay was not restored.");
    }
}
