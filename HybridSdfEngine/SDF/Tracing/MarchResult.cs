using System.Numerics;
using HybridSdfEngine.SDF.Objects;

namespace HybridSdfEngine.SDF.Tracing;

public readonly record struct MarchResult(float Dist, Vector3 CollisionPoint, ISdfObject? ClosestObject)
{
    public bool Hit => ClosestObject is not null;
    /// <summary>Distance queries on this ray, including the final test. Pure analytic queries use zero.</summary>
    public int SdfSteps { get; init; }
    public bool StepLimitReached { get; init; }
}
