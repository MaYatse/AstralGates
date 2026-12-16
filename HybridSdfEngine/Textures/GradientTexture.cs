using System.Numerics;

namespace HybridSdfEngine.Textures;

public enum GradientType { Linear, Easing, Quadratic, Diagonal, Radial, Spherical }

/// <summary>Linear gradients run along X. Radial and spherical gradients are centered on the origin.</summary>
public sealed class GradientTexture : ProceduralTexture
{
    public GradientType Type { get; }
    public bool Repeat { get; }

    public GradientTexture(GradientType type = GradientType.Linear, float scale = 1,
        bool repeat = false, TextureSpace space = TextureSpace.UV) : base(scale, space)
    {
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        Type = type;
        Repeat = repeat;
    }

    protected override float Factor(Vector3 point)
    {
        float t = Type switch
        {
            GradientType.Diagonal => (point.X + point.Y) * 0.5f,
            GradientType.Radial => MathF.Atan2(point.Y, point.X) / MathF.Tau + 0.5f,
            GradientType.Spherical => 1 - point.Length(),
            _ => point.X
        };
        t = Repeat ? Fraction(t) : Math.Clamp(t, 0, 1);
        return Type switch
        {
            GradientType.Easing => t * t * (3 - 2 * t),
            GradientType.Quadratic => t * t,
            _ => t
        };
    }
}
