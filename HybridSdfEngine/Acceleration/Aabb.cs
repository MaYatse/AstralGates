using System.Numerics;

namespace HybridSdfEngine.Acceleration;

/// <summary>World-space enclosing box. For marching, distance to this box must bound
/// the absolute distance estimate from below, including for custom objects.</summary>
public interface IBoundedObject
{
    Aabb GetBounds();
}

public readonly record struct Aabb(Vector3 Min, Vector3 Max)
{
    /// <summary>Explicitly bypass BVH pruning for a surface with no known finite envelope.</summary>
    public static Aabb Unbounded => new(new Vector3(float.NegativeInfinity), new Vector3(float.PositiveInfinity));

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    internal Vector3 Center => Min * 0.5f + Max * 0.5f;
    internal bool IsValid => Finite(Min) && Finite(Max) && Vector3.Min(Min, Max) == Min;

    internal static Aabb Union(Aabb a, Aabb b) =>
        new(Vector3.Min(a.Min, b.Min), Vector3.Max(a.Max, b.Max));

    internal static Aabb Oriented(Vector3 center, Vector3 halfSize, Quaternion rotation)
    {
        var extents = Vector3.Abs(Vector3.Transform(Vector3.UnitX, rotation)) * halfSize.X
                    + Vector3.Abs(Vector3.Transform(Vector3.UnitY, rotation)) * halfSize.Y
                    + Vector3.Abs(Vector3.Transform(Vector3.UnitZ, rotation)) * halfSize.Z;
        return new(center - extents, center + extents);
    }

    // Round outwards to keep grazing rays and zero-thickness triangles inside.
    internal Aabb Padded()
    {
        Vector3 pad = Vector3.Max(Vector3.One, Vector3.Max(Vector3.Abs(Min), Vector3.Abs(Max))) * 0.00001f;
        return new(Min - pad, Max + pad);
    }

    public float DistanceSquared(Vector3 point)
    {
        Vector3 delta = Vector3.Max(Vector3.Zero, Vector3.Max(Min - point, point - Max));
        return Vector3.Dot(delta, delta);
    }

    internal float Entry(Vector3 origin, Vector3 direction, Vector3 inverse)
    {
        // Common path uses SIMD. Axis-aligned rays must avoid 0 * infinity.
        if (float.IsFinite(inverse.X) && float.IsFinite(inverse.Y) && float.IsFinite(inverse.Z))
        {
            var a = (Min - origin) * inverse;
            var b = (Max - origin) * inverse;
            var near = Vector3.Min(a, b);
            var far = Vector3.Max(a, b);
            float enter = MathF.Max(0, MathF.Max(near.X, MathF.Max(near.Y, near.Z)));
            return enter <= MathF.Min(far.X, MathF.Min(far.Y, far.Z)) ? enter : float.PositiveInfinity;
        }
        float low = 0, high = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            if (direction[i] == 0)
            {
                if (origin[i] < Min[i] || origin[i] > Max[i]) return float.PositiveInfinity;
                continue;
            }
            float a = (Min[i] - origin[i]) / direction[i], b = (Max[i] - origin[i]) / direction[i];
            low = MathF.Max(low, MathF.Min(a, b));
            high = MathF.Min(high, MathF.Max(a, b));
        }
        return low <= high ? low : float.PositiveInfinity;
    }
}
