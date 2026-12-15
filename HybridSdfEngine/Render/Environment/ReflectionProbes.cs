using System.Numerics;
using HybridSdfEngine.Acceleration;
using HybridSdfEngine.Materials.Scattering;

namespace HybridSdfEngine.Render.Environment;

public readonly record struct ReflectionProbe(Vector3 Position, IEnvironmentLight Map);

/// <summary>Immutable positions. One prefiltered map can serve any number of surfaces.</summary>
public sealed class ReflectionProbes
{
    private readonly ReflectionProbe[] _probes;
    private readonly Bvh? _index;
    public int Count => _probes.Length;

    public ReflectionProbes(IEnumerable<ReflectionProbe> probes)
    {
        ArgumentNullException.ThrowIfNull(probes);
        _probes = probes.ToArray();
        if (_probes.Length == 0 || _probes.Any(x => x.Map is null || !BsdfMath.IsFinite(x.Position)))
            throw new ArgumentException("Supply at least one valid probe.", nameof(probes));
        if (Count >= 8) _index = new Bvh(Count, i => new(i, new(_probes[i].Position, _probes[i].Position)));
    }

    public IEnvironmentLight Nearest(Vector3 point)
    {
        int nearest = 0;
        float distance = float.PositiveInfinity;
        if (_index is null)
        {
            for (int i = 0; i < Count; ++i) Test(i, point, ref nearest, ref distance);
        }
        else Visit(_index, 0, point, ref nearest, ref distance);
        return _probes[nearest].Map;
    }

    private void Test(int i, Vector3 point, ref int nearest, ref float best)
    {
        float d = Vector3.DistanceSquared(point, _probes[i].Position);
        int order = d.CompareTo(best);
        if (order < 0 || (order == 0 && i < nearest))
        {
            nearest = i;
            best = d;
        }
    }

    private void Visit(Bvh tree, int id, Vector3 point, ref int nearest, ref float best)
    {
        ref readonly var node = ref tree[id];
        if (node.Leaf)
        {
            for (int j = node.Start; j < node.Start + node.Count; ++j)
                Test(tree.Id(j), point, ref nearest, ref best);
            return;
        }
        int a = node.Left, b = node.Right;
        float da = tree[a].Bounds.DistanceSquared(point), db = tree[b].Bounds.DistanceSquared(point);
        if (da > db) { (a, b) = (b, a); (da, db) = (db, da); }
        if (da <= best) Visit(tree, a, point, ref nearest, ref best);
        if (db <= best) Visit(tree, b, point, ref nearest, ref best);
    }
}
