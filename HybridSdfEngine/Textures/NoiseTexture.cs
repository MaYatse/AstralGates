using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Multi-octave gradient noise. Turbulence folds each octave about zero before mixing.</summary>
public sealed class NoiseTexture : ProceduralTexture
{
    public int Seed { get; }
    public int Octaves { get; }
    public float Persistence { get; }
    public bool Turbulence { get; }

    public NoiseTexture(float scale = 4, int octaves = 4, float persistence = 0.5f, int seed = 0,
        TextureSpace space = TextureSpace.Local, bool turbulence = false) : base(scale, space)
    {
        if (octaves is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(octaves));
        Octaves = octaves;
        Persistence = Unit(persistence, nameof(persistence));
        Seed = seed;
        Turbulence = turbulence;
    }

    protected override float Factor(Vector3 point)
    {
        float value = TextureNoise.Fractal(point, Seed, Octaves, Persistence, Turbulence);
        return Math.Clamp(Turbulence ? value * 1.5f : 0.5f + value, 0, 1);
    }
}
