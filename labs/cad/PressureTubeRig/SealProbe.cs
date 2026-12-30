using System.Numerics;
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
        var gapZ = Separation(a.Min.Z, a.Max.Z, b.Min.Z, b.Max.Z);
        var overlapX = Overlap(a.Min.X, a.Max.X, b.Min.X, b.Max.X);
        var overlapY = Overlap(a.Min.Y, a.Max.Y, b.Min.Y, b.Max.Y);
        var contact = gapZ <= RigSpec.GasketSqueezeM + 0.0005f && overlapX >= 0.008f && overlapY >= 0.008f;
        var detail = contact
            ? $"{leaf.Name} to {seat.Name}: Z gap {gapZ * 1000f:0.00} mm, overlap {overlapX * 1000f:0}×{overlapY * 1000f:0} mm."
            : $"{leaf.Name} to {seat.Name}: Z gap {gapZ * 1000f:0.00} mm, overlap {overlapX * 1000f:0}×{overlapY * 1000f:0} mm; seal contact is not closed.";
        return new SealGap(leaf.Name, seat.Name, gapZ, overlapX, overlapY, contact, detail);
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

    private static float Separation(float a0, float a1, float b0, float b1)
    {
        if (a1 < b0)
            return b0 - a1;
        if (b1 < a0)
            return a0 - b1;
        return 0f;
    }

    private static float Overlap(float a0, float a1, float b0, float b1) =>
        MathF.Max(0f, MathF.Min(a1, b1) - MathF.Max(a0, b0));
}
