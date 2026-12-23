using System.Numerics;
using HybridSdfEngine.Acceleration;
using HybridSdfEngine.Materials;
using HybridSdfEngine.Textures;

namespace HybridSdfEngine.SDF.Objects;

/// <summary>Shared rigid transform for SDFs. Position is always the world position of the local origin.</summary>
public abstract class SdfObject : ISdfObject
{
    private Quaternion _rotation = Quaternion.Identity;
    private Quaternion _inverseRotation = Quaternion.Identity;

    protected SdfObject(Vector3 position)
    {
        ValidateVector(position, nameof(position));
        Position = WorldPivot = position;
    }

    public IMaterial? Material { get; set; }
    public Vector3 Position { get; private set; }
    public Vector3 WorldPivot { get; private set; }

    /// <summary>Local pivot in object units. Changing it leaves the current pose untouched.</summary>
    public Vector3 Pivot
    {
        get;
        set
        {
            Vector3 world = ToWorldPoint(value);
            ValidateVector(world, nameof(Pivot));
            field = value;
            WorldPivot = world;
        }
    }

    public void Move(Vector3 axis) => Set(Position + axis);

    /// <summary>Places the local origin at position, carrying the pivot with it.</summary>
    public void Set(Vector3 position)
    {
        Vector3 world = position + Vector3.Transform(Pivot, _rotation);
        ValidateVector(world, nameof(position));
        Position = position;
        WorldPivot = world;
    }

    /// <summary>Rotates around a world-space axis through WorldPivot. Angles are in radians.</summary>
    public virtual void Rotate(Vector3 axis, float angle)
    {
        float length = axis.Length();
        if (!float.IsFinite(length) || length <= 0f || !float.IsFinite(angle))
            throw new ArgumentException("Rotation requires a finite nonzero axis and a finite angle.");
        if (angle is 0f) return;

        var delta = Quaternion.CreateFromAxisAngle(axis / length, angle);
        var rotation = Quaternion.Normalize(delta * _rotation);

        // Keep the anchor fixed across successive rotations instead of accumulating position deltas.
        Vector3 position = WorldPivot - Vector3.Transform(Pivot, rotation);
        ValidateVector(position, nameof(angle));
        Position = position;
        _rotation = rotation;
        _inverseRotation = Quaternion.Inverse(rotation);
    }

    public abstract float DistanceTo(Vector3 point);
    public abstract Vector3 GetNormal(Vector3 point);
    public abstract TextureContext GetTextureContext(Vector3 point);

    protected Vector3 ToWorldPoint(Vector3 point) => Position + Vector3.Transform(point, _rotation);
    protected Vector3 ToLocalPoint(Vector3 point) => ToLocalDirection(point - Position);
    protected Vector3 ToLocalDirection(Vector3 direction) => Vector3.Transform(direction, _inverseRotation);
    protected Vector3 ToWorldDirection(Vector3 direction) => Vector3.Normalize(Vector3.Transform(direction, _rotation));
    protected Aabb WorldBounds(Vector3 halfSize) => Aabb.Oriented(Position, halfSize, _rotation);

    protected static void ValidateVector(Vector3 value, string name)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentException("Coordinates must be finite.", name);
    }
}
