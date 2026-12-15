using HybridSdfEngine.Terminal;

namespace AstralGates;

internal static class Program
{
    private const string Usage = $"""
        Usage: AstralGates [--console | --lxui [width height] | {GifRenderCommand.Usage}]
          --console               Interactive terminal (default, F1 camera, F2 menu, F9 stats, F10 overlay)
                                  Use arrows to navigate, Enter to change a setting, Esc to close
          --lxui [width height]   Open a scene preview in LXUI (default 960x540)
          --gif                   Export an animated GIF
          --help, -h              Show this help
        """;

    [STAThread]
    public static async Task<int> Main(string[] args)
    {
        switch (args)
        {
            case []:
            case ["--console"]:
                await TerminalHost.RunAsync(new AstralGatesGame());
                return 0;
            case ["--lxui"]:
                LXRenderer.Run(960, 540);
                return 0;
            case ["--lxui", var w, var h] when int.TryParse(w, out int width)
                && int.TryParse(h, out int height) && width > 0 && height > 0
                && (long)width * height <= Array.MaxLength / 4:
                LXRenderer.Run(width, height);
                return 0;
            case ["--gif", ..]:
                return await GifRenderCommand.RunAsync(args);
            case ["--help" or "-h"]:
                await Console.Out.WriteLineAsync(Usage);
                return 0;
            default:
                await Console.Error.WriteLineAsync(Usage);
                return 2;
        }
    }
}
