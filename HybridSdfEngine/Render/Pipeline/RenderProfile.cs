using HybridSdfEngine.SDF.Tracing;

namespace HybridSdfEngine.Render;

/// <summary>Validated pass order. Build a separate profile for each concurrently active renderer.</summary>
public sealed class RenderProfile
{
    public IReadOnlyList<IRenderPass> Passes { get; }
    public Func<SceneTracer, IRayRenderer>? RendererFactory { get; }
    internal FrameBuffers Required { get; }
    internal bool WritesLinear { get; }

    internal RenderProfile(IRenderPass[] passes, Func<SceneTracer, IRayRenderer>? factory)
    {
        RendererFactory = factory;
        Passes = Array.AsReadOnly(passes);
        var names = new HashSet<string>(StringComparer.Ordinal);
        FrameBuffers available = FrameBuffers.None;
        foreach (var pass in passes)
        {
            if (string.IsNullOrWhiteSpace(pass.Name) || pass.Name.StartsWith('$') || !names.Add(pass.Name))
                throw new ArgumentException($"Invalid or duplicate pass name '{pass.Name}'.");
            Validate(pass, available);
            Required |= pass.Inputs;
            if (available != FrameBuffers.None && pass.Outputs.HasFlag(FrameBuffers.Linear)) WritesLinear = true;
            available |= pass.Outputs;
        }
        if (!available.HasFlag(FrameBuffers.Display))
            throw new ArgumentException("Output requires Display. Add a linear-to-display pass.");
    }

    private static void Validate(IRenderPass pass, FrameBuffers available)
    {
        if (pass.QualityLevels < 1 || !Enum.IsDefined(pass.Scale))
            throw new ArgumentException($"{pass.Name}: invalid quality or scale.");
        var missing = pass.Inputs & ~available;
        if (missing != 0) throw new ArgumentException($"{pass.Name}: missing input {missing}.");
        if (available != FrameBuffers.None && pass is TracePass)
            throw new ArgumentException($"{pass.Name}: ray tracing must be the first pass.");
        if (available == FrameBuffers.None && !pass.Outputs.HasFlag(FrameBuffers.Linear))
            throw new ArgumentException($"{pass.Name}: first pass must produce Linear.");
        if (pass.Scale == PassScale.Half && pass.Outputs != FrameBuffers.Occlusion)
            throw new ArgumentException($"{pass.Name}: only Occlusion supports a half-size target.");
        ValidateColor(pass, available.HasFlag(FrameBuffers.Display));
    }

    private static void ValidateColor(IRenderPass pass, bool displayReady)
    {
        if (displayReady &&
            (pass.Inputs.HasFlag(FrameBuffers.Linear) || pass.Outputs.HasFlag(FrameBuffers.Linear)))
            throw new ArgumentException($"{pass.Name}: Linear color cannot follow Display.");
        if (pass.Outputs.HasFlag(FrameBuffers.Display) &&
            !pass.Inputs.HasFlag(displayReady ? FrameBuffers.Display : FrameBuffers.Linear))
            throw new ArgumentException($"{pass.Name}: invalid color conversion to Display.");
    }
}

public sealed class RenderProfileBuilder
{
    private readonly List<IRenderPass> _passes = [new TracePass(), new GammaPass(), new SmaaPass()];
    private Func<SceneTracer, IRayRenderer>? _factory;

    public RenderProfileBuilder WithRenderer(Func<SceneTracer, IRayRenderer> factory)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        return this;
    }

    private int Index(string name)
    {
        int i = _passes.FindIndex(p => p.Name == name);
        return i >= 0 ? i : throw new ArgumentException($"Unknown pass '{name}'.", nameof(name));
    }

    public RenderProfileBuilder Before(string name, IRenderPass pass)
    {
        ArgumentNullException.ThrowIfNull(pass);
        _passes.Insert(Index(name), pass);
        return this;
    }

    public RenderProfileBuilder After(string name, IRenderPass pass)
    {
        ArgumentNullException.ThrowIfNull(pass);
        _passes.Insert(Index(name) + 1, pass);
        return this;
    }

    public RenderProfileBuilder Replace(string name, IRenderPass pass)
    {
        _passes[Index(name)] = pass ?? throw new ArgumentNullException(nameof(pass));
        return this;
    }

    public RenderProfileBuilder Disable(string name)
    {
        _passes.RemoveAt(Index(name));
        return this;
    }

    public RenderProfile Build() => new(_passes.ToArray(), _factory);
}
