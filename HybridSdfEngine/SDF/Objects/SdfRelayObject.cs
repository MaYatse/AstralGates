using HybridSdfEngine.Acceleration;
using HybridSdfEngine.SDF.Tracing;
using HybridSdfEngine.Textures;
using System.Numerics;

namespace HybridSdfEngine.SDF.Objects;

/// <summary>
/// A surface defined by a signed distance function in object space. Its absolute value must
/// never exceed the distance to the surface. Callbacks run concurrently during rendering.
/// </summary>
public sealed class SdfRelayObject : SdfPrimitive, IBoundedObject
{
    private readonly Func<Vector3, float, float> _distance;
    private bool IsHeightField { get; init; }

    public SdfRelayObject(Vector3 position, Func<Vector3, float, float> distance) : base(position)
    {
        ArgumentNullException.ThrowIfNull(distance);
        _distance = distance;
    }

    public SdfRelayObject(Vector3 position, Func<Vector3, float> distance)
        : this(position, IgnoreTime(distance)) { }

    public SdfRelayObject(Func<Vector3, float, float> distance) : this(Vector3.Zero, distance) { }
    public SdfRelayObject(Func<Vector3, float> distance) : this(Vector3.Zero, distance) { }

    private static Func<Vector3, float, float> IgnoreTime(Func<Vector3, float> distance)
    {
        ArgumentNullException.ThrowIfNull(distance);
        return (point, _) => distance(point);
    }

    /// <summary>Caller-controlled seconds. Change only between frames.</summary>
    public float Time
    {
        get;
        set
        {
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            field = value;
        }
    }

    /// <summary>Optional local outward normal or gradient. Defaults to central differences.</summary>
    public Func<Vector3, float, Vector3>? NormalFunction { get; init; }
    public Func<Vector3, float, Vector2>? UvMapping { get; init; }

    /// <summary>Local direction of increasing U for a custom mapping.</summary>
    public Func<Vector3, float, Vector3>? TangentFunction { get; init; }

    public float NormalEpsilon
    {
        get;
        init
        {
            ValidatePositive(value, nameof(NormalEpsilon));
            field = value;
        }
    } = 0.001f;

    /// <summary>
    /// Optional local half-extents for BVH pruning. At every time, distance to this box must be
    /// a lower bound on the absolute distance returned by the callback.
    /// </summary>
    public Vector3? BoundsHalfSize
    {
        get;
        init
        {
            if (value is { } size)
            {
                ValidateVector(size, nameof(BoundsHalfSize));
                if (size.X <= 0 || size.Y <= 0 || size.Z <= 0)
                    throw new ArgumentOutOfRangeException(nameof(BoundsHalfSize));
            }
            field = value;
        }
    }

    public Aabb GetBounds() => BoundsHalfSize is { } size ? WorldBounds(size) : Aabb.Unbounded;

    /// <summary>
    /// Constructs the graph y = height(x, z, time), negative below the surface.
    /// maxSlope must bound the length of the spatial gradient of height at all times.
    /// </summary>
    public static SdfRelayObject FromHeightField(Vector3 position,
        Func<float, float, float, float> height, float maxSlope)
    {
        ArgumentNullException.ThrowIfNull(height);
        if (!float.IsFinite(maxSlope) || maxSlope < 0) throw new ArgumentOutOfRangeException(nameof(maxSlope));
        float scale = 1 / float.Hypot(1, maxSlope);
        return new SdfRelayObject(position, (p, t) => (p.Y - height(p.X, p.Z, t)) * scale)
        {
            IsHeightField = true
        };
    }

    protected override float LocalDistance(Vector3 point)
    {
        float distance = _distance(point, Time);
        if (!float.IsFinite(distance))
            throw new InvalidOperationException("The SDF callback must return a finite distance.");
        return distance;
    }

    internal TextureContext SampleContext(Vector3 point, TraceCounters.Worker stats)
    {
        var local = ToLocalPoint(point);
        return CreateTextureContext(point, local, LocalNormal(local, stats));
    }

    internal Vector3 SampleNormal(Vector3 point, TraceCounters.Worker stats) =>
        ToWorldDirection(LocalNormal(ToLocalPoint(point), stats));

    protected override Vector3 LocalNormal(Vector3 point) => LocalNormal(point, null);

    private Vector3 LocalNormal(Vector3 point, TraceCounters.Worker? stats)
    {
        if (NormalFunction is { } normal)
        {
            Vector3 supplied = normal(point, Time);
            if (TryNormalize(supplied, out var unit)) return unit;
        }

        if (stats != null) stats.NormalFields += 6;
        var x = Vector3.UnitX * NormalEpsilon;
        var y = Vector3.UnitY * NormalEpsilon;
        var z = Vector3.UnitZ * NormalEpsilon;
        var gradient = new Vector3(
            LocalDistance(point + x) - LocalDistance(point - x),
            LocalDistance(point + y) - LocalDistance(point - y),
            LocalDistance(point + z) - LocalDistance(point - z));
        return TryNormalize(gradient, out var result) ? result : Vector3.UnitY;
    }

    private static bool TryNormalize(Vector3 vector, out Vector3 unit)
    {
        float length = vector.Length();
        if (length > 0 && float.IsFinite(length))
        {
            unit = vector / length;
            return true;
        }
        unit = default;
        return false;
    }

    protected override Vector2 LocalUv(Vector3 point, Vector3 normal)
    {
        if (UvMapping is { } map)
        {
            Vector2 uv = map(point, Time);
            if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y))
                throw new InvalidOperationException("The UV callback must return finite coordinates.");
            return uv;
        }

        var (u, v) = Projection(normal);
        return new(Vector3.Dot(point, u), Vector3.Dot(point, v));
    }

    protected override Vector3 LocalTangent(Vector3 point, Vector3 normal)
    {
        if (TangentFunction is { } tangent)
        {
            Vector3 u = tangent(point, Time);
            var projected = Vector3.Cross(Vector3.Cross(normal, u), normal);
            if (TryNormalize(projected, out var result)) return result;
        }
        var (axisU, axisV) = Projection(normal);
        return TryNormalize(Vector3.Cross(axisV, normal), out var direction) ? direction : axisU;
    }

    // Project on the face most closely aligned with the normal, keeping a right-handed frame.
    private (Vector3 U, Vector3 V) Projection(Vector3 normal)
    {
        if (IsHeightField) return (Vector3.UnitX, -Vector3.UnitZ);
        var n = Vector3.Abs(normal);
        if (n.X >= n.Y && n.X >= n.Z) return (-MathF.Sign(normal.X) * Vector3.UnitZ, Vector3.UnitY);
        if (n.Y >= n.Z) return (Vector3.UnitX, -MathF.Sign(normal.Y) * Vector3.UnitZ);
        return (MathF.Sign(normal.Z) * Vector3.UnitX, Vector3.UnitY);
    }
}
