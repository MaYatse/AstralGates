using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Turbulence bends bands into narrow, branching veins.</summary>
public sealed class MarbleTexture : ProceduralTexture
{
    public int Seed { get; }
    public float Distortion { get; }

    public MarbleTexture(float scale = 3, float distortion = 2, int seed = 0,
        TextureSpace space = TextureSpace.Local) : base(scale, space)
    {
        if (!float.IsFinite(distortion) || distortion < 0) throw new ArgumentOutOfRangeException(nameof(distortion));
        Distortion = distortion;
        Seed = seed;
    }

    protected override float Factor(Vector3 point)
    {
        float warp = TextureNoise.Fractal(point, Seed, 5, 0.55f, turbulence: true);
        float phase = point.X + 0.5f * point.Y + Distortion * Math.Min(1, warp);
        float vein = MathF.Abs(MathF.Sin(MathF.PI * Fraction(phase)));
        return MathF.Sqrt(vein);
    }

    protected override Vector3 Color(Vector3 point) =>
        Vector3.Lerp(new(0.023f, 0.036f, 0.06f), new(0.92f, 0.94f, 0.97f), Factor(point));
}
