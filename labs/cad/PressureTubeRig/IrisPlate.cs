using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Iris petal screening from measured radial span, thickness, and neighbour overlap.
/// Overlapping petals support the long edges. This is still a Navier plate, not contact FEA.
/// </summary>
internal static class IrisPlate
{
    public static IrisPlateFrame Frame(CadTourSolid leaf, IReadOnlyList<CadTourSolid> leaves)
    {
        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        var radial = RadialSpan(leaf, center);
        var thickness = Thickness(leaf);
        var neighbors = Neighbors(leaf, leaves);
        var overlap = 0f;
        foreach (var neighbor in neighbors)
            overlap += OverlapWidth(leaf, neighbor, center);

        var freeWidth = MathF.Max(0.020f, CircumferentialWidth(leaf, center) - overlap);
        return new IrisPlateFrame(radial, freeWidth, thickness, overlap, neighbors.Count);
    }

    public static PlateResult Solve(CadTourSolid leaf, IReadOnlyList<CadTourSolid> leaves, float pressurePa)
    {
        var frame = Frame(leaf, leaves);
        return PlateStudy.Solve(frame.RadialSpanM, frame.FreeWidthM, frame.ThicknessM, pressurePa);
    }

    public static IReadOnlyList<CadTourSolid> SortedLeaves(IReadOnlyList<CadTourSolid> solids) =>
        solids.Where(IsLeaf)
            .OrderBy(leaf => Angle(Centroid(leaf), new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ)))
            .ToArray();

    public static bool IsLeaf(CadTourSolid solid) =>
        solid.Name.Contains("leaves/leaf", StringComparison.OrdinalIgnoreCase)
        || solid.Name.Contains("/leaf-", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<CadTourSolid> Neighbors(CadTourSolid leaf, IReadOnlyList<CadTourSolid> leaves)
    {
        var ordered = leaves.OrderBy(item => Angle(Centroid(item), new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ))).ToArray();
        var index = Array.FindIndex(ordered, item => item.Name == leaf.Name);
        if (index < 0 || ordered.Length < 2)
            return [];
        return
        [
            ordered[(index + ordered.Length - 1) % ordered.Length],
            ordered[(index + 1) % ordered.Length],
        ];
    }

    private static float OverlapWidth(CadTourSolid leaf, CadTourSolid neighbor, Vector3 center)
    {
        if (SealProbe.MeshGap(leaf, neighbor) > RigSpec.GasketSqueezeM + 0.002f)
            return 0f;

        return MathF.Max(0f, TangentWidth(leaf, neighbor, center));
    }

    private static float RadialSpan(CadTourSolid leaf, Vector3 center)
    {
        var min = float.PositiveInfinity;
        var max = 0f;
        foreach (var vertex in leaf.Vertices)
        {
            var radius = Radius(vertex, center);
            min = MathF.Min(min, radius);
            max = MathF.Max(max, radius);
        }

        return MathF.Max(0.020f, max - min);
    }

    private static float CircumferentialWidth(CadTourSolid leaf, Vector3 center)
    {
        var tangent = TangentAxis(leaf, center);
        var min = float.PositiveInfinity;
        var max = float.NegativeInfinity;
        foreach (var vertex in leaf.Vertices)
        {
            var t = (vertex.X - center.X) * tangent.X + (vertex.Y - center.Y) * tangent.Y;
            min = MathF.Min(min, t);
            max = MathF.Max(max, t);
        }

        return MathF.Max(0.020f, max - min);
    }

    private static float TangentWidth(CadTourSolid leaf, CadTourSolid neighbor, Vector3 center)
    {
        var tangent = TangentAxis(leaf, center);
        float Range(CadTourSolid solid, out float min, out float max)
        {
            min = float.PositiveInfinity;
            max = float.NegativeInfinity;
            foreach (var vertex in solid.Vertices)
            {
                var t = (vertex.X - center.X) * tangent.X + (vertex.Y - center.Y) * tangent.Y;
                min = MathF.Min(min, t);
                max = MathF.Max(max, t);
            }

            return max - min;
        }

        Range(leaf, out var a0, out var a1);
        Range(neighbor, out var b0, out var b1);
        return MathF.Max(0f, MathF.Min(a1, b1) - MathF.Max(a0, b0));
    }

    private static Vector3 TangentAxis(CadTourSolid leaf, Vector3 center)
    {
        var centroid = Centroid(leaf);
        var radial = new Vector3(centroid.X - center.X, centroid.Y - center.Y, 0f);
        if (radial.LengthSquared() < 1e-8f)
            radial = Vector3.UnitX;
        radial = Vector3.Normalize(radial);
        return new Vector3(-radial.Y, radial.X, 0f);
    }

    private static float Thickness(CadTourSolid leaf)
    {
        var box = SealProbe.Bounds(leaf);
        var size = box.Max - box.Min;
        return new[] { size.X, size.Y, size.Z }.Min();
    }

    private static Vector3 Centroid(CadTourSolid leaf) =>
        leaf.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex) / leaf.Vertices.Length;

    private static float Radius(Vector3 point, Vector3 center)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static float Angle(Vector3 point, Vector3 center) =>
        MathF.Atan2(point.Y - center.Y, point.X - center.X);
}
