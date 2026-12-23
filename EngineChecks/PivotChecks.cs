using HybridSdfEngine.SDF.Objects;
using System.Numerics;

namespace EngineChecks;

internal static class PivotChecks
{
    internal static void Run()
    {
        CheckHinge();
        CheckSurface(new SdfSphere(Vector3.Zero, 1), new(0.6f, 0, 0.8f));
        CheckSurface(new SdfBox(Vector3.Zero, Vector3.One), new(0.25f, 0, 1));
        CheckSurface(new SdfPlane(Vector3.Zero, Vector3.UnitY), new(0.25f, 0, 0.5f));
        CheckSurface(new SdfCylinder(Vector3.Zero, 1, 2), new(0.6f, 0, 0.8f));
        CheckSurface(new SdfCone(Vector3.Zero, 1, 2), new(0.3f, 0, 0.4f));
        CheckSurface(new SdfTorus(Vector3.Zero, 1, 0.25f), new(1.25f, 0, 0));
        CheckSurface(new SdfTriangle(Vector3.Zero, Vector3.Zero, Vector3.UnitX, Vector3.UnitY), new(0.25f, 0.25f, 0));
        CheckSurface(new SdfRelayObject(static p => p.Length() - 1), Vector3.UnitZ);
        CheckInvalidInput();
        Console.WriteLine("Pivot: hinge, world axes, placement, surface mapping and validation passed.");
    }

    private static void CheckHinge()
    {
        var door = new SdfBox(new(1, 1, 3), new(1, 1, 0.1f)) { Pivot = -Vector3.UnitX };
        var hinge = new Vector3(0, 1, 3);
        door.Rotate(Vector3.UnitY * 2, MathF.PI / 2);
        Near(door.WorldPivot, hinge);
        Near(door.Position, new(0, 1, 2));
        var bounds = door.GetBounds();
        Near(bounds.Min, new(-0.1f, 0, 1));
        Near(bounds.Max, new(0.1f, 2, 3));
        if (!door.TryIntersect(new(-2, 1, 2), Vector3.UnitX, 5, out float distance) ||
            MathF.Abs(distance - 1.9f) > 1e-5f)
            throw new InvalidOperationException("The ray missed the open door.");

        for (int i = 0; i < 4096; i++) door.Rotate(Vector3.UnitY, 0.017f);
        Near(door.WorldPivot, hinge);
        Near(door.GetTextureContext(hinge).LocalPosition, door.Pivot);
    }

    private static void CheckSurface(SdfObject shape, Vector3 localPoint)
    {
        Vector3 origin = new(2, 3, 4);
        shape.Set(origin);
        Near(shape.Pivot, Vector3.Zero);
        shape.Rotate(Vector3.UnitY, 0.7f);
        Near(shape.Position, origin);
        var first = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.7f);
        Vector3 point = origin + Vector3.Transform(localPoint, first);
        var before = shape.GetTextureContext(point);

        ISdfObject item = shape;
        item.Pivot = new(0.2f, -0.55f, 1.5f);
        Near(shape.Position, origin);
        var anchor = origin + Vector3.Transform(item.Pivot, first);
        Near(shape.WorldPivot, anchor);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.9f);
        item.Rotate(Vector3.UnitX, -0.9f);
        Near(shape.WorldPivot, anchor);
        Near(shape.Position, anchor + Vector3.Transform(origin - anchor, turn));

        var rotated = anchor + Vector3.Transform(point - anchor, turn);
        var after = item.GetTextureContext(rotated);
        Near(after.LocalPosition, localPoint);
        Near(after.GeometricNormal, Vector3.Transform(before.GeometricNormal, turn));
        Near(after.Tangent, Vector3.Transform(before.Tangent, turn));
        Near(after.LocalTangent, before.LocalTangent);
        if (MathF.Abs(item.DistanceTo(rotated)) > 1e-5f || Vector2.Distance(after.UV, before.UV) > 1e-5f)
            throw new InvalidOperationException($"Surface or UV moved on {shape.GetType().Name}.");

        var offset = shape.WorldPivot - shape.Position;
        item.Move(Vector3.UnitY);
        Near(shape.WorldPivot, anchor + Vector3.UnitY);
        item.Set(origin);
        Near(shape.WorldPivot, origin + offset);
        item.Pivot = Vector3.Zero;
        item.Rotate(Vector3.UnitZ, 1);
        Near(shape.WorldPivot, origin);
        Near(shape.Position, origin);
    }

    private static void CheckInvalidInput()
    {
        var ball = new SdfSphere(Vector3.UnitX, 1) { Pivot = Vector3.UnitY };
        try
        {
            ball.Pivot = new(float.NaN, 0, 0);
            throw new InvalidOperationException("Accepted a non-finite pivot.");
        }
        catch (ArgumentException)
        {
            Near(ball.Position, Vector3.UnitX);
            Near(ball.Pivot, Vector3.UnitY);
            Near(ball.WorldPivot, Vector3.UnitX + Vector3.UnitY);
        }
    }

    private static void Near(Vector3 actual, Vector3 expected)
    {
        if (!(Vector3.Distance(actual, expected) <= 1e-5f))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
