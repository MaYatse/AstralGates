using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Uncorrelated color per lattice cell. The scalar output is a single random value per cell.</summary>
public sealed class WhiteNoiseTexture(float scale = 64, int seed = 0, TextureSpace space = TextureSpace.Local)
    : ProceduralTexture(scale, space)
{
    public int Seed { get; } = seed;

    private uint Cell(Vector3 point)
    {
        var p = TextureNoise.Floor(point);
        return TextureNoise.Hash((int)p.X, (int)p.Y, (int)p.Z, Seed);
    }

    protected override Vector3 Color(Vector3 point) => TextureNoise.Channels(Cell(point));
    protected override float Factor(Vector3 point) => TextureNoise.Value(Cell(point));
}
