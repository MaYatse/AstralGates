using HybridSdfEngine.Render.Environment;
using System.Numerics;

namespace AstralGates;

/// <summary>Soft studio lights above the existing floor reflection. Evaluated from direction only.</summary>
internal sealed class StudioReflections(IEnvironmentLight? floor = null) : IEnvironmentLight
{
    private static readonly Vector3 Key = Vector3.Normalize(new(-0.65f, 0.65f, -0.5f));
    private static readonly Vector3 Rim = Vector3.Normalize(new(0.7f, 0.4f, 0.68f));

    public Vector3 SampleSpecular(Vector3 direction, float roughness)
    {
        float blur = roughness * roughness;
        float key = MathF.Exp((Vector3.Dot(direction, Key) - 1) / (0.18f + blur * 0.35f));
        float rim = MathF.Exp((Vector3.Dot(direction, Rim) - 1) / (0.04f + blur * 0.25f));
        float sky = 0.045f + Math.Max(0, direction.Y) * 0.16f;
        float panels = (1.45f * key + 1.8f * rim) / (1 + blur * 2);
        float bounce = MathF.Max(0, -direction.Y) * 0.13f;
        return new Vector3(sky + panels) + (floor?.SampleSpecular(direction, roughness) ?? new Vector3(bounce));
    }

    public Vector3 SampleDiffuse(Vector3 normal) => floor?.SampleDiffuse(normal) ?? Vector3.Zero;
}
