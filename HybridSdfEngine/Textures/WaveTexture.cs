using System.Numerics;

namespace HybridSdfEngine.Textures;

public enum WavePattern { Bands, BandsY, BandsZ, Rings, Spheres }
public enum WaveProfile { Sine, Saw, Triangle }

/// <summary>Periodic stripes or concentric waves. Phase and noise displacement are in cycles.</summary>
public sealed class WaveTexture : ProceduralTexture
{
    public WavePattern Pattern { get; }
    public WaveProfile Profile { get; }
    public float Distortion { get; }
    public float Phase { get; }
    public int Seed { get; }

    public WaveTexture(float scale = 5, WavePattern pattern = WavePattern.Bands,
        WaveProfile profile = WaveProfile.Sine, float distortion = 0, float phase = 0,
        int seed = 0, TextureSpace space = TextureSpace.Local) : base(scale, space)
    {
        if (!Enum.IsDefined(pattern)) throw new ArgumentOutOfRangeException(nameof(pattern));
        if (!Enum.IsDefined(profile)) throw new ArgumentOutOfRangeException(nameof(profile));
        if (!float.IsFinite(distortion) || distortion < 0) throw new ArgumentOutOfRangeException(nameof(distortion));
        if (!float.IsFinite(phase)) throw new ArgumentOutOfRangeException(nameof(phase));
        Pattern = pattern;
        Profile = profile;
        Distortion = distortion;
        Phase = Fraction(phase);
        Seed = seed;
    }

    protected override float Factor(Vector3 point)
    {
        float distance = Pattern switch
        {
            WavePattern.BandsY => point.Y,
            WavePattern.BandsZ => point.Z,
            WavePattern.Rings => new Vector2(point.X, point.Y).Length(),
            WavePattern.Spheres => point.Length(),
            _ => point.X
        };
        if (Distortion > 0)
            distance += Distortion * Math.Clamp(TextureNoise.Fractal(point * 0.5f, Seed, 3, 0.5f), -1, 1);
        float t = Fraction(distance + Phase);
        return Profile switch
        {
            WaveProfile.Saw => t,
            WaveProfile.Triangle => 1 - MathF.Abs(t * 2 - 1),
            _ => 0.5f + 0.5f * MathF.Sin(t * MathF.Tau)
        };
    }
}
