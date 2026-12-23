using System.Numerics;
using HybridSdfEngine.SDF;
using HybridSdfEngine.SDF.Objects;
using HybridSdfEngine.SDF.Tracing;

namespace AstralGates.Checks;

internal static class GeometryChecks
{
    internal static void Run()
    {
        CheckMovingScene();
        CheckBoundaries();
        CheckStaticPartition();
        Console.WriteLine("Geometry: 8000 mixed ray pairs and boundary cases passed.");
    }

    private static void CheckMovingScene()
    {
        var samples = new GeometrySamples();
        var objects = new List<ISdfObject> { new SdfPlane(new(0, -4, 0), Vector3.UnitY) };
        for (int i = 0; i < 96; i++)
        {
            ISdfObject item = (i % 6) switch
            {
                0 => new SdfSphere(samples.Point(), 0.8f),
                1 => new SdfBox(samples.Point(), new(1, 0.5f, 0.7f)),
                2 => new SdfCylinder(samples.Point(), 0.7f, 2),
                3 => new SdfCone(samples.Point(), 1, 2),
                4 => new SdfTriangle(samples.Point(), Vector3.Zero, Vector3.UnitX, Vector3.UnitZ),
                _ => new SdfTorus(samples.Point(), 1, 0.4f)
            };
            if (i % 5 < 2) item.Pivot = new(0.65f, -0.5f, 0.2f);
            item.Rotate(samples.Point(), samples.Scalar());
            objects.Add(item);
        }

        var moving = objects.Where((_, i) => i % 3 != 0 || i == 3).ToArray();
        var scene = new Scene(objects, lights: null, dynamicObjects: moving);
        var reference = new SceneTracer(scene);
        var indexed = new SceneTracer(scene);
        for (int frame = 0; frame < 4; frame++)
        {
            using (indexed.PrepareFrame(SceneChanges.Transform))
                CompareRays(reference, indexed, samples, frame);
            foreach (ISdfObject obj in moving)
            {
                obj.Set(samples.Point());
                obj.Rotate(samples.Point(), samples.Scalar());
            }
            if (reference.Trace(Vector3.Zero, Vector3.UnitZ) != indexed.Trace(Vector3.Zero, Vector3.UnitZ))
                throw new InvalidOperationException("Stale bounds outside a frame.");
        }
    }

    private static void CompareRays(SceneTracer reference, SceneTracer indexed, GeometrySamples samples, int frame)
    {
        for (int j = 0; j < 2000; j++)
        {
            Vector3 origin = samples.Point();
            Vector3 direction = j % 4 == 0 ? Vector3.UnitZ : samples.Point();
            float distance = j % 3 == 0 ? MathF.Abs(samples.Scalar()) : 40;
            int steps = j % 7 == 0 ? 2 : 128;
            if (reference.Trace(origin, direction, distance, steps) != indexed.Trace(origin, direction, distance, steps)
                || reference.Occluded(origin, direction, distance, steps) != indexed.Occluded(origin, direction, distance, steps))
                throw new InvalidOperationException($"Traversal differs at frame {frame}, ray {j}.");
        }
    }

    private static IEnumerable<SdfSphere> DistantSpheres() =>
        Enumerable.Range(0, 32).Select(i => new SdfSphere(new(10 + i, 0, 2), 1));

    private static void CheckBoundaries()
    {
        // Equal-distance tie, parallel slabs, origin inside a solid, and exclusive shadow endpoint.
        var first = new SdfSphere(new(0, 0, 3), 1);
        var ties = new SceneTracer(new Scene([first, .. DistantSpheres(), new SdfSphere(new(0, 0, 4), 2)]));
        using (ties.PrepareFrame())
        {
            if (ties.Trace(Vector3.Zero, Vector3.UnitZ, 2).ClosestObject != first ||
                ties.Occluded(Vector3.Zero, Vector3.UnitZ, 2) ||
                !ties.Occluded(Vector3.Zero, Vector3.UnitZ, 2.01f) ||
                MathF.Abs(ties.Trace(new(0, 0, 3), Vector3.UnitZ).Dist - 1f) > 1e-6f)
                throw new InvalidOperationException("Boundary or tie regression.");
        }
    }

    private static void CheckStaticPartition()
    {
        var ground = new SdfSphere(new(20, 0, 3), 1);
        var movingBall = new SdfSphere(new(2, 0, 3), 1);
        var partition = new SceneTracer(new Scene([ground, movingBall, .. DistantSpheres()], null, [movingBall]));
        using (partition.PrepareFrame())
            if (partition.Trace(Vector3.Zero, Vector3.UnitZ).Hit) throw new InvalidOperationException("Unexpected intersection.");
        movingBall.Set(new(0, 0, 3));
        using (partition.PrepareFrame(SceneChanges.Transform))
            if (partition.Trace(Vector3.Zero, Vector3.UnitZ).ClosestObject != movingBall)
                throw new InvalidOperationException("Dynamic bounds did not move.");
        ground.Set(new(0, 0, 1));
        using (partition.PrepareFrame(SceneChanges.Geometry))
            if (partition.Trace(Vector3.Zero, Vector3.UnitZ).ClosestObject != ground)
                throw new InvalidOperationException("Static bounds did not refresh.");
    }

    // A repeatable Halton sequence covers the volume without a process-dependent seed.
    private sealed class GeometrySamples
    {
        private int _point, _scalar;

        public Vector3 Point()
        {
            int i = ++_point;
            return new(Coordinate(i, 2), Coordinate(i, 3), Coordinate(i, 5));
        }

        public float Scalar() => Coordinate(++_scalar, 7);

        private static float Coordinate(int index, int radix)
        {
            float sum = 0, scale = 1;
            while (index > 0)
            {
                scale /= radix;
                sum += scale * (index % radix);
                index /= radix;
            }
            return 12 * sum - 6;
        }
    }
}
