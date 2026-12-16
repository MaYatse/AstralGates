using HybridSdfEngine.Input;
using HybridSdfEngine.Render;
using HybridSdfEngine.Terminal;

namespace AstralGates;

/// <summary>Menu navigation never changes the render settings until an item is activated.</summary>
internal sealed class DebugMenu(RenderSettings? settings = null, TerminalPalette? terminal = null)
{
    internal sealed record Item(string Label, Func<DebugMenu, string> Value,
        Action<DebugMenu> Change, bool BsdfOnly = false)
    {
        public bool Available(RenderSettings settings) => !BsdfOnly || settings.Mode == RenderMode.Bsdf;
    }

    private sealed record Page(string Title, Item[] Items);

    private static readonly Page[] Pages =
    [
        new("RENDER",
        [
            new("MODE", m => m.Settings.Mode == RenderMode.Bsdf ? "BSDF" : "RT",
                m => m.Settings.Mode = m.Settings.Mode == RenderMode.Bsdf ? RenderMode.Realtime : RenderMode.Bsdf),
            new("SSAA", m => SsaaLabel(m.Settings), m => m.CycleSsaa()),
            new("DENOISE", m => OnOff(m.Settings.SpatialDenoising), m => m.Settings.SpatialDenoising ^= true, BsdfOnly: true)
        ]),
        new("SCALE",
        [
            new("SCALE", m => $"{m.Settings.ScalePercent}%",
                m => m.Settings.ScalePercent = m.Settings.ScalePercent switch { 100 => 75, 75 => 50, _ => 100 }),
            new("AUTO", m => OnOff(m.Settings.AutoScale), m => m.Settings.AutoScale ^= true)
        ]),
        new("PLAYBACK",
        [
            new("PAUSE", s => OnOff(s.Paused), s => s.TogglePause()),
            new("ACCUM", m => OnOff(m.Settings.Progressive), m => m.ToggleProgressive(), BsdfOnly: true)
        ]),
        new("OUTPUT",
        [
            new("EXACT", m => OnOff(m.ExactColors), m => m.ExactColors ^= true),
            new("TEST", m => m.TestLabel(), m => m.CyclePalette())
        ])
    ];

    private int _page, _index;

    public RenderSettings Settings { get; } = settings ?? new();
    public bool Paused { get; private set; }
    public bool IsOpen { get; private set; }
    public bool ShowStats { get; private set; }
    public bool Hidden { get; private set; }
    public int PageCount { get; } = terminal.HasValue ? Pages.Length : Pages.Length - 1;
    public bool ExactColors { get; private set; } = terminal.GetValueOrDefault() == default;
    private TerminalPalette _testPalette = terminal.GetValueOrDefault() == default
        ? new(TerminalColorMode.Shadows) : terminal.GetValueOrDefault();
    public TerminalPalette OutputPalette => ExactColors ? default : _testPalette;

    public static string TitleAt(int index) => Pages[index].Title;
    public string Title => TitleAt(_page);
    public ReadOnlySpan<Item> Items => Pages[_page].Items;
    public Item Selected => Items[_index];

    private void CyclePalette()
    {
        var next = _testPalette.Mode switch
        {
            TerminalColorMode.Shadows => TerminalColorMode.Rgb555,
            TerminalColorMode.Rgb555 => TerminalColorMode.Rgb666,
            TerminalColorMode.Rgb666 => TerminalColorMode.Bayer4,
            TerminalColorMode.Bayer4 => TerminalColorMode.Bayer8,
            TerminalColorMode.Bayer8 when _testPalette.Threshold > 0 => TerminalColorMode.Exact,
            _ => TerminalColorMode.Shadows
        };
        _testPalette = _testPalette with { Mode = next };
        ExactColors = false;
    }

    private string TestLabel()
    {
        string name = _testPalette.Mode switch
        {
            TerminalColorMode.Rgb555 => "555",
            TerminalColorMode.Rgb666 => "666",
            TerminalColorMode.Bayer4 => "BAYER4",
            TerminalColorMode.Bayer8 => "BAYER8",
            TerminalColorMode.Shadows => "DARK",
            _ => "888"
        };
        return _testPalette.Threshold > 0 ? $"{name} T{_testPalette.Threshold}" : name;
    }

    private void CycleSsaa()
    {
        Settings.AntiAliasing = Settings.AntiAliasing switch
        {
            AntiAliasing.Off => AntiAliasing.Ssaa2,
            AntiAliasing.Ssaa2 => AntiAliasing.Ssaa4,
            AntiAliasing.Ssaa4 when Settings.Mode == RenderMode.Realtime => AntiAliasing.Adaptive,
            AntiAliasing.Adaptive => AntiAliasing.Smaa,
            _ => AntiAliasing.Off
        };
    }

    private void TogglePause()
    {
        Paused = !Paused;
        Settings.Budget.Reset();
        if (!Paused) Settings.Progressive = false;
    }

    private void ToggleProgressive()
    {
        Settings.Progressive = !Settings.Progressive;
        if (Settings.Progressive) Paused = true;
    }

    private static string SsaaLabel(RenderSettings settings)
    {
        if (settings.AdaptiveSsaa) return "ADAPT";
        if (settings.AntiAliasing == AntiAliasing.Smaa) return "SMAA";
        return settings.Ssaa == 0 ? "OFF" : $"{settings.Ssaa}X";
    }

    private static string OnOff(bool value) => value ? "ON" : "OFF";

    /// <summary>Returns true when the menu owns this frame's input, including the closing key.</summary>
    public bool HandleInput(InputFrame input)
    {
        bool wasOpen = IsOpen;
        if (input.WasPressed(InputKey.Escape)) IsOpen = false;
        else if (input.WasPressed(InputKey.F10))
        {
            Hidden = !Hidden;
            IsOpen = false;
        }
        else if (input.WasPressed(InputKey.F2))
        {
            Hidden = false;
            IsOpen = !IsOpen;
        }
        else if (input.WasPressed(InputKey.F9))
        {
            Hidden = false;
            ShowStats = IsOpen || !ShowStats;
            IsOpen = false;
        }
        else if (IsOpen) Navigate(input);

        return wasOpen || IsOpen;
    }

    private void Navigate(InputFrame input)
    {
        int page = Step(input, InputKey.Left, InputKey.Right);
        if (page != 0)
        {
            _page = (_page + page + PageCount) % PageCount;
            _index = 0;
        }
        int row = Step(input, InputKey.Up, InputKey.Down);
        _index = (_index + row + Items.Length) % Items.Length;
        if ((input.WasPressed(InputKey.Enter) || input.WasPressed(InputKey.NumPadEnter)) && Selected.Available(Settings))
            Selected.Change(this);
    }

    private static int Step(InputFrame input, InputKey previous, InputKey next) =>
        (input.WasPressed(next) ? 1 : 0) - (input.WasPressed(previous) ? 1 : 0);
}
