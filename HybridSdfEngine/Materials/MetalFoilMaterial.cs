using HybridSdfEngine.Materials.Scattering;
using HybridSdfEngine.Textures;
using System.Numerics;

namespace HybridSdfEngine.Materials;

/// <summary>Procedural metal leaf. Relief, tint and roughness share one object-space pattern.</summary>
public sealed class MetalFoilMaterial : IMaterial
{
    public Vector3 Color { get; }
    public float Scale { get; }
    public int Seed { get; }

    public MetalFoilMaterial(Vector3 color, float scale = 1, int seed = 0)
    {
        MaterialValidation.Color(color, nameof(color));
        if (!float.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        Color = Vector3.Clamp(color, Vector3.Zero, Vector3.One);
        Scale = scale;
        Seed = seed;
    }

    public MaterialSample Sample(in TextureContext context)
    {
        // Work in the same frame at all three sample points, including at a UV seam.
        const float step = 0.0008f;
        Vector3 p = GrainSpace(context.LocalPosition * Scale);
        if (!float.IsFinite(p.LengthSquared())) p = Vector3.Zero;
        Vector3 u = GrainSpace(context.LocalTangent);
        Vector3 v = GrainSpace(Vector3.Cross(context.LocalNormal, context.LocalTangent));
        float height = Height(p, out float grain, out float crease);
        float du = (Height(p + step * u, out _, out _) - height) / step;
        float dv = (Height(p + step * v, out _, out _) - height) / step;
        Vector3 normal = Vector3.Normalize(context.GeometricNormal - du * context.Tangent - dv * context.Bitangent);

        // The smallest marks break up the reflection without taking another pair of height samples.
        grain += TextureNoise.Gradient(p * new Vector3(236, 413, 320), Seed + 5);
        float tint = Math.Clamp(0.925f + 0.18f * grain - 0.18f * crease, 0, 1);
        return new(Color * tint, Vector3.Zero, normal)
        {
            Bsdf = MetallicRoughnessBsdf.Instance,
            Metallic = 1,
            Roughness = Math.Clamp(0.345f + 0.12f * grain + 0.05f * crease, 0.22f, 0.5f)
        };
    }

    private static Vector3 GrainSpace(Vector3 p) =>
        new(0.94f * p.X + 0.34f * p.Y, -0.34f * p.X + 0.94f * p.Y, p.Z);

    private float Height(Vector3 p, out float grain, out float crease)
    {
        // Slightly wander the narrow folds so they break up across the finer rolled grain.
        float sheet = TextureNoise.Gradient(p * 2.8f, Seed);
        float ripple = TextureNoise.Gradient(p * 13, Seed + 1);
        float fleck = TextureNoise.Gradient(p * 98, Seed + 2);
        float fold = sheet + 0.13f * ripple + 0.025f * fleck;
        crease = Math.Max(0, 1 - 32 * MathF.Abs(fold));
        p.Y += 0.009f * ripple;
        float streak = TextureNoise.Gradient(p * new Vector3(21, 129, 38), Seed + 3);
        float fine = TextureNoise.Gradient(p * new Vector3(67, 372, 112), Seed + 4);
        grain = streak + 0.65f * fine + 0.45f * fleck;
        return 0.009f * sheet + 0.0016f * ripple + 0.00027f * fleck
            + 0.00041f * streak + 0.00025f * fine - 0.00105f * crease * crease;
    }
}
