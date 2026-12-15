using System.Numerics;

namespace HybridSdfEngine.Acceleration;

/// <summary>Median split over the longest axis. Flat nodes and stable scene indices.
/// Refit updates bounds and maximum light power without reordering the leaves.</summary>
internal sealed class Bvh
{
    internal readonly record struct Entry(int Index, Aabb Bounds, float Power = 0);
    internal struct Node
    {
        public Aabb Bounds;
        public float Power;
        public int Left, Right, Start, Count;
        public readonly bool Leaf => Count != 0;
    }

    private readonly Func<int, Entry?> _measure;
    private readonly Entry[] _items;
    private readonly Node[] _nodes;
    private readonly int _staticRoot = -1;
    private int _next;
    public int[] Unbounded { get; }
    public bool Active => _items.Length > 0;
    public ref readonly Node this[int index] => ref _nodes[index];
    public int Id(int offset) => _items[offset].Index;

    public Bvh(int count, Func<int, Entry?> measure, Predicate<int>? dynamicItem = null)
    {
        _measure = measure;
        var entries = new List<Entry>();
        var linear = new List<int>();
        var stationary = new List<Entry>();
        for (int i = 0; i < count; ++i)
        {
            if (measure(i) is not { } entry || !entry.Bounds.IsValid) linear.Add(i);
            else if (dynamicItem != null && !dynamicItem(i)) stationary.Add(entry);
            else entries.Add(entry);
        }
        int moving = entries.Count;
        entries.AddRange(stationary);
        _items = entries.ToArray();
        Unbounded = linear.ToArray();
        _nodes = new Node[_items.Length + 1];
        if (!Active) return;
        if (moving == 0 || stationary.Count == 0)
        {
            if (moving == 0) _staticRoot = 0;
            Build(0, _items.Length);
            return;
        }
        _next = 1;
        ref var root = ref _nodes[0];
        root.Left = Build(0, moving);
        root.Right = _staticRoot = Build(moving, stationary.Count);
        Join(ref root);
    }

    public void Refit(bool includeStatic = true)
    {
        if (Active) Refit(0, includeStatic);
    }

    private void Join(ref Node node)
    {
        node.Bounds = Aabb.Union(_nodes[node.Left].Bounds, _nodes[node.Right].Bounds);
        node.Power = MathF.Max(_nodes[node.Left].Power, _nodes[node.Right].Power);
    }

    private int Build(int start, int count)
    {
        int id = _next++;
        ref Node node = ref _nodes[id];
        node.Start = start;
        node.Count = count;
        FitLeaf(ref node);
        if (count <= 4) return id;
        Vector3 size = node.Bounds.Max - node.Bounds.Min;
        int axis = size.X >= size.Y ? 0 : 1;
        if (size.Z > size[axis]) axis = 2;
        Array.Sort(_items, start, count, Comparers[axis]);
        int half = count / 2;
        node.Count = 0;
        node.Left = Build(start, half);
        node.Right = Build(start + half, count - half);
        return id;
    }

    private static readonly IComparer<Entry>[] Comparers = Enumerable.Range(0, 3)
        .Select(axis => Comparer<Entry>.Create((a, b) => a.Bounds.Center[axis].CompareTo(b.Bounds.Center[axis])))
        .ToArray();

    private bool Refit(int id, bool includeStatic)
    {
        if (!includeStatic && id == _staticRoot) return false;
        ref Node node = ref _nodes[id];
        if (!node.Leaf)
        {
            // Visit both subtrees even when the first one changed.
            bool leftChanged = Refit(node.Left, includeStatic);
            bool rightChanged = Refit(node.Right, includeStatic);
            if (!leftChanged && !rightChanged) return false;
            Join(ref node);
            return true;
        }
        bool dirty = false;
        for (int j = node.Start; j < node.Start + node.Count; j++)
        {
            if (_measure(_items[j].Index) is not { } updated || !updated.Bounds.IsValid)
                throw new InvalidOperationException("An indexed object must keep finite bounds.");
            if (_items[j] == updated) continue;
            _items[j] = updated;
            dirty = true;
        }
        if (dirty) FitLeaf(ref node);
        return dirty;
    }

    private void FitLeaf(ref Node node)
    {
        node.Bounds = _items[node.Start].Bounds;
        node.Power = _items[node.Start].Power;
        for (int j = node.Start + 1; j < node.Start + node.Count; ++j)
        {
            node.Bounds = Aabb.Union(node.Bounds, _items[j].Bounds);
            node.Power = MathF.Max(node.Power, _items[j].Power);
        }
    }
}
