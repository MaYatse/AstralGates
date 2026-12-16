using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Color interference from successive trigonometric coordinate distortions.</summary>
public sealed class MagicTexture : ProceduralTexture
{
    public int Depth { get; }
    public float Distortion { get; }

    public MagicTexture(float scale = 2, int depth = 3, float distortion = 1.4f,
        TextureSpace space = TextureSpace.Local) : base(scale, space)
    {
        if (depth is < 0 or > 12) throw new ArgumentOutOfRangeException(nameof(depth));
        if (!float.IsFinite(distortion) || distortion < 0) throw new ArgumentOutOfRangeException(nameof(distortion));
        Depth = depth;
        Distortion = distortion;
    }

    protected override Vector3 Color(Vector3 point)
    {
        Vector3 p = point * MathF.Tau;
        var phase = new Vector3(p.X + p.Y + p.Z, p.X - p.Y + p.Z, p.Y - p.Z);
        var c = new Vector3(MathF.Sin(phase.X), MathF.Cos(phase.Y), MathF.Sin(phase.Z));
        for (int i = 0; i < Depth; i++)
        {
            c = new Vector3(
                MathF.Sin(phase.X + Distortion * c.Y),
                MathF.Cos(phase.Y + Distortion * c.Z),
                MathF.Sin(phase.Z + Distortion * c.X));
        }
        return c * 0.5f + new Vector3(0.5f);
    }

    protected override float Factor(Vector3 point) => Vector3.Dot(Color(point), new Vector3(1f / 3));
}
