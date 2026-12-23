using System.Numerics;

namespace HybridSdfEngine.Textures;

/// <summary>Plain weave. Warp and weft alternate at each crossing on the UV grid.</summary>
public sealed class WeaveTexture(float scale = 32) : ProceduralTexture(scale, TextureSpace.UV)
{
    protected override float Factor(Vector3 point)
    {
        float x = point.X * 2, y = point.Y;
        float warp = MathF.Sin(MathF.PI * Fraction(x));
        float weft = MathF.Sin(MathF.PI * Fraction(y));
        int parity = ((int)MathF.Floor(x) ^ (int)MathF.Floor(y)) & 1;
        float lift = parity == 0 ? 0.45f : -0.45f;
        return Math.Max(warp * (0.55f + lift * weft), weft * (0.55f - lift * warp));
    }
}
