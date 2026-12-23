using System.Numerics;
using HybridSdfEngine.Acceleration;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Light;

namespace HybridSdfEngine.SDF.Tracing;

public sealed partial class SceneTracer
{
    private Bvh? _analyticTree, _marchTree;
    private Bvh? _lights;
    internal Bvh? LightTree => InFrame ? _lights : null;
    private bool _initialized, _transmission;
    private Frame? _frame;
    public bool UseAcceleration { get; set; } = true;
    internal bool InFrame => _frame != null;
    internal bool HasTransmission => InFrame ? _transmission : ScanTransmission();

    private bool ScanTransmission()
    {
        foreach (ISdfObject obj in Scene.ObjectSpan)
            if (obj.Material?.MayTransmitShadows == true) return true;
        return false;
    }

    /// <summary>Call once between updates, dispose after all worker threads finish.
    /// Outside a frame, direct queries always use live objects.</summary>
    public IDisposable PrepareFrame(SceneChanges changes = SceneChanges.All)
    {
        if (InFrame) throw new InvalidOperationException("A frame is already in progress.");
        if (!_initialized) changes = SceneChanges.All;
        if ((changes & (SceneChanges.Material | SceneChanges.Membership | SceneChanges.Geometry)) != 0)
            _transmission = ScanTransmission();
        UpdateIndex(ref _analyticTree, _analyticObjects, changes);
        UpdateIndex(ref _marchTree, _marchObjects, changes);
        if (UseAcceleration && Scene.Lights.Count > 8)
        {
            if (_lights is null)
                _lights = new Bvh(Scene.Lights.Count, i => LightSelection.Measure(i, Scene.Lights[i]));
            else if ((changes & (SceneChanges.Lighting | SceneChanges.Membership)) != 0)
                _lights.Refit();
        }
        else _lights = null;
        _initialized = true;
        return _frame = new Frame(this);
    }

    private sealed class Frame(SceneTracer owner) : IDisposable
    {
        public void Dispose()
        {
            if (owner._frame != this) return;
            owner._frame = null;
        }
    }

    private void UpdateIndex(ref Bvh? tree, ISdfObject[] items, SceneChanges changes)
    {
        if (!UseAcceleration || items.Length < 8)
        {
            tree = null;
            return;
        }
        if (tree is null)
            tree = new Bvh(items.Length, i => items[i] is IBoundedObject item
                ? new(i, item.GetBounds().Padded()) : null, i => Scene.IsDynamic(items[i]));
        else if ((changes & (SceneChanges.Geometry | SceneChanges.Membership)) != 0) tree.Refit();
        else if (changes.HasFlag(SceneChanges.Transform)) tree.Refit(includeStatic: false);
    }

    // Preserve the linear traversal's tie-breaker. No tolerance here: distinct
    // representable depths can belong to distinct surfaces.
    private static bool IsCloser(float candidate, int index, float distance, int current)
    {
        if (!float.IsFinite(candidate)) return false;
        int order = candidate.CompareTo(distance);
        return order < 0 || (order == 0 && index < current);
    }

    private struct RayQuery(Vector3 origin, Vector3 direction, float limit, bool shadow, TraceCounters.Worker? worker)
    {
        public readonly TraceCounters.Worker? Stats = worker;
        public readonly Vector3 Origin = origin, Direction = direction, Inverse = Vector3.One / direction;
        public float Limit = limit;
        public int Index = int.MaxValue;

        public readonly float Entry(Aabb bounds) => bounds.Entry(Origin, Direction, Inverse);

        public bool Test(IRayIntersectable obj, int index)
        {
            if (Stats != null) Stats.Analytic++;
            if (!obj.TryIntersect(Origin, Direction, Limit, out float t)) return false;
            if (shadow) return t < Limit;
            if (IsCloser(t, index, Limit, Index))
            {
                Limit = t;
                Index = index;
            }
            return false;
        }
    }

    private bool VisitRays(Bvh tree, int id, ref RayQuery query)
    {
        if (query.Stats != null) query.Stats.Nodes++;
        ref readonly var node = ref tree[id];
        if (node.Leaf)
        {
            for (int j = node.Start; j < node.Start + node.Count; j++)
            {
                int i = tree.Id(j);
                if (query.Test(_analyticObjects[i], i)) return true;
            }
            return false;
        }
        int a = node.Left, b = node.Right;
        float near = query.Entry(tree[a].Bounds), far = query.Entry(tree[b].Bounds);
        if (near > far) { (near, far) = (far, near); (a, b) = (b, a); }
        return (near <= query.Limit && VisitRays(tree, a, ref query))
            || (far <= query.Limit && VisitRays(tree, b, ref query));
    }

    private bool IntersectTree(Bvh tree, ref RayQuery query)
    {
        for (int j = 0; j < tree.Unbounded.Length; ++j)
        {
            int i = tree.Unbounded[j];
            if (query.Test(_analyticObjects[i], i)) return true;
        }
        return tree.Active && query.Entry(tree[0].Bounds) <= query.Limit && VisitRays(tree, 0, ref query);
    }

    private struct Nearest(Vector3 point, TraceCounters.Worker? worker)
    {
        public readonly TraceCounters.Worker? Stats = worker;
        public readonly Vector3 Point = point;
        public float Distance = float.PositiveInfinity;
        public int Index = int.MaxValue;

        public void Test(ISdfObject obj, int index)
        {
            if (Stats != null) Stats.Fields++;
            float d = MathF.Abs(obj.DistanceTo(Point));
            if (IsCloser(d, index, Distance, Index))
            {
                Distance = d;
                Index = index;
            }
        }
    }

    private void VisitDistances(Bvh tree, int id, ref Nearest best)
    {
        if (best.Stats != null) best.Stats.Nodes++;
        ref readonly var node = ref tree[id];
        if (node.Leaf)
        {
            for (int j = node.Start; j < node.Start + node.Count; ++j)
            {
                int i = tree.Id(j);
                best.Test(_marchObjects[i], i);
            }
            return;
        }
        int a = node.Left, b = node.Right;
        float near = tree[a].Bounds.DistanceSquared(best.Point), far = tree[b].Bounds.DistanceSquared(best.Point);
        if (near > far) { (near, far) = (far, near); (a, b) = (b, a); }
        if (near <= best.Distance * best.Distance) VisitDistances(tree, a, ref best);
        if (far <= best.Distance * best.Distance) VisitDistances(tree, b, ref best);
    }

    private (float, ISdfObject?) NearestInTree(Bvh tree, Vector3 point, TraceCounters.Worker? worker)
    {
        var best = new Nearest(point, worker);
        foreach (int i in tree.Unbounded) best.Test(_marchObjects[i], i);
        if (tree.Active) VisitDistances(tree, 0, ref best);
        return (best.Distance, best.Index == int.MaxValue ? null : _marchObjects[best.Index]);
    }
}
