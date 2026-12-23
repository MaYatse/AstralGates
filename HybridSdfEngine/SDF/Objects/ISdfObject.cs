using System.Numerics;

using HybridSdfEngine.Materials;
using HybridSdfEngine.Textures;

namespace HybridSdfEngine.SDF.Objects;

public interface ISdfObject
{
    IMaterial? Material => null;
    TextureContext GetTextureContext(Vector3 point) => TextureContext.ForWorld(point, GetNormal(point));
    float DistanceTo(Vector3 point);
    void Move(Vector3 axis);
    void Set(Vector3 position);
    /// <summary>Local point held fixed by Rotate. Custom objects default to a fixed origin.</summary>
    Vector3 Pivot
    {
        get => Vector3.Zero;
        set
        {
            if (value != Vector3.Zero) throw new NotSupportedException("This SDF has a fixed pivot.");
        }
    }

    /// <summary>Rotates by an angle in radians about a world-space axis through Pivot.</summary>
    void Rotate(Vector3 axis, float angle);
    Vector3 GetNormal(Vector3 point)
    {
        const float epsilon = 0.001f;
        var dx = new Vector3(epsilon, 0, 0);
        var dy = new Vector3(0, epsilon, 0);
        var dz = new Vector3(0, 0, epsilon);
        var gradient = new Vector3(
            DistanceTo(point + dx) - DistanceTo(point - dx),
            DistanceTo(point + dy) - DistanceTo(point - dy),
            DistanceTo(point + dz) - DistanceTo(point - dz)
        );
        return Vector3.Normalize(gradient);
    }
}
