using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>A linear RGB texture that also supplies a scalar mask in [0,1] to material slots.</summary>
public abstract class ProceduralTexture : ITexture<Vector3>, ITexture<float>
{
    public float Scale { get; }
    public TextureSpace Space { get; }

    /// <summary>Translation in texture coordinates, applied before scaling.</summary>
    public Vector3 Offset
    {
        get;
        init
        {
            ValidateVector(value, nameof(Offset));
            field = value;
        }
    }

    protected ProceduralTexture(float scale, TextureSpace space)
    {
        if (!float.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        if (!Enum.IsDefined(space)) throw new ArgumentOutOfRangeException(nameof(space));
        Scale = scale;
        Space = space;
    }

    public Vector3 Sample(in TextureContext context)
    {
        var p = (context.Position(Space) + Offset) * Scale;
        return float.IsFinite(p.LengthSquared()) ? Color(p) : Vector3.Zero;
    }

    public float SampleFactor(in TextureContext context) => FactorAt((context.Position(Space) + Offset) * Scale);

    internal float FactorAt(Vector3 point) => float.IsFinite(point.LengthSquared()) ? Factor(point) : 0;

    float ITexture<float>.Sample(in TextureContext context) => SampleFactor(context);

    protected abstract float Factor(Vector3 point);
    protected virtual Vector3 Color(Vector3 point) => new(Factor(point));

    internal static void ValidateVector(Vector3 value, string name)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentOutOfRangeException(name);
    }

    protected static float Unit(float value, string name) =>
        value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(name);

    protected static float Fraction(float value) => value - MathF.Floor(value);
}
