using System.Numerics;
using HybridSdfEngine.Textures;

namespace HybridSdfEngine.SDF.Objects;

/// <summary>Local-space geometry and surface mapping for rigid primitives.</summary>
public abstract class SdfPrimitive(Vector3 position) : SdfObject(position)
{
    public override float DistanceTo(Vector3 point) => LocalDistance(ToLocalPoint(point));
    public override Vector3 GetNormal(Vector3 point) => ToWorldDirection(LocalNormal(ToLocalPoint(point)));

    public override TextureContext GetTextureContext(Vector3 point)
    {
        Vector3 local = ToLocalPoint(point);
        return CreateTextureContext(point, local, LocalNormal(local));
    }

    protected TextureContext CreateTextureContext(Vector3 point, Vector3 local, Vector3 localNormal)
    {
        Vector3 normal = ToWorldDirection(localNormal);
        Vector3 localTangent = LocalTangent(local, localNormal);
        Vector3 tangent = ToWorldDirection(localTangent);
        return new(point, local, normal, localNormal, LocalUv(local, localNormal),
            tangent, Vector3.Cross(normal, tangent)) { LocalTangent = localTangent };
    }

    protected abstract float LocalDistance(Vector3 point);
    protected abstract Vector3 LocalNormal(Vector3 point);
    protected abstract Vector2 LocalUv(Vector3 point, Vector3 normal);
    protected abstract Vector3 LocalTangent(Vector3 point, Vector3 normal);

    protected static void ValidatePositive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0f)
            throw new ArgumentOutOfRangeException(name, "The dimension must be finite and positive.");
    }

    protected static Vector3 RadialDirection(Vector3 point)
    {
        float radius = new Vector2(point.X, point.Z).Length();
        return radius > 0f ? new(point.X / radius, 0f, point.Z / radius) : Vector3.UnitX;
    }

    protected static Vector3 AzimuthTangent(Vector3 point)
    {
        Vector3 radial = RadialDirection(point);
        return new(-radial.Z, 0f, radial.X);
    }
}
