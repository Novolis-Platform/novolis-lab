using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace PressureTubeRig;

internal static class RigMeshes
{
    public static EditableMesh HalfShell(bool starboard, int slices, float originX = 0f)
    {
        var mesh = new EditableMesh();
        var z0 = -RigSpec.HalfLength;
        var z1 = RigSpec.HalfLength;
        var start = starboard ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
        var sweep = MathF.PI;
        var rings = new int[slices + 1, 4];
        for (var i = 0; i <= slices; i++)
        {
            var a = start + sweep * (i / (float)slices);
            var c = MathF.Cos(a);
            var s = MathF.Sin(a);
            rings[i, 0] = mesh.AddVertex(new Vector3(originX + RigSpec.OuterRadius * c, RigSpec.AxisY + RigSpec.OuterRadius * s, z0));
            rings[i, 1] = mesh.AddVertex(new Vector3(originX + RigSpec.OuterRadius * c, RigSpec.AxisY + RigSpec.OuterRadius * s, z1));
            rings[i, 2] = mesh.AddVertex(new Vector3(originX + RigSpec.InnerRadius * c, RigSpec.AxisY + RigSpec.InnerRadius * s, z0));
            rings[i, 3] = mesh.AddVertex(new Vector3(originX + RigSpec.InnerRadius * c, RigSpec.AxisY + RigSpec.InnerRadius * s, z1));
        }

        for (var i = 0; i < slices; i++)
        {
            Quad(mesh, rings[i, 0], rings[i + 1, 0], rings[i + 1, 1], rings[i, 1], starboard);
            Quad(mesh, rings[i, 3], rings[i + 1, 3], rings[i + 1, 2], rings[i, 2], starboard);
            Quad(mesh, rings[i, 2], rings[i + 1, 2], rings[i + 1, 0], rings[i, 0], starboard);
            Quad(mesh, rings[i, 1], rings[i + 1, 1], rings[i + 1, 3], rings[i, 3], starboard);
        }

        Quad(mesh, rings[0, 0], rings[0, 1], rings[0, 3], rings[0, 2], starboard);
        Quad(mesh, rings[slices, 2], rings[slices, 3], rings[slices, 1], rings[slices, 0], starboard);
        return mesh;
    }

    public static EditableMesh Disk(float radius, float thickness, Vector3 center, int slices)
    {
        var mesh = new EditableMesh();
        var hz = thickness * 0.5f;
        var front = new int[slices];
        var back = new int[slices];
        var cf = mesh.AddVertex(center + new Vector3(0f, 0f, hz));
        var cb = mesh.AddVertex(center + new Vector3(0f, 0f, -hz));
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var x = center.X + radius * MathF.Cos(a);
            var y = center.Y + radius * MathF.Sin(a);
            front[i] = mesh.AddVertex(new Vector3(x, y, center.Z + hz));
            back[i] = mesh.AddVertex(new Vector3(x, y, center.Z - hz));
        }

        for (var i = 0; i < slices; i++)
        {
            var j = (i + 1) % slices;
            mesh.AddTriangle(cf, front[i], front[j]);
            mesh.AddTriangle(cb, back[j], back[i]);
            mesh.AddTriangle(front[i], back[i], back[j]);
            mesh.AddTriangle(front[i], back[j], front[j]);
        }

        return mesh;
    }

    public static EditableMesh Ring(float outer, float inner, float thickness, Vector3 center, int slices)
    {
        var mesh = new EditableMesh();
        var hz = thickness * 0.5f;
        var of = new int[slices];
        var ob = new int[slices];
        var inf = new int[slices];
        var inb = new int[slices];
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var c = MathF.Cos(a);
            var s = MathF.Sin(a);
            of[i] = mesh.AddVertex(new Vector3(center.X + outer * c, center.Y + outer * s, center.Z + hz));
            ob[i] = mesh.AddVertex(new Vector3(center.X + outer * c, center.Y + outer * s, center.Z - hz));
            inf[i] = mesh.AddVertex(new Vector3(center.X + inner * c, center.Y + inner * s, center.Z + hz));
            inb[i] = mesh.AddVertex(new Vector3(center.X + inner * c, center.Y + inner * s, center.Z - hz));
        }

        for (var i = 0; i < slices; i++)
        {
            var j = (i + 1) % slices;
            mesh.AddTriangle(of[i], of[j], ob[j]);
            mesh.AddTriangle(of[i], ob[j], ob[i]);
            mesh.AddTriangle(inb[i], inb[j], inf[j]);
            mesh.AddTriangle(inb[i], inf[j], inf[i]);
            mesh.AddTriangle(of[i], inf[i], inf[j]);
            mesh.AddTriangle(of[i], inf[j], of[j]);
            mesh.AddTriangle(ob[i], ob[j], inb[j]);
            mesh.AddTriangle(ob[i], inb[j], inb[i]);
        }

        return mesh;
    }

    public static EditableMesh RoundedLeaf(Vector3 center, float width, float height, float thickness, float radius, int cornerSegs) =>
        Prism(RoundedLoop(width, height, radius, cornerSegs), center, thickness);

    public static EditableMesh CellularLeaf(Vector3 center, float width, float height, float thickness, float skin, float radius, int cornerSegs)
    {
        var outer = RoundedLoop(width, height, radius, cornerSegs);
        var inner = RoundedLoop(width - 2f * skin, height - 2f * skin, MathF.Max(0.02f, radius - skin), cornerSegs);
        var mesh = new EditableMesh();
        var hz = thickness * 0.5f;
        var face = MathF.Min(skin, hz * 0.45f);
        AppendPrism(mesh, outer, center, -hz, hz);
        AppendCavity(mesh, inner, center, -hz + face, hz - face);
        return mesh;
    }

    public static float SandwichThickness(float envelopeM, float volumeM3, float spanAM, float spanBM)
    {
        var area = MathF.Max(1e-4f, spanAM * spanBM);
        var solidT = volumeM3 / area;
        if (solidT >= envelopeM * 0.55f)
            return envelopeM;

        var skin = MathF.Max(0.002f, solidT * 0.5f);
        var core = MathF.Max(skin, envelopeM - skin);
        return MathF.Pow(6f * skin * core * core, 1f / 3f);
    }

    private static List<Vector3> RoundedLoop(float width, float height, float radius, int cornerSegs)
    {
        var hw = width * 0.5f;
        var hh = height * 0.5f;
        var r = MathF.Min(radius, MathF.Min(hw, hh) * 0.45f);
        var loop = new List<Vector3>();
        for (var k = 0; k < 4; k++)
        {
            for (var j = 0; j <= cornerSegs; j++)
            {
                var angle = (k + j / (float)cornerSegs) * MathF.PI * 0.5f;
                var cx = k is 0 or 3 ? hw - r : -(hw - r);
                var cy = k < 2 ? hh - r : -(hh - r);
                loop.Add(new Vector3(cx + r * MathF.Cos(angle), cy + r * MathF.Sin(angle), 0f));
            }
        }

        return loop;
    }

    public static EditableMesh SteppedLeaf(Vector3 center, float width, float height, float thickness, int side)
    {
        float[] steps = [0f, 0.007f, 0.014f, 0.007f, 0f];
        var pts = new List<Vector3>();
        var ids = new List<int>();
        var half = width * 0.5f;
        var hh = height * 0.5f;
        var hd = thickness * 0.5f;
        int Index(float x, int band, int face)
        {
            var p = center + new Vector3(side * (x - half), face * hh, hd * (2f * band / steps.Length - 1f));
            var found = pts.FindIndex(q => Vector3.DistanceSquared(q, p) < 1e-12f);
            if (found >= 0)
                return found;
            pts.Add(p);
            return pts.Count - 1;
        }

        void Quad(int a, int b, int d, int e) => ids.AddRange([a, b, d, a, d, e]);

        var xs = steps.Append(width).Distinct().Order().ToArray();
        bool Inside(int i, int j) =>
            i >= 0 && i < xs.Length - 1 && j >= 0 && j < steps.Length
            && (xs[i] + xs[i + 1]) * 0.5f > steps[j];

        for (var i = 0; i < xs.Length - 1; i++)
        for (var j = 0; j < steps.Length; j++)
        {
            if (!Inside(i, j))
                continue;
            var a = Index(xs[i], j, -1);
            var b = Index(xs[i + 1], j, -1);
            var d = Index(xs[i + 1], j + 1, -1);
            var e = Index(xs[i], j + 1, -1);
            var A = Index(xs[i], j, 1);
            var B = Index(xs[i + 1], j, 1);
            var D = Index(xs[i + 1], j + 1, 1);
            var E = Index(xs[i], j + 1, 1);
            Quad(a, b, d, e);
            Quad(A, E, D, B);
            if (!Inside(i, j - 1))
                Quad(a, A, B, b);
            if (!Inside(i + 1, j))
                Quad(b, B, D, d);
            if (!Inside(i, j + 1))
                Quad(d, D, E, e);
            if (!Inside(i - 1, j))
                Quad(e, E, A, a);
        }

        var mesh = new EditableMesh();
        foreach (var p in pts)
            mesh.AddVertex(p);
        for (var i = 0; i + 2 < ids.Count; i += 3)
            mesh.AddTriangle(ids[i], ids[i + 1], ids[i + 2]);
        return mesh;
    }

    public static EditableMesh RadialGasket(Vector3 center, float angle, float inner, float outer, float halfWidth, float z0, float z1)
    {
        var mesh = new EditableMesh();
        var radial = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
        var tangent = new Vector3(-radial.Y, radial.X, 0f);
        Vector3 Point(float radius, float side, float z) =>
            new(center.X + radial.X * radius + tangent.X * side, center.Y + radial.Y * radius + tangent.Y * side, z);

        var corners = new[]
        {
            Point(inner, -halfWidth, z0), Point(outer, -halfWidth, z0), Point(outer, halfWidth, z0), Point(inner, halfWidth, z0),
            Point(inner, -halfWidth, z1), Point(outer, -halfWidth, z1), Point(outer, halfWidth, z1), Point(inner, halfWidth, z1),
        };
        foreach (var corner in corners)
            mesh.AddVertex(corner);

        void Face(int a, int b, int c, int d)
        {
            mesh.AddTriangle(a, b, c);
            mesh.AddTriangle(a, c, d);
        }

        Face(0, 1, 2, 3);
        Face(4, 7, 6, 5);
        Face(0, 4, 5, 1);
        Face(1, 5, 6, 2);
        Face(2, 6, 7, 3);
        Face(3, 7, 4, 0);
        return mesh;
    }

    public static void Add(Novolis.Cad.Query.CadSession session, string name, EditableMesh mesh, float[] color, string material, params string[] tags)
    {
        session.AddMesh(name, mesh.Vertices, mesh.Indices, color);
        session.Material(name, material);
        session.Tag(name, tags);
    }

    private static EditableMesh Prism(List<Vector3> loop, Vector3 center, float thickness)
    {
        var mesh = new EditableMesh();
        var hz = thickness * 0.5f;
        AppendPrism(mesh, loop, center, -hz, hz);
        return mesh;
    }

    private static void AppendPrism(EditableMesh mesh, List<Vector3> loop, Vector3 center, float z0, float z1)
    {
        var front = new int[loop.Count];
        var back = new int[loop.Count];
        for (var i = 0; i < loop.Count; i++)
        {
            front[i] = mesh.AddVertex(center + loop[i] + new Vector3(0f, 0f, z1));
            back[i] = mesh.AddVertex(center + loop[i] + new Vector3(0f, 0f, z0));
        }

        var cf = mesh.AddVertex(center + new Vector3(0f, 0f, z1));
        var cb = mesh.AddVertex(center + new Vector3(0f, 0f, z0));
        for (var i = 0; i < loop.Count; i++)
        {
            var j = (i + 1) % loop.Count;
            mesh.AddTriangle(cf, front[i], front[j]);
            mesh.AddTriangle(cb, back[j], back[i]);
            mesh.AddTriangle(front[i], back[i], back[j]);
            mesh.AddTriangle(front[i], back[j], front[j]);
        }
    }

    private static void AppendCavity(EditableMesh mesh, List<Vector3> loop, Vector3 center, float z0, float z1)
    {
        var front = new int[loop.Count];
        var back = new int[loop.Count];
        for (var i = 0; i < loop.Count; i++)
        {
            front[i] = mesh.AddVertex(center + loop[i] + new Vector3(0f, 0f, z1));
            back[i] = mesh.AddVertex(center + loop[i] + new Vector3(0f, 0f, z0));
        }

        var cf = mesh.AddVertex(center + new Vector3(0f, 0f, z1));
        var cb = mesh.AddVertex(center + new Vector3(0f, 0f, z0));
        for (var i = 0; i < loop.Count; i++)
        {
            var j = (i + 1) % loop.Count;
            mesh.AddTriangle(cf, front[j], front[i]);
            mesh.AddTriangle(cb, back[i], back[j]);
            mesh.AddTriangle(front[i], front[j], back[j]);
            mesh.AddTriangle(front[i], back[j], back[i]);
        }
    }

    private static void Quad(EditableMesh mesh, int a, int b, int c, int d, bool flip)
    {
        if (flip)
        {
            mesh.AddTriangle(a, c, b);
            mesh.AddTriangle(a, d, c);
        }
        else
        {
            mesh.AddTriangle(a, b, c);
            mesh.AddTriangle(a, c, d);
        }
    }
}
