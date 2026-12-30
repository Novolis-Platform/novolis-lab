using Novolis.Cad.Query;
using Novolis.Math.Geometry;

namespace PressureTubeRig;

internal static class MeshHealth
{
    public static MeshHealthReport Measure(CadTourSolid solid)
    {
        var mesh = new EditableMesh();
        foreach (var vertex in solid.Vertices)
            mesh.AddVertex(vertex);
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
            mesh.AddTriangle(solid.Indices[i], solid.Indices[i + 1], solid.Indices[i + 2]);

        var degenerate = 0;
        var minEdge = float.PositiveInfinity;
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
        {
            var a = solid.Vertices[solid.Indices[i]];
            var b = solid.Vertices[solid.Indices[i + 1]];
            var c = solid.Vertices[solid.Indices[i + 2]];
            if (System.Numerics.Vector3.Cross(b - a, c - a).Length() * 0.5f < 1e-12f)
                degenerate++;
            minEdge = MathF.Min(minEdge, (b - a).Length());
            minEdge = MathF.Min(minEdge, (c - b).Length());
            minEdge = MathF.Min(minEdge, (a - c).Length());
        }

        var boundary = mesh.FindBoundaryEdges().Count;
        var volume = MathF.Abs(SignedVolume(solid));
        var size = solid.Half * 2f;
        var closed = boundary == 0;
        var ok = closed && degenerate == 0 && volume > 1e-8f && float.IsFinite(minEdge);
        var detail = ok
            ? $"{solid.Name}: {solid.Indices.Length / 3} tris, min edge {minEdge * 1000f:0.00} mm, volume {volume:0.000} m³, closed."
            : $"{solid.Name}: closed={closed}, boundary={boundary}, degenerate={degenerate}, volume={volume:G4} m³, min edge {minEdge * 1000f:0.00} mm.";
        return new MeshHealthReport(
            solid.Name,
            solid.Indices.Length / 3,
            boundary,
            degenerate,
            minEdge,
            volume,
            size.X,
            size.Y,
            size.Z,
            closed,
            ok,
            detail);
    }

    private static float SignedVolume(CadTourSolid solid)
    {
        var volume = 0f;
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
        {
            var a = solid.Vertices[solid.Indices[i]];
            var b = solid.Vertices[solid.Indices[i + 1]];
            var c = solid.Vertices[solid.Indices[i + 2]];
            volume += System.Numerics.Vector3.Dot(a, System.Numerics.Vector3.Cross(b, c));
        }

        return volume / 6f;
    }
}
