using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace SlamShutAccelerator;

internal static class AccelMesh
{
    public static CadEntity Require(CadDocument document, string name) =>
        document.Entities.FirstOrDefault(entity => string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException("Missing CAD part " + name);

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

    public static void StretchZ(CadEntity entity, float seatZ, float scale)
    {
        if (entity.MeshVertices is null)
            throw new InvalidOperationException(entity.Name + " has no mesh to extend.");
        foreach (var vertex in entity.MeshVertices)
            vertex[2] = seatZ + (vertex[2] - seatZ) * scale;
    }

    public static void RotateY(CadEntity entity, Vector3 hinge, float yawRadians)
    {
        if (entity.MeshVertices is null)
            throw new InvalidOperationException(entity.Name + " has no mesh to swing.");

        var c = MathF.Cos(yawRadians);
        var s = MathF.Sin(yawRadians);
        foreach (var vertex in entity.MeshVertices)
        {
            var localX = vertex[0] - hinge.X;
            var localZ = vertex[2] - hinge.Z;
            vertex[0] = hinge.X + localX * c + localZ * s;
            vertex[2] = hinge.Z - localX * s + localZ * c;
        }
    }

    public static (Vector3 Min, Vector3 Max) Bounds(CadEntity entity)
    {
        if (entity.MeshVertices is not { Count: > 0 })
            throw new InvalidOperationException(entity.Name + " has no mesh bounds.");

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var vertex in entity.MeshVertices)
        {
            min = Vector3.Min(min, new Vector3(vertex[0], vertex[1], vertex[2]));
            max = Vector3.Max(max, new Vector3(vertex[0], vertex[1], vertex[2]));
        }

        return (min, max);
    }

    private static List<float[]>? Clone(List<float[]>? source) =>
        source?.Select(vertex => (float[])vertex.Clone()).ToList();
}
