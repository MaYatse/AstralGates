using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Ridged multifractal. Large ridges control the amplitude of finer detail.</summary>
public sealed class MusgraveTexture : ProceduralTexture
{
    public int Seed { get; }
    public int Octaves { get; }
    public float Persistence { get; }

    public MusgraveTexture(float scale = 3, int octaves = 5, float persistence = 0.55f,
        int seed = 0, TextureSpace space = TextureSpace.Local) : base(scale, space)
    {
        if (octaves is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(octaves));
        Octaves = octaves;
        Persistence = Unit(persistence, nameof(persistence));
        Seed = seed;
    }

    protected override float Factor(Vector3 point)
    {
        float sum = 0, weight = 0, amplitude = 1, feedback = 1;
        for (int i = 0; i < Octaves; i++)
        {
            float ridge = Math.Max(0, 1 - MathF.Abs(TextureNoise.Gradient(point, unchecked(Seed + i))));
            float signal = ridge * ridge * feedback;
            feedback = Math.Min(1, signal * 2);
            sum += amplitude * signal;
            weight += amplitude;
            amplitude *= Persistence;
            point *= 2;
        }
        return Math.Clamp(sum / weight, 0, 1);
    }
}
