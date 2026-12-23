using HybridSdfEngine.Terminal;
using HybridSdfEngine.Render;
using HybridSdfEngine.Materials;

namespace AstralGates;

internal static class Program
{
    private static readonly Dictionary<string, TerminalColorMode> Palettes = new(StringComparer.Ordinal)
    {
        ["--quantize"] = TerminalColorMode.Rgb555,
        ["--palette=rgb555"] = TerminalColorMode.Rgb555,
        ["--palette=rgb666"] = TerminalColorMode.Rgb666,
        ["--palette=bayer4"] = TerminalColorMode.Bayer4,
        ["--palette=bayer8"] = TerminalColorMode.Bayer8,
        ["--palette=shadows"] = TerminalColorMode.Shadows
    };

    private const string Usage = $"""
        Usage: AstralGates [--console [options] | --relay [--steps] | --materials [name] | --textures | --gold | --lxui [width height] | --lxui-live [width height] | {GifRenderCommand.Usage}]
          --console               Interactive terminal (default, F1 camera, F2 menu, F9 stats, F10 overlay)
                                  Use arrows to navigate, Enter to change a setting, Esc to close
                                  Profiles: --depth, --ambient (lit floor), --ao or --ao-half (lit floor with AO)
                                  Output: --tiles, --threshold, --buffered
                                  Color: --palette=shadows|rgb555|rgb666|bayer4|bayer8 (default exact)
                                  --quantize is an alias for --palette=rgb555. F2 > Output compares colors.
          --relay [--steps]       Animate a function-defined SDF or show the primary SDF step count in LXUI
          --materials [name]      Compare standard materials or inspect one, e.g. --materials Marble
          --textures              Preview procedural textures in LXUI
          --gold                  Inspect the demo sphere's procedural gold leaf in LXUI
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
                var game = CreateGame(args);
                await TerminalHost.RunAsync(game, new TerminalOptions(
                    DirtyTiles: args.Contains("--tiles"), Buffered: args.Contains("--buffered"))
                {
                    GetPalette = () => game.OutputPalette
                });
                return 0;
            case ["--relay", "--steps"]:
                LXLiveOutput.Run(480, 300, static (output, token) =>
                {
                    var demo = new RelayDemo();
                    demo.ShowSteps();
                    return demo.RunAsync(output, cancellationToken: token);
                }, "AstralGates · SDF Steps");
                return 0;
            case ["--relay"]:
                LXLiveOutput.Run(480, 300, static (output, token) =>
                    new RelayDemo().RunAsync(output, cancellationToken: token), "AstralGates · SDF Relay");
                return 0;
            case ["--materials"]:
                LXRenderer.ShowMaterials();
                return 0;
            case ["--materials", var name]:
                if (!TryMaterial(name, out var preset))
                {
                    await Console.Error.WriteLineAsync($"Choose one of {string.Join(", ", Enum.GetNames<MaterialPreset>())}.");
                    return 2;
                }
                LXRenderer.ShowMaterial(preset);
                return 0;
            case ["--gold"]:
                LXRenderer.ShowGold();
                return 0;
            case ["--textures"]:
                LXRenderer.ShowTextures();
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

    internal static bool TryMaterial(string name, out MaterialPreset preset)
    {
        string key = name.Replace(" ", "").Replace("-", "");
        return Enum.TryParse(key, ignoreCase: true, out preset) &&
            string.Equals(key, Enum.GetName(preset), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsProfile(string arg) => arg is "--depth" or "--ambient" or "--ao" or "--ao-half";

    internal static bool ValidOptions(string[] args) =>
        args.Skip(1).All(a => IsProfile(a) || Palettes.ContainsKey(a) || a is "--tiles" or "--threshold" or "--buffered") &&
        args.Count(Palettes.ContainsKey) <= 1 &&
        args.Count(IsProfile) <= 1;

    internal static AstralGatesGame CreateGame(string[] args)
    {
        var profile = args.FirstOrDefault(IsProfile);
        var builder = new RenderProfileBuilder();
        if (profile == "--depth") builder.Before("Gamma", new DepthPass());
        if (profile is "--ao" or "--ao-half")
        {
            var scale = profile == "--ao" ? PassScale.Full : PassScale.Half;
            builder.Before("Gamma", new OcclusionPass(scale)).Before("Gamma", new AmbientCompositePass());
        }
        var mode = args.FirstOrDefault(Palettes.ContainsKey) is { } option ? Palettes[option] : TerminalColorMode.Exact;
        var palette = new TerminalPalette(mode, args.Contains("--threshold") ? (byte)3 : (byte)0);
        return new AstralGatesGame(builder.Build(), profile is "--ambient" or "--ao" or "--ao-half", palette);
    }
}
