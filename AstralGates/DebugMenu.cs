using HybridSdfEngine.Input;

namespace AstralGates;

/// <summary>Menu navigation never changes the render settings until an item is activated.</summary>
internal sealed class DebugMenu
{
    internal sealed record Item(string Label, Func<RenderSettings, string> Value,
        Action<RenderSettings> Change, bool BsdfOnly = false)
    {
        public bool Available(RenderSettings settings) => !BsdfOnly || settings.Mode == RenderMode.Bsdf;
    }

    private sealed record Page(string Title, Item[] Items);

    private static readonly Page[] Pages =
    [
        new("RENDER",
        [
            new("MODE", s => s.Mode == RenderMode.Bsdf ? "BSDF" : "RT", s => s.ToggleMode()),
            new("SSAA", SsaaLabel, s => s.CycleSsaa()),
            new("DENOISE", s => OnOff(s.SpatialDenoising), s => s.ToggleDenoising(), BsdfOnly: true)
        ]),
        new("SCALE",
        [
            new("SCALE", s => $"{s.ScalePercent}%", s => s.CycleScale()),
            new("AUTO", s => OnOff(s.AutoScale), s => s.ToggleAutoScale())
        ]),
        new("PLAYBACK",
        [
            new("PAUSE", s => OnOff(s.Paused), s => s.TogglePause()),
            new("ACCUM", s => OnOff(s.Progressive), s => s.ToggleProgressive(), BsdfOnly: true)
        ])
    ];

    private int _page, _index;

    public RenderSettings Settings { get; } = new();
    public bool IsOpen { get; private set; }
    public bool ShowStats { get; private set; }
    public bool Hidden { get; private set; }
    public static int PageCount => Pages.Length;
    public static string TitleAt(int index) => Pages[index].Title;
    public string Title => TitleAt(_page);
    public ReadOnlySpan<Item> Items => Pages[_page].Items;
    public Item Selected => Items[_index];

    private static string SsaaLabel(RenderSettings settings)
    {
        if (settings.AdaptiveSsaa) return "ADAPT";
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
            _page = (_page + page + Pages.Length) % Pages.Length;
            _index = 0;
        }
        int row = Step(input, InputKey.Up, InputKey.Down);
        _index = (_index + row + Items.Length) % Items.Length;
        if ((input.WasPressed(InputKey.Enter) || input.WasPressed(InputKey.NumPadEnter)) && Selected.Available(Settings))
            Selected.Change(Settings);
    }

    private static int Step(InputFrame input, InputKey previous, InputKey next) =>
        (input.WasPressed(next) ? 1 : 0) - (input.WasPressed(previous) ? 1 : 0);
}
