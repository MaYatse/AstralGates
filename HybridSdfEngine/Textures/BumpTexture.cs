using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Converts a procedural height field to a tangent-space RGB normal map.</summary>
public sealed class BumpTexture : ITexture<Vector3>
{
    public ProceduralTexture Height { get; }
    public float Strength { get; }

    public BumpTexture(ProceduralTexture height, float strength = 0.1f)
    {
        ArgumentNullException.ThrowIfNull(height);
        if (!float.IsFinite(strength) || strength < 0) throw new ArgumentOutOfRangeException(nameof(strength));
        Height = height;
        Strength = strength;
    }

    public Vector3 Sample(in TextureContext context)
    {
        // Step in pattern units so changing the texture frequency preserves the slope.
        const float step = 0.04f;
        Vector3 p = (context.Position(Height.Space) + Height.Offset) * Height.Scale;
        var (u, v) = Height.Space switch
        {
            TextureSpace.Local => (context.LocalTangent, Vector3.Cross(context.LocalNormal, context.LocalTangent)),
            TextureSpace.World => (context.Tangent, context.Bitangent),
            _ => (Vector3.UnitX, Vector3.UnitY)
        };
        float h = Height.FactorAt(p);
        float dx = (h - Height.FactorAt(p + step * u)) * Strength;
        float dy = (h - Height.FactorAt(p + step * v)) * Strength;
        Vector3 normal = Vector3.Normalize(new Vector3(dx, dy, step));
        return normal * 0.5f + new Vector3(0.5f);
    }
}
