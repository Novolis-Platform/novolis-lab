using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Iris petal screening from measured radial span, thickness, and neighbour overlap.
/// Plan overlap is the XY intersection of neighbouring petals. Bearing overlap counts only when the meshes are within gasket squeeze.
/// </summary>
internal static class IrisPlate
{
    public static IrisPlateFrame Frame(CadTourSolid leaf, IReadOnlyList<CadTourSolid> leaves)
    {
        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        var radial = RadialSpan(leaf, center);
        var thickness = Thickness(leaf);
        var neighbors = Neighbors(leaf, leaves);
        var plan = 0f;
        var bearing = 0f;
        var gap = 0f;
        foreach (var neighbor in neighbors)
        {
            var pairPlan = PlanOverlap(leaf, neighbor, center);
            var pairGap = SealProbe.MeshGap(leaf, neighbor);
            plan += pairPlan;
            gap = MathF.Max(gap, pairGap);
            if (pairGap <= RigSpec.GasketSqueezeM + 0.002f)
                bearing += pairPlan;
        }

        var width = CircumferentialWidth(leaf, center);
        var freeWidth = MathF.Max(0.020f, width - bearing);
        return new IrisPlateFrame(radial, freeWidth, thickness, bearing, neighbors.Count, plan, gap);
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

    public static float PlanOverlap(CadTourSolid leaf, CadTourSolid neighbor, Vector3 center)
    {
        var minR = MathF.Max(0.05f, MathF.Min(MinRadius(leaf, center), MinRadius(neighbor, center)));
        var maxR = MathF.Min(MaxRadius(leaf, center), MaxRadius(neighbor, center));
        var widths = new List<float>();
        for (var i = 0; i <= 8; i++)
        {
            var radius = minR + (maxR - minR) * i / 8f;
            widths.Add(AngularOverlap(Cover(leaf, center, radius), Cover(neighbor, center, radius)) * radius);
        }

        return widths.Count == 0 ? 0f : widths.Average();
    }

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

    private static float RadialSpan(CadTourSolid leaf, Vector3 center) =>
        MathF.Max(0.020f, MaxRadius(leaf, center) - MinRadius(leaf, center));

    private static float CircumferentialWidth(CadTourSolid leaf, Vector3 center)
    {
        var radius = 0.5f * (MinRadius(leaf, center) + MaxRadius(leaf, center));
        var span = Cover(leaf, center, MathF.Max(0.05f, radius)).Sum(range => range.A1 - range.A0);
        return MathF.Max(0.020f, span * radius);
    }

    private static List<(float A0, float A1)> Cover(CadTourSolid leaf, Vector3 center, float radius)
    {
        var hits = new List<float>();
        const int samples = 360;
        for (var i = 0; i < samples; i++)
        {
            var angle = i * (MathF.PI * 2f / samples);
            var point = new Vector3(center.X + MathF.Cos(angle) * radius, center.Y + MathF.Sin(angle) * radius, 0f);
            if (InPlan(leaf, point))
                hits.Add(angle);
        }

        return Merge(hits, MathF.PI * 2f / samples * 1.5f);
    }

    private static bool InPlan(CadTourSolid leaf, Vector3 point)
    {
        for (var i = 0; i + 2 < leaf.Indices.Length; i += 3)
        {
            var a = leaf.Vertices[leaf.Indices[i]];
            var b = leaf.Vertices[leaf.Indices[i + 1]];
            var c = leaf.Vertices[leaf.Indices[i + 2]];
            if (ContainsXy(point, a, b, c))
                return true;
        }

        return false;
    }

    private static bool ContainsXy(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
    {
        var v0x = c.X - a.X;
        var v0y = c.Y - a.Y;
        var v1x = b.X - a.X;
        var v1y = b.Y - a.Y;
        var v2x = point.X - a.X;
        var v2y = point.Y - a.Y;
        var dot00 = v0x * v0x + v0y * v0y;
        var dot01 = v0x * v1x + v0y * v1y;
        var dot02 = v0x * v2x + v0y * v2y;
        var dot11 = v1x * v1x + v1y * v1y;
        var dot12 = v1x * v2x + v1y * v2y;
        var denom = dot00 * dot11 - dot01 * dot01;
        if (MathF.Abs(denom) < 1e-12f)
            return false;
        var u = (dot11 * dot02 - dot01 * dot12) / denom;
        var v = (dot00 * dot12 - dot01 * dot02) / denom;
        return u >= -1e-5f && v >= -1e-5f && u + v <= 1.00001f;
    }

    private static List<(float A0, float A1)> Merge(List<float> hits, float gap)
    {
        var ranges = new List<(float A0, float A1)>();
        if (hits.Count == 0)
            return ranges;
        hits.Sort();
        var start = hits[0];
        var prev = hits[0];
        for (var i = 1; i < hits.Count; i++)
        {
            if (hits[i] - prev > gap)
            {
                ranges.Add((start, prev));
                start = hits[i];
            }

            prev = hits[i];
        }

        ranges.Add((start, prev));
        if (ranges.Count > 1 && hits[0] + MathF.PI * 2f - hits[^1] <= gap)
        {
            var first = ranges[0];
            var last = ranges[^1];
            ranges.RemoveAt(ranges.Count - 1);
            ranges[0] = (last.A0 - MathF.PI * 2f, first.A1);
        }

        return ranges;
    }

    private static float AngularOverlap(List<(float A0, float A1)> a, List<(float A0, float A1)> b)
    {
        var overlap = 0f;
        foreach (var left in a)
        {
            foreach (var right in b)
            {
                overlap += IntervalOverlap(left.A0, left.A1, right.A0, right.A1);
                overlap += IntervalOverlap(left.A0, left.A1, right.A0 + MathF.PI * 2f, right.A1 + MathF.PI * 2f);
                overlap += IntervalOverlap(left.A0 + MathF.PI * 2f, left.A1 + MathF.PI * 2f, right.A0, right.A1);
            }
        }

        return overlap;
    }

    private static float IntervalOverlap(float a0, float a1, float b0, float b1) =>
        MathF.Max(0f, MathF.Min(a1, b1) - MathF.Max(a0, b0));

    private static float Thickness(CadTourSolid leaf)
    {
        var box = SealProbe.Bounds(leaf);
        var size = box.Max - box.Min;
        return new[] { size.X, size.Y, size.Z }.Min();
    }

    private static Vector3 Centroid(CadTourSolid leaf) =>
        leaf.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex) / leaf.Vertices.Length;

    private static float MinRadius(CadTourSolid leaf, Vector3 center) =>
        leaf.Vertices.Min(vertex => Radius(vertex, center));

    private static float MaxRadius(CadTourSolid leaf, Vector3 center) =>
        leaf.Vertices.Max(vertex => Radius(vertex, center));

    private static float Radius(Vector3 point, Vector3 center)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static float Angle(Vector3 point, Vector3 center) =>
        MathF.Atan2(point.Y - center.Y, point.X - center.X);
}
