using System.Numerics;

namespace HybridSdfEngine.Textures;

public enum VoronoiFeature { F1, F2, F2MinusF1, Cell }

/// <summary>One jittered site per cell. UV uses a 2D diagram, local and world space use 3D.</summary>
public sealed class VoronoiTexture : ProceduralTexture
{
    private static readonly Vector3[] Plane = Neighbors(0);
    private static readonly Vector3[] Volume = Neighbors(2);

    // Search the current cell first, then its immediate neighbors, then the outer shell.
    private static Vector3[] Neighbors(int depth) =>
        (from z in Enumerable.Range(-depth, 2 * depth + 1)
         from y in Enumerable.Range(-2, 5)
         from x in Enumerable.Range(-2, 5)
         orderby x * x + y * y + z * z
         select new Vector3(x, y, z)).ToArray();

    private readonly Vector3[] _neighbors;
    private readonly Vector3 _jitter;
    private readonly bool _needSecond;

    public VoronoiFeature Feature { get; }
    public float Jitter { get; }
    public int Seed { get; }

    public VoronoiTexture(float scale = 5, VoronoiFeature feature = VoronoiFeature.F1,
        float jitter = 1, int seed = 0, TextureSpace space = TextureSpace.Local) : base(scale, space)
    {
        if (!Enum.IsDefined(feature)) throw new ArgumentOutOfRangeException(nameof(feature));
        Feature = feature;
        Jitter = Unit(jitter, nameof(jitter));
        Seed = seed;
        _needSecond = feature is VoronoiFeature.F2 or VoronoiFeature.F2MinusF1;
        _neighbors = space == TextureSpace.UV ? Plane : Volume;
        _jitter = new Vector3(Jitter, Jitter, space == TextureSpace.UV ? 0 : Jitter);
    }

    protected override Vector3 Color(Vector3 point) => Feature == VoronoiFeature.Cell
        ? TextureNoise.Channels(Find(point).Id) : new Vector3(Factor(point));

    protected override float Factor(Vector3 point)
    {
        var (first, second, id) = Find(point);
        float value = Feature switch
        {
            VoronoiFeature.Cell => TextureNoise.Value(id),
            VoronoiFeature.F2 => MathF.Sqrt(second),
            VoronoiFeature.F2MinusF1 => MathF.Sqrt(second) - MathF.Sqrt(first),
            _ => MathF.Sqrt(first)
        };
        return Math.Min(1, value);
    }

    private (float First, float Second, uint Id) Find(Vector3 point)
    {
        // Keep a UV sample and every site on the central plane of the z = 0 cell.
        if (Space == TextureSpace.UV) point.Z = 0.5f;
        var cell = TextureNoise.Floor(point);
        var relative = point - cell - new Vector3(0.5f);
        var half = _jitter * 0.5f;
        float first = float.PositiveInfinity, second = float.PositiveInfinity;
        uint id = 0;

        foreach (var offset in _neighbors)
        {
            float limit = _needSecond ? second : first;
            // An offset of two cells cannot contribute within a radius of one.
            if (limit <= 1 && offset.LengthSquared() >= 4) break;
            Vector3 delta = offset - relative;
            var bound = Vector3.Max(Vector3.Abs(delta) - half, Vector3.Zero);
            if (bound.LengthSquared() >= limit) continue;

            var neighbor = cell + offset;
            uint h = TextureNoise.Hash((int)neighbor.X, (int)neighbor.Y, (int)neighbor.Z, Seed);
            delta += TextureNoise.Channels(h) * _jitter - half;
            float distance = delta.LengthSquared();
            if (distance < first)
            {
                second = first;
                first = distance;
                id = h;
            }
            else second = Math.Min(second, distance);
        }
        return (first, second, id);
    }
}
