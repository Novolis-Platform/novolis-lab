using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Pressure-exposed iris areas and support radii measured from the closed CAD pose.
/// Plan union and facing-side exposed areas come from CadQuery.ExposedPlan.
/// </summary>
internal static class IrisPressure
{
    public static IrisPressureFrame Measure(IReadOnlyList<CadTourSolid> solids)
    {
        var leaves = IrisPlate.SortedLeaves(solids);
        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        var housing = SealProbe.Find(solids, "iris-housing-gasket");
        var sealInner = housing is null ? RigSpec.IrisHousingRadius : InnerRadius(housing, center);
        var leafInner = leaves.Min(leaf => MinRadius(leaf, center));
        var leafOuter = leaves.Max(leaf => MaxRadius(leaf, center));
        var cabin = CadQuery.ExposedPlan(leaves, Vector3.UnitZ);
        var fault = CadQuery.ExposedPlan(leaves, -Vector3.UnitZ);

        var measured = new List<IrisLeafPressure>(leaves.Count);
        var spindleRadii = new List<float>();
        var thicknesses = new List<float>();
        var freeWidths = new List<float>();
        for (var i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            var id = leaf.Name.Split('/').Last().Replace("leaf-", "", StringComparison.OrdinalIgnoreCase);
            var spindle = SealProbe.Find(solids, "iris-hardware/spindle-" + id);
            var spindleRadius = spindle is null
                ? 0f
                : Radius((SealProbe.Bounds(spindle).Min + SealProbe.Bounds(spindle).Max) * 0.5f, center);
            var thickness = Thickness(leaf);
            var frame = IrisPlate.Frame(leaf, leaves);
            spindleRadii.Add(spindleRadius);
            thicknesses.Add(thickness);
            freeWidths.Add(frame.FreeWidthM);
            measured.Add(new IrisLeafPressure(
                id,
                cabin.Parts[i].FullAreaM2,
                cabin.Parts[i].ExposedAreaM2,
                fault.Parts[i].ExposedAreaM2,
                MinRadius(leaf, center),
                MaxRadius(leaf, center),
                spindleRadius,
                thickness));
        }

        var seat = SealProbe.Find(solids, "iris-seat-ring-00");
        var gasketSpans = solids
            .Where(solid => solid.Name.StartsWith("iris-petal-gasket-", StringComparison.OrdinalIgnoreCase))
            .Select(solid => SealProbe.Bounds(solid).Max.Z - SealProbe.Bounds(solid).Min.Z)
            .ToArray();
        return new IrisPressureFrame(
            MathF.PI * RigSpec.IrisBoreRadius * RigSpec.IrisBoreRadius,
            sealInner,
            MathF.PI * sealInner * sealInner,
            cabin.UnionAreaM2,
            cabin.FullAreaSumM2,
            cabin.ExposedAreaSumM2,
            fault.ExposedAreaSumM2,
            cabin.Parts.Max(part => part.ExposedAreaM2),
            fault.Parts.Max(part => part.ExposedAreaM2),
            leafInner,
            leafOuter,
            spindleRadii.Average(),
            seat is null ? 0f : InnerRadius(seat, center),
            thicknesses.Average(),
            freeWidths.Average(),
            gasketSpans.Length == 0 ? 0f : gasketSpans.Min(),
            gasketSpans.Length == 0 ? 0f : gasketSpans.Max(),
            measured);
    }

    private static float Thickness(CadTourSolid leaf)
    {
        var box = SealProbe.Bounds(leaf);
        var size = box.Max - box.Min;
        return new[] { size.X, size.Y, size.Z }.Min();
    }

    private static float MinRadius(CadTourSolid leaf, Vector3 center) =>
        leaf.Vertices.Min(vertex => Radius(vertex, center));

    private static float MaxRadius(CadTourSolid leaf, Vector3 center) =>
        leaf.Vertices.Max(vertex => Radius(vertex, center));

    private static float InnerRadius(CadTourSolid solid, Vector3 center) =>
        solid.Vertices.Min(vertex => Radius(vertex, center));

    private static float Radius(Vector3 point, Vector3 center)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
