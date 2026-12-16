using HybridSdfEngine.Input;
using HybridSdfEngine.SDF;

namespace AstralGates.Checks;

internal static class MenuChecks
{
    internal static void Run()
    {
        CheckRenderPage();
        CheckScaleAndPlayback();
        CheckShortcuts();
        CheckColors();
        CheckConvergedScene();
        Console.WriteLine("Menu navigation, settings, input focus and history passed.");
    }

    private static void Press(DebugMenu menu, params InputKey[] keys)
    {
        var input = new InputState();
        foreach (var key in keys)
        {
            input.SetKey(key, true);
            input.SetKey(key, false);
            menu.HandleInput(input.ReadFrame());
        }
    }

    private static void CheckRenderPage()
    {
        var menu = new DebugMenu();
        var settings = menu.Settings;
        Press(menu, InputKey.F2, InputKey.Up, InputKey.Enter);
        if (!menu.IsOpen || settings.SpatialDenoising || menu.Selected.Available(settings))
            throw new InvalidOperationException("Denoising should require BSDF.");

        Press(menu, InputKey.Down, InputKey.Enter, InputKey.Down);
        if (settings.Mode != RenderMode.Bsdf) throw new InvalidOperationException("Mode selection failed.");
        var input = new InputState();
        input.SetKey(InputKey.Enter, true);
        menu.HandleInput(input.ReadFrame());
        menu.HandleInput(input.ReadFrame());
        if (settings.Ssaa != 2) throw new InvalidOperationException("Held Enter repeated.");
        Press(menu, InputKey.Enter, InputKey.NumPadEnter, InputKey.Down, InputKey.Enter);
        if (settings.Ssaa != 0 || !settings.DenoisingEnabled)
            throw new InvalidOperationException("SSAA or denoising selection failed.");
    }

    private static void CheckScaleAndPlayback()
    {
        var menu = new DebugMenu();
        var settings = menu.Settings;
        Press(menu, InputKey.F2, InputKey.Right, InputKey.Down, InputKey.Enter);
        if (!settings.AutoScale) throw new InvalidOperationException("Auto scale selection failed.");
        Press(menu, InputKey.Up, InputKey.Enter);
        if (settings.ScalePercent != 75 || settings.AutoScale)
            throw new InvalidOperationException("Manual scale should override auto scale.");

        Press(menu, InputKey.Right, InputKey.Down, InputKey.Enter);
        if (settings.Progressive || menu.Paused) throw new InvalidOperationException("Accumulation in Realtime.");
        Press(menu, InputKey.Right, InputKey.Enter, InputKey.Left, InputKey.Down, InputKey.Enter);
        if (!settings.Progressive || !menu.Paused) throw new InvalidOperationException("Accumulation in BSDF.");
        Press(menu, InputKey.Up, InputKey.Enter);
        if (menu.Paused || settings.Progressive) throw new InvalidOperationException("Playback did not resume.");
    }

    private static void CheckShortcuts()
    {
        var menu = new DebugMenu();
        Press(menu, InputKey.F3, InputKey.F4, InputKey.F5, InputKey.F6, InputKey.F7, InputKey.F8);
        var settings = menu.Settings;
        if (settings.ScalePercent != 100 || settings.AutoScale || settings.Mode != RenderMode.Realtime || menu.Paused)
            throw new InvalidOperationException("Retired shortcuts still change settings.");
        Press(menu, InputKey.F2, InputKey.F10, InputKey.Enter);
        if (!menu.Hidden || menu.IsOpen || settings.Mode != RenderMode.Realtime)
            throw new InvalidOperationException("A hidden menu accepted input.");
        Press(menu, InputKey.F2, InputKey.Right, InputKey.F2, InputKey.F2);
        if (menu.Hidden || !menu.IsOpen || menu.Title != "SCALE")
            throw new InvalidOperationException("Reopening the menu lost the page.");
        var input = new InputState();
        input.SetKey(InputKey.Escape, true);
        if (!menu.HandleInput(input.ReadFrame()) || menu.IsOpen || menu.HandleInput(input.ReadFrame()))
            throw new InvalidOperationException("Escape did not return control to the camera.");
    }

    private static void CheckColors()
    {
        var menu = new DebugMenu(terminal: new TerminalPalette());
        Press(menu, InputKey.F2, InputKey.Left);
        if (menu.Title != "OUTPUT" || menu.OutputPalette != default || !menu.ExactColors)
            throw new InvalidOperationException("The terminal must start with exact colors.");
        Press(menu, InputKey.Enter, InputKey.Down);
        foreach (var mode in new[] { TerminalColorMode.Shadows, TerminalColorMode.Rgb555, TerminalColorMode.Rgb666,
                     TerminalColorMode.Bayer4, TerminalColorMode.Bayer8 })
        {
            if (menu.OutputPalette != new TerminalPalette(mode)) throw new InvalidOperationException("Missing menu palette.");
            Press(menu, InputKey.Enter);
        }

        var args = new[] { "--console", "--palette=shadows", "--threshold", "--tiles", "--buffered" };
        if (!AstralGates.Program.ValidOptions(args) ||
            AstralGates.Program.CreateGame(args).OutputPalette != new TerminalPalette(TerminalColorMode.Shadows, 3) ||
            AstralGates.Program.ValidOptions([.. args, "--quantize"]) ||
            AstralGates.Program.ValidOptions(["--console", "--palette=unknown"]))
            throw new InvalidOperationException("Invalid console palette arguments.");
    }

    private static void CheckConvergedScene()
    {
        var menu = new DebugMenu();
        var renderer = new FrameRenderer(new DemoScene().CreatePipeline());
        Press(menu, InputKey.F2, InputKey.Enter, InputKey.Left, InputKey.Down, InputKey.Enter);
        for (int i = 0; i < 64 && !renderer.Shader.Converged; i++)
            renderer.Render(menu.Settings, 12, 8, SceneChanges.None);

        int passes = renderer.Shader.AccumulatedFrames;
        Press(menu, InputKey.Right, InputKey.Down, InputKey.F9, InputKey.F10);
        if (passes == 0 || renderer.Render(menu.Settings, 12, 8, SceneChanges.None) != null ||
            passes != renderer.Shader.AccumulatedFrames)
            throw new InvalidOperationException("Menu navigation restarted a converged scene.");
    }
}
