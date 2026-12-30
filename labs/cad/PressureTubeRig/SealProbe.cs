using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class SealProbe
{
    public static CadTourSolid? Find(IReadOnlyList<CadTourSolid> solids, string name) =>
        solids.FirstOrDefault(solid => string.Equals(solid.Name, name, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<CadTourSolid> Named(IReadOnlyList<CadTourSolid> solids, string prefix) =>
        solids.Where(solid => solid.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();

    public static (Vector3 Min, Vector3 Max) Bounds(CadTourSolid solid)
    {
        var min = solid.Vertices.Aggregate(Vector3.Min);
        var max = solid.Vertices.Aggregate(Vector3.Max);
        return (min, max);
    }

    public static SealGap Measure(CadTourSolid leaf, CadTourSolid seat)
    {
        var a = Bounds(leaf);
        var b = Bounds(seat);
        var gap = MeshGap(leaf, seat);
        var overlapX = Overlap(a.Min.X, a.Max.X, b.Min.X, b.Max.X);
        var overlapY = Overlap(a.Min.Y, a.Max.Y, b.Min.Y, b.Max.Y);
        var contact = gap <= RigSpec.GasketSqueezeM + 0.0005f && overlapX >= 0.008f && overlapY >= 0.008f;
        var detail = contact
            ? $"{leaf.Name} to {seat.Name}: mesh gap {gap * 1000f:0.00} mm, overlap {overlapX * 1000f:0}×{overlapY * 1000f:0} mm."
            : $"{leaf.Name} to {seat.Name}: mesh gap {gap * 1000f:0.00} mm, overlap {overlapX * 1000f:0}×{overlapY * 1000f:0} mm; seal contact is not closed.";
        return new SealGap(leaf.Name, seat.Name, gap, overlapX, overlapY, contact, detail);
    }

    public static float Land(CadTourSolid leaf, float clearW, float clearH, Vector3 openingCenter)
    {
        var box = Bounds(leaf);
        var left = openingCenter.X - clearW * 0.5f - box.Min.X;
        var right = box.Max.X - (openingCenter.X + clearW * 0.5f);
        var bottom = openingCenter.Y - clearH * 0.5f - box.Min.Y;
        var top = box.Max.Y - (openingCenter.Y + clearH * 0.5f);
        return MathF.Min(MathF.Min(left, right), MathF.Min(bottom, top));
    }

    public static float MeshGap(CadTourSolid a, CadTourSolid b) =>
        CadQuery.Gap(a, b);

    public static SealPath Trace(IReadOnlyList<Vector3> stations, CadTourSolid leaf, CadTourSolid seat)
    {
        var path = CadQuery.ContactPath(leaf, seat, stations, RigSpec.GasketSqueezeM);
        return new SealPath(path.MaxGapM, path.OpenGapM, path.LengthM, path.AreaM2, path.Samples.Count);
    }

    public static SealPath Combine(IEnumerable<SealPath> paths)
    {
        var maxGap = 0.0;
        var maxOpen = 0.0;
        var perimeter = 0.0;
        var area = 0.0;
        var samples = 0;
        foreach (var path in paths)
        {
            maxGap = Math.Max(maxGap, path.MaxGapM);
            maxOpen = Math.Max(maxOpen, path.OpenGapM);
            perimeter += path.PerimeterM;
            area += path.AreaM2;
            samples += path.Samples;
        }

        return new SealPath(maxGap, maxOpen, perimeter, area, samples);
    }

    public static IReadOnlyList<Vector3> LineStations(Vector3 a, Vector3 b, int count) =>
        CadMeshClearance.LineStations(a, b, count);

    public static IReadOnlyList<Vector3> CircleStations(Vector3 center, float radius, int count) =>
        CadMeshClearance.CircleStations(center, Vector3.UnitX, Vector3.UnitY, radius, count);

    private static float Overlap(float a0, float a1, float b0, float b1) =>
        MathF.Max(0f, MathF.Min(a1, b1) - MathF.Max(a0, b0));
}
