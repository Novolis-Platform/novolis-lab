using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class RigPose
{
    public static CadEntity Require(CadDocument document, string name) =>
        document.Entities.FirstOrDefault(entity => string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException("Missing CAD part " + name);

    public static IReadOnlyList<CadEntity> IrisLeaves(CadDocument document) =>
        document.Entities.Where(entity =>
            entity.Name is not null
            && (entity.Name.Contains("leaves/leaf", StringComparison.OrdinalIgnoreCase)
                || entity.Name.Contains("/leaf-", StringComparison.OrdinalIgnoreCase)))
            .ToArray();

    public static MeshSnapshot Capture(CadEntity entity) =>
        new(
            entity.Id,
            entity.Kind,
            Clone(entity.MeshVertices),
            entity.MeshIndices is null ? null : [.. entity.MeshIndices],
            entity.Center is null ? null : [.. entity.Center],
            entity.HalfExtents is null ? null : [.. entity.HalfExtents],
            entity.Color is null ? null : [.. entity.Color]);

    public static void Restore(CadDocument document, MeshSnapshot snapshot)
    {
        var entity = document.Entities.First(item => item.Id == snapshot.Id);
        entity.Kind = snapshot.Kind;
        entity.MeshVertices = Clone(snapshot.MeshVertices);
        entity.MeshIndices = snapshot.MeshIndices is null ? null : [.. snapshot.MeshIndices];
        entity.Center = snapshot.Center is null ? null : [.. snapshot.Center];
        entity.HalfExtents = snapshot.HalfExtents is null ? null : [.. snapshot.HalfExtents];
        entity.Color = snapshot.Color is null ? null : [.. snapshot.Color];
    }

    public static void BakeMesh(CadDocument document, CadEntity entity)
    {
        if (entity.MeshVertices is { Count: > 0 } && entity.MeshIndices is { Count: > 0 })
            return;

        var solid = CadTourSolids.Remaining(document, entity.Id).Single();
        entity.Kind = "mesh";
        entity.MeshVertices = solid.Vertices.Select(vertex => new[] { vertex.X, vertex.Y, vertex.Z }).ToList();
        entity.MeshIndices = [.. solid.Indices];
        entity.Center = null;
        entity.HalfExtents = null;
        entity.Min = null;
        entity.Max = null;
        entity.RotationY = 0f;
    }

    public static void Translate(CadEntity entity, Vector3 delta)
    {
        if (entity.MeshVertices is null)
            throw new InvalidOperationException(entity.Name + " has no mesh to move.");
        foreach (var vertex in entity.MeshVertices)
        {
            vertex[0] += delta.X;
            vertex[1] += delta.Y;
            vertex[2] += delta.Z;
        }
    }

    public static void RotateY(CadEntity entity, Vector3 hinge, float yawRadians) =>
        Rotate(entity, hinge, Vector3.UnitY, yawRadians);

    public static void Rotate(CadEntity entity, Vector3 pivot, Vector3 axis, float radians)
    {
        if (entity.MeshVertices is null)
            throw new InvalidOperationException(entity.Name + " has no mesh to swing.");

        axis = Vector3.Normalize(axis);
        var c = MathF.Cos(radians);
        var s = MathF.Sin(radians);
        foreach (var vertex in entity.MeshVertices)
        {
            var local = new Vector3(vertex[0], vertex[1], vertex[2]) - pivot;
            var rotated = local * c + Vector3.Cross(axis, local) * s + axis * Vector3.Dot(axis, local) * (1f - c);
            var point = pivot + rotated;
            vertex[0] = point.X;
            vertex[1] = point.Y;
            vertex[2] = point.Z;
        }
    }

    public static void ScaleFrom(CadEntity entity, Vector3 center, float scale)
    {
        if (entity.MeshVertices is null)
            throw new InvalidOperationException(entity.Name + " has no mesh to expand.");

        foreach (var vertex in entity.MeshVertices)
        {
            var local = new Vector3(vertex[0], vertex[1], vertex[2]) - center;
            var point = center + local * scale;
            vertex[0] = point.X;
            vertex[1] = point.Y;
            vertex[2] = point.Z;
        }
    }

    public static void StretchX(CadEntity entity, float seatX, float scale)
    {
        if (entity.MeshVertices is null)
            throw new InvalidOperationException(entity.Name + " has no mesh to extend.");

        foreach (var vertex in entity.MeshVertices)
            vertex[0] = seatX + (vertex[0] - seatX) * scale;
    }

    public static void Bow(CadEntity entity, float pressurePa, float exaggerate, float signZ)
    {
        if (entity.MeshVertices is not { Count: > 0 })
            throw new InvalidOperationException(entity.Name + " has no mesh to bend.");

        var (min, max) = Bounds(entity);
        var size = max - min;
        var axes = new[] { 0, 1, 2 }.OrderByDescending(axis => Axis(size, axis)).ToArray();
        var spanA = Axis(size, axes[0]);
        var spanB = Axis(size, axes[1]);
        var thickness = Axis(size, axes[2]);
        if (spanA < 0.05f || spanB < 0.05f || thickness < 0.004f)
            return;

        foreach (var vertex in entity.MeshVertices)
        {
            var point = new Vector3(vertex[0], vertex[1], vertex[2]);
            var x = Axis(point - min, axes[0]);
            var y = Axis(point - min, axes[1]);
            var sample = PlateStudy.Sample(spanA, spanB, thickness, pressurePa, x, y);
            vertex[2] += signZ * sample.DeflectionM * exaggerate;
        }
    }

    public static void PaintStress(CadEntity entity, float pressurePa, float[] restColor)
    {
        if (entity.MeshVertices is not { Count: > 0 })
            return;

        var (min, max) = Bounds(entity);
        var size = max - min;
        var spans = new[] { size.X, size.Y, size.Z }.OrderByDescending(value => value).Take(2).ToArray();
        var thickness = new[] { size.X, size.Y, size.Z }.Min();
        var plate = PlateStudy.Solve(spans[0], spans[1], thickness, MathF.Max(pressurePa, 1f));
        var heat = Math.Clamp(plate.MaxStressMPa / RigSpec.SteelYieldMPa, 0f, 1f);
        var hot = HeatColor(heat);
        entity.Color =
        [
            restColor[0] * (1f - heat) + hot[0] * heat,
            restColor[1] * (1f - heat) + hot[1] * heat,
            restColor[2] * (1f - heat) + hot[2] * heat,
        ];
    }

    public static float[] HeatColor(float heat)
    {
        heat = Math.Clamp(heat, 0f, 1f);
        if (heat < 0.5f)
        {
            var t = heat * 2f;
            return [0.15f + 0.80f * t, 0.45f + 0.40f * t, 0.85f * (1f - t)];
        }

        var u = (heat - 0.5f) * 2f;
        return [0.95f, 0.85f * (1f - u) + 0.12f * u, 0.08f];
    }

    public static (Vector3 Min, Vector3 Max) Bounds(CadEntity entity)
    {
        if (entity.MeshVertices is not { Count: > 0 })
            throw new InvalidOperationException(entity.Name + " has no mesh bounds.");
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var vertex in entity.MeshVertices)
        {
            var point = new Vector3(vertex[0], vertex[1], vertex[2]);
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        return (min, max);
    }

    private static float Axis(Vector3 value, int axis) => axis == 0 ? value.X : axis == 1 ? value.Y : value.Z;

    private static List<float[]>? Clone(List<float[]>? source) =>
        source?.Select(vertex => (float[])vertex.Clone()).ToList();
}
