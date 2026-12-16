using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Oriented 2D noise from localized waves. Local and world space project onto XY.</summary>
public sealed class GaborTexture : ProceduralTexture
{
    public float Frequency { get; }
    public float Angle { get; }
    public float Spread { get; }
    public int Seed { get; }

    public GaborTexture(float scale = 6, float frequency = 3, float angle = 0.4f, float spread = 0.4f,
        int seed = 0, TextureSpace space = TextureSpace.UV) : base(scale, space)
    {
        if (!float.IsFinite(frequency) || frequency <= 0 || frequency > 1024) throw new ArgumentOutOfRangeException(nameof(frequency));
        if (!float.IsFinite(angle)) throw new ArgumentOutOfRangeException(nameof(angle));
        Spread = Unit(spread, nameof(spread));
        Frequency = frequency;
        Angle = angle;
        Seed = seed;
    }

    protected override float Factor(Vector3 point)
    {
        var cell = TextureNoise.Floor(point);
        var f = point - cell;
        float sum = 0;
        for (int y = -1; y <= 1; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                int u = (int)cell.X + x, v = (int)cell.Y + y;
                var site = TextureNoise.Channels(TextureNoise.Hash(u, v, 0, Seed));
                float dx = f.X - x - site.X, dy = f.Y - y - site.Y;
                float r2 = dx * dx + dy * dy;
                if (r2 >= 1) continue;
                float angle = Angle + (site.Z - 0.5f) * Spread * MathF.PI;
                var (sin, cos) = MathF.SinCos(angle);
                float phase = TextureNoise.Value(TextureNoise.Hash(u, v, 1, Seed));
                float wave = MathF.Cos(MathF.Tau * ((dx * cos + dy * sin) * Frequency + phase));
                sum += (MathF.Exp(-4 * r2) - 0.018315639f) * wave;
            }
        }
        return Math.Clamp(0.5f + 0.5f * sum, 0, 1);
    }
}
