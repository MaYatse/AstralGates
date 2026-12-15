using System.Numerics;
using HybridSdfEngine.Acceleration;

namespace HybridSdfEngine.SDF.Light;

/// <summary>Choose the strongest incident samples before evaluating the BSDF and tracing shadows.
/// A node's peak power divided by minimum squared distance bounds every local light in it.</summary>
internal ref struct LightSelection(ReadOnlySpan<ILight> sources, Vector3 point, Span<int> ids, Span<float> weights)
{
    private readonly ReadOnlySpan<ILight> lights = sources;
    private readonly Span<int> indices = ids;
    private readonly Span<float> scores = weights;
    private int _count;
    private readonly float Cutoff => _count == scores.Length ? scores[^1] : 0;

    public static Bvh.Entry? Measure(int index, ILight light)
    {
        Vector3 position;
        float area = 1;
        switch (light)
        {
            case PointLight p: position = p.Position; break;
            case SpotLight s: position = s.Position; break;
            case AreaLight a:
                position = a.Position;
                area = a.Size.X * a.Size.Y;
                break;
            default: return null; // Sun and arbitrary user lights are global.
        }
        float power = Peak(Vector3.Abs(light.Color)) * MathF.Abs(light.Intensity) * area;
        if (!float.IsFinite(power)) power = float.PositiveInfinity;
        return new(index, new Aabb(position, position).Padded(), power * 1.00001f);
    }

    private static float Peak(Vector3 v) => MathF.Max(v.X, MathF.Max(v.Y, v.Z));

    public int Select(Bvh? tree)
    {
        if (tree is null)
        {
            for (int i = 0; i < lights.Length; i++) Consider(i);
        }
        else
        {
            foreach (int i in tree.Unbounded) Consider(i);
            if (tree.Active) Visit(tree, 0);
        }
        return _count;
    }

    private void Consider(int i)
    {
        ILight light = lights[i];
        var sample = light is AreaLight area ? area.SampleAt(point, new Vector2(0.5f)) : light.Sample(point);
        float score = Peak(sample.Radiance);
        if (!(score > 0) || score < Cutoff) return;
        int j = _count;
        while (j > 0 && RanksBefore(score, i, j - 1))
        {
            if (j < scores.Length)
            {
                scores[j] = scores[j - 1];
                indices[j] = indices[j - 1];
            }
            --j;
        }
        if (j == scores.Length) return;
        scores[j] = score;
        indices[j] = i;
        if (_count < scores.Length) ++_count;
    }

    private readonly bool RanksBefore(float score, int index, int slot)
    {
        int order = score.CompareTo(scores[slot]);
        return order > 0 || (order == 0 && index < indices[slot]);
    }

    private float Bound(in Bvh.Node node)
    {
        float distance = node.Bounds.DistanceSquared(point);
        return distance == 0 ? float.PositiveInfinity : node.Power / distance;
    }

    private void Visit(Bvh tree, int id)
    {
        ref readonly var node = ref tree[id];
        if (node.Leaf)
        {
            for (int i = node.Start; i < node.Start + node.Count; i++) Consider(tree.Id(i));
            return;
        }
        int a = node.Left, b = node.Right;
        float high = Bound(tree[a]), low = Bound(tree[b]);
        if (high < low) { (a, b) = (b, a); (high, low) = (low, high); }
        if (high >= Cutoff) Visit(tree, a);
        if (low >= Cutoff) Visit(tree, b);
    }
}
