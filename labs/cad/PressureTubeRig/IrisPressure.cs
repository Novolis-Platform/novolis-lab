using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Pressure-exposed iris areas and support radii measured from the closed CAD pose.
/// Full leaf plan area counts both overlapping faces. Exposed area assigns each covered XY point to the facing leaf.
/// </summary>
internal static class IrisPressure
{
    private const int Grid = 240;
    private const float Extent = 1.70f;

    public static IrisPressureFrame Measure(IReadOnlyList<CadTourSolid> solids)
    {
        var leaves = IrisPlate.SortedLeaves(solids);
        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        var housing = SealProbe.Find(solids, "iris-housing-gasket");
        var sealInner = housing is null ? RigSpec.IrisHousingRadius : InnerRadius(housing, center);
        var leafInner = leaves.Min(leaf => MinRadius(leaf, center));
        var leafOuter = leaves.Max(leaf => MaxRadius(leaf, center));
        var cell = 2f * Extent / Grid;
        var cellArea = cell * cell;
        var cabinZ = new float[Grid, Grid];
        var faultZ = new float[Grid, Grid];
        var cabinLeaf = new int[Grid, Grid];
        var faultLeaf = new int[Grid, Grid];
        var covered = new bool[Grid, Grid];
        for (var iy = 0; iy < Grid; iy++)
        {
            for (var ix = 0; ix < Grid; ix++)
            {
                cabinZ[ix, iy] = float.NegativeInfinity;
                faultZ[ix, iy] = float.PositiveInfinity;
                cabinLeaf[ix, iy] = -1;
                faultLeaf[ix, iy] = -1;
            }
        }

        var masks = new bool[leaves.Count][,];
        for (var li = 0; li < leaves.Count; li++)
        {
            var leaf = leaves[li];
            var z = 0.5f * (SealProbe.Bounds(leaf).Min.Z + SealProbe.Bounds(leaf).Max.Z);
            var mask = Raster(leaf, center, cell);
            masks[li] = mask;
            for (var iy = 0; iy < Grid; iy++)
            {
                for (var ix = 0; ix < Grid; ix++)
                {
                    if (!mask[ix, iy])
                        continue;
                    covered[ix, iy] = true;
                    if (z > cabinZ[ix, iy])
                    {
                        cabinZ[ix, iy] = z;
                        cabinLeaf[ix, iy] = li;
                    }

                    if (z < faultZ[ix, iy])
                    {
                        faultZ[ix, iy] = z;
                        faultLeaf[ix, iy] = li;
                    }
                }
            }
        }

        var cabinAreas = new float[leaves.Count];
        var faultAreas = new float[leaves.Count];
        var fullAreas = new float[leaves.Count];
        var union = 0f;
        for (var iy = 0; iy < Grid; iy++)
        {
            for (var ix = 0; ix < Grid; ix++)
            {
                if (!covered[ix, iy])
                    continue;
                union += cellArea;
                if (cabinLeaf[ix, iy] >= 0)
                    cabinAreas[cabinLeaf[ix, iy]] += cellArea;
                if (faultLeaf[ix, iy] >= 0)
                    faultAreas[faultLeaf[ix, iy]] += cellArea;
            }
        }

        for (var li = 0; li < leaves.Count; li++)
        {
            for (var iy = 0; iy < Grid; iy++)
            for (var ix = 0; ix < Grid; ix++)
                if (masks[li][ix, iy])
                    fullAreas[li] += cellArea;
        }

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
                fullAreas[i],
                cabinAreas[i],
                faultAreas[i],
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
            union,
            fullAreas.Sum(),
            cabinAreas.Sum(),
            faultAreas.Sum(),
            cabinAreas.Max(),
            faultAreas.Max(),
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

    private static bool[,] Raster(CadTourSolid leaf, Vector3 center, float cell)
    {
        var mask = new bool[Grid, Grid];
        for (var i = 0; i + 2 < leaf.Indices.Length; i += 3)
        {
            var a = leaf.Vertices[leaf.Indices[i]];
            var b = leaf.Vertices[leaf.Indices[i + 1]];
            var c = leaf.Vertices[leaf.Indices[i + 2]];
            var minX = MathF.Min(a.X, MathF.Min(b.X, c.X));
            var maxX = MathF.Max(a.X, MathF.Max(b.X, c.X));
            var minY = MathF.Min(a.Y, MathF.Min(b.Y, c.Y));
            var maxY = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            var ix0 = System.Math.Clamp((int)MathF.Floor((minX - center.X + Extent) / cell), 0, Grid - 1);
            var ix1 = System.Math.Clamp((int)MathF.Floor((maxX - center.X + Extent) / cell), 0, Grid - 1);
            var iy0 = System.Math.Clamp((int)MathF.Floor((minY - center.Y + Extent) / cell), 0, Grid - 1);
            var iy1 = System.Math.Clamp((int)MathF.Floor((maxY - center.Y + Extent) / cell), 0, Grid - 1);
            for (var iy = iy0; iy <= iy1; iy++)
            {
                for (var ix = ix0; ix <= ix1; ix++)
                {
                    var point = new Vector3(
                        center.X - Extent + (ix + 0.5f) * cell,
                        center.Y - Extent + (iy + 0.5f) * cell,
                        0f);
                    if (ContainsXy(point, a, b, c))
                        mask[ix, iy] = true;
                }
            }
        }

        return mask;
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
