using System.Diagnostics;
using System.Numerics;
using HybridSdfEngine.Materials;
using HybridSdfEngine.Materials.Scattering;
using HybridSdfEngine.Render.Environment;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Light;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;

namespace HybridSdfEngine.Render;

/// <summary>Shared ray-tracing configuration and surface lighting for ray renderers.</summary>
public abstract class RayRendererBase : IRayRenderer
{
    private float _shadowBias = 0.002f, _shadowMaxDistance = 1000f, _maxDistance = 1000f;
    private float _directLightScale = MathF.PI, _outsideIor = 1f;
    private int _shadowMaxSteps = 256, _maxSteps = 1000, _maxBounces = 6, _maxShadowIntersections = 32;
    private Vector3 _backgroundColor;

    private readonly Dictionary<ISdfObject, IEnvironmentLight> _objectEnvironments = new(ReferenceEqualityComparer.Instance);
    private readonly DirectLightingEvaluator _lighting;

    public SceneTracer Tracer { get; private set; }

    /// <summary>Switch snapshots between frames without losing renderer settings.</summary>
    public virtual void BindTracer(SceneTracer tracer)
    {
        ArgumentNullException.ThrowIfNull(tracer);
        if (Tracer.InFrame || tracer.InFrame) throw new InvalidOperationException("Finish rendering before rebinding.");
        Tracer = tracer;
        _objectEnvironments.Clear();
    }

    /// <summary>Overrides the distant lighting of one scene object. Change only between frames.</summary>
    public void SetEnvironmentFor(ISdfObject receiver, IEnvironmentLight environment)
    {
        RequireReceiver(receiver);
        ArgumentNullException.ThrowIfNull(environment);
        _objectEnvironments[receiver] = environment;
    }

    public bool ClearEnvironmentFor(ISdfObject receiver)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        return _objectEnvironments.Remove(receiver);
    }

    protected void RequireReceiver(ISdfObject receiver)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        if (!Tracer.Scene.Objects.Any(obj => ReferenceEquals(obj, receiver)))
            throw new ArgumentException("The environment receiver must belong to this scene.", nameof(receiver));
    }

    protected IEnvironmentLight? ObjectEnvironment(ISdfObject receiver) =>
        _objectEnvironments.TryGetValue(receiver, out var map) ? map : null;

    public bool ShadowsEnabled { get; set; } = true;
    public bool TransparentShadowsEnabled { get; set; } = true;

    public float ShadowBias { get => _shadowBias; set { Positive(value); _shadowBias = value; } }
    public float ShadowMaxDistance { get => _shadowMaxDistance; set { Positive(value); _shadowMaxDistance = value; } }
    public int ShadowMaxSteps { get => _shadowMaxSteps; set { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value); _shadowMaxSteps = value; } }
    public float MaxDistance { get => _maxDistance; set { Positive(value); _maxDistance = value; } }
    public int MaxSteps { get => _maxSteps; set { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value); _maxSteps = value; } }
    public int MaxBounces { get => _maxBounces; set { Range(value, 0, 32); _maxBounces = value; } }
    public int MaxShadowIntersections { get => _maxShadowIntersections; set { Range(value, 1, 256); _maxShadowIntersections = value; } }
    /// <summary>PI preserves the existing light intensity convention; use 1 for radiometrically scaled incident radiance.</summary>
    public float DirectLightScale { get => _directLightScale; set { Positive(value); _directLightScale = value; } }
    public float OutsideIor { get => _outsideIor; set { Positive(value); _outsideIor = value; } }
    public Vector3 BackgroundColor
    {
        get => _backgroundColor;
        set
        {
            if (!BsdfMath.IsFinite(value) || value.X < 0 || value.Y < 0 || value.Z < 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            _backgroundColor = value;
        }
    }

    protected RayRendererBase(SceneTracer tracer)
    {
        ArgumentNullException.ThrowIfNull(tracer);
        Tracer = tracer;
        _lighting = new DirectLightingEvaluator(this);
    }

    public abstract Vector3 RenderRay(Vector3 origin, Vector3 direction);
    public abstract RaySample RenderRaySample(Vector3 origin, Vector3 direction);

    protected Vector3 DirectLighting(in MaterialSample surface, in BsdfContext context, Vector3 point, bool transparentShadows,
        int maxLightSamples = int.MaxValue, int maxLights = int.MaxValue) =>
        _lighting.Evaluate(surface, context, point, transparentShadows, maxLightSamples, maxLights);

    public IDisposable PrepareFrame(SceneChanges changes = SceneChanges.All) => Tracer.PrepareFrame(changes);

    protected bool HasTransmissiveSurfaces() => Tracer.HasTransmission;

    internal MarchResult TraceRay(Vector3 origin, Vector3 direction, bool primary)
    {
        var counters = Tracer.Counters;
        counters?.Ray(primary);
        if (counters?.MeasureTimings != true)
            return Tracer.Trace(origin, direction, MaxDistance, MaxSteps);
        long start = Stopwatch.GetTimestamp();
        var hit = Tracer.Trace(origin, direction, MaxDistance, MaxSteps);
        counters.Local.IntersectionTicks += Stopwatch.GetTimestamp() - start;
        return hit;
    }

    protected internal static MaterialSample Surface(ISdfObject obj, Vector3 point, out Vector3 normal) =>
        Surface(obj, point, out normal, null);

    internal static MaterialSample Surface(ISdfObject obj, Vector3 point, out Vector3 normal, TraceCounters? counters)
    {
        var relay = counters != null ? obj as SdfRelayObject : null;
        if (obj.Material is { } material)
        {
            var context = relay == null ? obj.GetTextureContext(point) : relay.SampleContext(point, counters!.Local);
            normal = context.GeometricNormal;
            long start = counters?.MeasureTimings == true ? Stopwatch.GetTimestamp() : 0;
            MaterialSample sample = material.Sample(context);
            if (start != 0) counters!.Local.MaterialTicks += Stopwatch.GetTimestamp() - start;
            return sample with { Bsdf = sample.Bsdf ?? LambertianBsdf.Instance };
        }
        normal = relay == null ? obj.GetNormal(point) : relay.SampleNormal(point, counters!.Local);
        return new(Vector3.One, Vector3.Zero, normal);
    }

    protected internal Vector3 Offset(Vector3 point, Vector3 normal, Vector3 direction) =>
        point + normal * (Vector3.Dot(normal, direction) >= 0f ? ShadowBias : -ShadowBias);

    protected static void Positive(float value)
    {
        if (!float.IsFinite(value) || value <= 0f) throw new ArgumentOutOfRangeException(nameof(value));
    }

    protected static void Range(int value, int minimum, int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, minimum);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, maximum);
    }
}
