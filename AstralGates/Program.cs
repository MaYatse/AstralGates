using HybridSdfEngine.Terminal;
using HybridSdfEngine.Render;

namespace AstralGates;

internal static class Program
{
    private const string Usage = $"""
        Usage: AstralGates [--console [options] | --lxui [width height] | --lxui-live [width height] | {GifRenderCommand.Usage}]
          --console               Interactive terminal (default, F1 camera, F2 menu, F9 stats, F10 overlay)
                                  Use arrows to navigate, Enter to change a setting, Esc to close
                                  Profiles: --depth, --ambient (lit floor), --ao or --ao-half (lit floor with AO)
                                  Output: --tiles, --quantize, --threshold, --buffered
          --lxui-live [width height]  Interactive Realtime window, same global controls as the terminal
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
            case ["--console", ..] when ValidOptions(args):
                await TerminalHost.RunAsync(CreateGame(args), new TerminalOptions(
                    args.Contains("--tiles"), args.Contains("--quantize"),
                    args.Contains("--threshold") ? (byte)3 : (byte)0, args.Contains("--buffered")));
                return 0;
            case ["--lxui-live"]:
                LXLiveOutput.Run(320, 180, LXLiveOutput.PlayAsync);
                return 0;
            case ["--lxui"]:
                LXRenderer.Run(960, 540);
                return 0;
            case ["--lxui" or "--lxui-live", var w, var h] when int.TryParse(w, out int width)
                && int.TryParse(h, out int height) && width > 0 && height > 0
                && (long)width * height <= Array.MaxLength / 4:
                if (args[0] == "--lxui-live") LXLiveOutput.Run(width, height, LXLiveOutput.PlayAsync);
                else LXRenderer.Run(width, height);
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

    private static bool IsProfile(string arg) => arg is "--depth" or "--ambient" or "--ao" or "--ao-half";

    private static bool ValidOptions(string[] args) =>
        args.Skip(1).All(a => IsProfile(a) || a is "--tiles" or "--quantize" or "--threshold" or "--buffered") &&
        args.Count(IsProfile) <= 1;

    private static AstralGatesGame CreateGame(string[] args)
    {
        var profile = args.FirstOrDefault(IsProfile);
        var builder = new RenderProfileBuilder();
        if (profile == "--depth") builder.Before("Gamma", new DepthPass());
        if (profile is "--ao" or "--ao-half")
        {
            var scale = profile == "--ao" ? PassScale.Full : PassScale.Half;
            builder.Before("Gamma", new OcclusionPass(scale)).Before("Gamma", new AmbientCompositePass());
        }
        return new AstralGatesGame(builder.Build(), illuminateFloor: profile is "--ambient" or "--ao" or "--ao-half");
    }
}
