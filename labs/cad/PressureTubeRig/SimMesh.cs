using System.Numerics;
using Novolis.Math.Geometry;

namespace PressureTubeRig;

internal static class SimMesh
{
    public static EditableMesh Box(Vector3 min, Vector3 max)
    {
        var mesh = new EditableMesh();
        var p = new[]
        {
            new Vector3(min.X, min.Y, min.Z),
            new Vector3(max.X, min.Y, min.Z),
            new Vector3(max.X, max.Y, min.Z),
            new Vector3(min.X, max.Y, min.Z),
            new Vector3(min.X, min.Y, max.Z),
            new Vector3(max.X, min.Y, max.Z),
            new Vector3(max.X, max.Y, max.Z),
            new Vector3(min.X, max.Y, max.Z),
        };
        foreach (var point in p)
            mesh.AddVertex(point);
        Quad(mesh, 0, 1, 2, 3);
        Quad(mesh, 5, 4, 7, 6);
        Quad(mesh, 4, 0, 3, 7);
        Quad(mesh, 1, 5, 6, 2);
        Quad(mesh, 3, 2, 6, 7);
        Quad(mesh, 4, 5, 1, 0);
        return mesh;
    }

    public static EditableMesh PlateTile(
        Vector3 origin,
        Vector3 axisA,
        Vector3 axisB,
        Vector3 axisT,
        float a0,
        float a1,
        float b0,
        float b1,
        float thickness,
        float deflection)
    {
        var ht = thickness * 0.5f;
        Vector3 Corner(float a, float b, float t) =>
            origin + axisA * a + axisB * b + axisT * (t + deflection);

        var mesh = new EditableMesh();
        var pts = new[]
        {
            Corner(a0, b0, -ht), Corner(a1, b0, -ht), Corner(a1, b1, -ht), Corner(a0, b1, -ht),
            Corner(a0, b0, ht), Corner(a1, b0, ht), Corner(a1, b1, ht), Corner(a0, b1, ht),
        };
        foreach (var point in pts)
            mesh.AddVertex(point);
        Quad(mesh, 0, 1, 2, 3);
        Quad(mesh, 5, 4, 7, 6);
        Quad(mesh, 4, 0, 3, 7);
        Quad(mesh, 1, 5, 6, 2);
        Quad(mesh, 3, 2, 6, 7);
        Quad(mesh, 4, 5, 1, 0);
        return mesh;
    }

    public static EditableMesh ShellPatch(
        float originX,
        float a0,
        float a1,
        float z0,
        float z1,
        float radial)
    {
        var inner = RigSpec.InnerRadius + radial;
        var outer = RigSpec.OuterRadius + radial;
        var mesh = new EditableMesh();
        int Ring(float a, float z, float r) =>
            mesh.AddVertex(new Vector3(originX + r * MathF.Cos(a), RigSpec.AxisY + r * MathF.Sin(a), z));

        var i00 = Ring(a0, z0, outer);
        var i10 = Ring(a1, z0, outer);
        var i11 = Ring(a1, z1, outer);
        var i01 = Ring(a0, z1, outer);
        var n00 = Ring(a0, z0, inner);
        var n10 = Ring(a1, z0, inner);
        var n11 = Ring(a1, z1, inner);
        var n01 = Ring(a0, z1, inner);
        Quad(mesh, i00, i10, i11, i01);
        Quad(mesh, n01, n11, n10, n00);
        Quad(mesh, n00, n10, i10, i00);
        Quad(mesh, i01, i11, n11, n01);
        Quad(mesh, i00, i01, n01, n00);
        Quad(mesh, n10, n11, i11, i10);
        return mesh;
    }

    public static EditableMesh Cylinder(Vector3 center, float radius, float halfLength, int slices)
    {
        var mesh = new EditableMesh();
        var front = new int[slices];
        var back = new int[slices];
        var cf = mesh.AddVertex(center + new Vector3(0f, 0f, halfLength));
        var cb = mesh.AddVertex(center + new Vector3(0f, 0f, -halfLength));
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var x = center.X + radius * MathF.Cos(a);
            var y = center.Y + radius * MathF.Sin(a);
            front[i] = mesh.AddVertex(new Vector3(x, y, center.Z + halfLength));
            back[i] = mesh.AddVertex(new Vector3(x, y, center.Z - halfLength));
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

    public static void AddPrism(EditableMesh mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 axisT, float thickness)
    {
        var half = axisT * (thickness * 0.5f);
        var i0 = mesh.AddVertex(a + half);
        var i1 = mesh.AddVertex(b + half);
        var i2 = mesh.AddVertex(c + half);
        var n0 = mesh.AddVertex(a - half);
        var n1 = mesh.AddVertex(b - half);
        var n2 = mesh.AddVertex(c - half);
        mesh.AddTriangle(i0, i1, i2);
        mesh.AddTriangle(n0, n2, n1);
        mesh.AddTriangle(i0, n0, n1);
        mesh.AddTriangle(i0, n1, i1);
        mesh.AddTriangle(i1, n1, n2);
        mesh.AddTriangle(i1, n2, i2);
        mesh.AddTriangle(i2, n2, n0);
        mesh.AddTriangle(i2, n0, i0);
    }

    public static EditableMesh Arrow(Vector3 from, Vector3 to, float radius)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 1e-4f)
            return Box(from - new Vector3(radius), from + new Vector3(radius));

        var axis = delta / length;
        var helper = MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(axis, helper));
        var v = Vector3.Cross(axis, u);
        var head = MathF.Min(length * 0.28f, radius * 4.5f);
        var shaft = MathF.Max(length - head, length * 0.55f);
        var mesh = new EditableMesh();
        const int slices = 8;
        var ring0 = new int[slices];
        var ring1 = new int[slices];
        var ring2 = new int[slices];
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var radial = u * MathF.Cos(a) + v * MathF.Sin(a);
            ring0[i] = mesh.AddVertex(from + radial * radius);
            ring1[i] = mesh.AddVertex(from + axis * shaft + radial * radius);
            ring2[i] = mesh.AddVertex(from + axis * shaft + radial * radius * 2.1f);
        }

        var tip = mesh.AddVertex(to);
        var tail = mesh.AddVertex(from);
        for (var i = 0; i < slices; i++)
        {
            var j = (i + 1) % slices;
            mesh.AddTriangle(tail, ring0[j], ring0[i]);
            mesh.AddTriangle(ring0[i], ring0[j], ring1[j]);
            mesh.AddTriangle(ring0[i], ring1[j], ring1[i]);
            mesh.AddTriangle(ring1[i], ring1[j], ring2[j]);
            mesh.AddTriangle(ring1[i], ring2[j], ring2[i]);
            mesh.AddTriangle(ring2[i], ring2[j], tip);
        }

        return mesh;
    }

    private static void Quad(EditableMesh mesh, int a, int b, int c, int d)
    {
        mesh.AddTriangle(a, b, c);
        mesh.AddTriangle(a, c, d);
    }
}
