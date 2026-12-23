using System.Numerics;
using HybridSdfEngine.Textures;

namespace HybridSdfEngine.SDF.Objects;

public class SdfPlane : SdfObject, IRayIntersectable
{
    private Vector3 _normal, _tangent;
    private readonly Vector3 _localNormal, _localTangent;

    public SdfPlane(Vector3 position, Vector3 normal) : base(position)
    {
        _normal = NormalizeNormal(normal);
        _localNormal = _normal;
        _tangent = TextureContext.CreateTangent(_normal);
        _localTangent = _tangent;
    }

    public override float DistanceTo(Vector3 point) => Vector3.Dot(point - Position, _normal);

    public bool TryIntersect(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
    {
        float offset = Vector3.Dot(Position - origin, _normal);
        float denominator = Vector3.Dot(direction, _normal);
        distance = 0f;
        // A ray on the surface already intersects it, including a coplanar ray.
        if (offset == 0f) return true;
        if (denominator == 0f) return false;

        distance = offset / denominator;
        return distance >= 0f && distance <= maxDistance;
    }

    public override void Rotate(Vector3 axis, float angle)
    {
        base.Rotate(axis, angle);
        _normal = ToWorldDirection(_localNormal);
        _tangent = ToWorldDirection(_localTangent);
    }

    public override Vector3 GetNormal(Vector3 point) => _normal;

    public override TextureContext GetTextureContext(Vector3 point)
    {
        Vector3 offset = point - Position;
        Vector3 bitangent = Vector3.Cross(_normal, _tangent);
        return new(point, ToLocalDirection(offset), _normal, _localNormal,
            new(Vector3.Dot(offset, _tangent), Vector3.Dot(offset, bitangent)), _tangent, bitangent)
            { LocalTangent = _localTangent };
    }

    private static Vector3 NormalizeNormal(Vector3 normal)
    {
        float length = normal.Length();
        if (!float.IsFinite(length) || length <= 0f)
            throw new ArgumentException("Plane normal must be finite and nonzero.", nameof(normal));
        return normal / length;
    }
}
