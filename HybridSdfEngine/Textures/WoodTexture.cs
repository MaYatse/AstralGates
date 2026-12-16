using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Growth rings around Z with low-frequency warp and a finer grain.</summary>
public sealed class WoodTexture(float scale = 12, int seed = 0, TextureSpace space = TextureSpace.Local)
    : ProceduralTexture(scale, space)
{
    public int Seed { get; } = seed;

    protected override float Factor(Vector3 point)
    {
        float warp = TextureNoise.Fractal(point * 0.22f, Seed, 3, 0.5f);
        float radius = new Vector2(point.X, point.Y).Length();
        float ring = Fraction(radius + warp * 1.2f);
        float grain = TextureNoise.Gradient(point * new Vector3(3, 3, 0.25f), Seed);
        return Math.Clamp(0.2f + 0.7f * MathF.Sqrt(ring) + 0.15f * grain, 0, 1);
    }

    protected override Vector3 Color(Vector3 point) =>
        Vector3.Lerp(new(0.075f, 0.018f, 0.005f), new(0.72f, 0.34f, 0.095f), Factor(point));
}
