using System.Numerics;

namespace HybridSdfEngine.Render;

/// <summary>Per-pixel Welford variance in linear RGB. Workers own disjoint pixels.
/// Once stopped a pixel remains frozen until the entire history is invalidated.</summary>
internal sealed class TemporalAccumulator
{
    private const int MinimumPasses = 8, MaximumPasses = 64;
    private Vector3[] _mean = [];
    private float[] _sumSquares = [];
    internal long Bytes => _mean.LongLength * 12 + _sumSquares.LongLength * sizeof(float);
    public int Pass { get; private set; }
    public bool Complete { get; private set; }

    public void Reset()
    {
        Pass = 0;
        Complete = false;
    }

    public void Begin(int count)
    {
        if (_mean.Length < count)
        {
            _mean = new Vector3[count];
            _sumSquares = new float[count];
        }
        Pass++;
    }

    public bool IsDone(int index) => Pass > MinimumPasses && _sumSquares[index] < 0;

    public Vector3 Add(int index, Vector3 value)
    {
        if (Pass == 1)
        {
            _sumSquares[index] = 0;
            return _mean[index] = value;
        }
        var delta = value - _mean[index];
        var mean = _mean[index] += delta / Pass;
        float varianceSum = _sumSquares[index] += Vector3.Dot(delta, value - mean);
        // Standard error below an absolute floor plus a relative term.
        if (Pass >= MinimumPasses && varianceSum <= Pass * (Pass - 1) * (0.000004f + 0.0001f * mean.LengthSquared()))
            _sumSquares[index] = -1;
        return mean;
    }

    public void Finish(int count)
    {
        Complete = Pass >= MaximumPasses || (Pass >= MinimumPasses &&
            _sumSquares.AsSpan(0, count).IndexOfAnyExcept(-1f) < 0);
    }
}
