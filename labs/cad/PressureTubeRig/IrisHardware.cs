using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Closed-pose iris contacts and drive sizes measured from the tessellated hardware.
/// </summary>
internal static class IrisHardware
{
    public static IrisHardwareFrame Measure(CadSession session) =>
        Measure(CadTourSolids.Remaining(session.Document));

    public static IrisHardwareFrame Measure(IReadOnlyList<CadTourSolid> solids)
    {
        var leaves = IrisPlate.SortedLeaves(solids);
        var ring = Require(solids, "iris-hardware/support-ring-fused");
        var housing = Require(solids, "iris-housing-gasket");
        var adapter = Require(solids, "iris-adapter");
        var support = SealProbe.Find(solids, "iris-hardware/housing-seal-support");
        var annulus = SealProbe.Find(solids, "iris-hardware/bulkhead-seat-annulus");
        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        var measured = new List<IrisLeafHardware>(leaves.Count);
        for (var i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            var id = leaf.Name.Split('/').Last().Replace("leaf-", "", StringComparison.OrdinalIgnoreCase);
            var spindle = Require(solids, "iris-hardware/spindle-" + id);
            var pad = SealProbe.Find(solids, "iris-closure/door/moving/pad-" + id);
            var finger = SealProbe.Find(solids, "iris-closure/door/moving/finger-" + id);
            var guide = SealProbe.Find(solids, "iris-closure/door/guides/guide-" + id);
            var motor = Require(solids, "iris-hardware/motor-" + id + "/housing");
            var rotor = Require(solids, "iris-hardware/motor-" + id + "/rotor");
            var neighbor = leaves[(i + 1) % leaves.Count];
            var petal = SealProbe.Find(solids, "iris-petal-gasket-" + i.ToString("00"));
            var bushing = SealProbe.Find(solids, "iris-spindle-bushing-" + id);
            var shoePad = SealProbe.Find(solids, "iris-lock-shoe-pad-" + id);
            var shoeFinger = SealProbe.Find(solids, "iris-lock-shoe-finger-" + id);
            var seat = NearestSeat(solids, leaf);
            var health = MeshHealth.Measure(leaf);
            var spindleBox = SealProbe.Bounds(spindle);
            var rotorBox = SealProbe.Bounds(rotor);
            var spindleSize = spindleBox.Max - spindleBox.Min;
            var rotorSize = rotorBox.Max - rotorBox.Min;
            var spindleCenter = (spindleBox.Min + spindleBox.Max) * 0.5f;
            var leafCenter = Centroid(leaf);
            measured.Add(new IrisLeafHardware(
                id,
                SealProbe.MeshGap(leaf, spindle),
                Gap(leaf, pad),
                Gap(leaf, finger),
                Gap(leaf, guide),
                SealProbe.MeshGap(leaf, ring),
                SealProbe.MeshGap(leaf, housing),
                Gap(leaf, support),
                Gap(leaf, annulus),
                SealProbe.MeshGap(spindle, ring),
                SealProbe.MeshGap(spindle, rotor),
                SealProbe.MeshGap(motor, ring),
                SealProbe.MeshGap(leaf, neighbor),
                Gap(leaf, petal),
                BushingPath(spindle, bushing, ring),
                Gap(leaf, seat),
                SeatFrameGap(seat, adapter, annulus, support),
                ShoePath(leaf, pad, finger, shoePad, shoeFinger),
                PlanArea(leaf),
                (float)(health.VolumeM3 * RigSpec.SteelDensity),
                Radius(leafCenter, spindleCenter),
                Thickness(leaf),
                MathF.Max(spindleSize.X, spindleSize.Y),
                MathF.Max(rotorSize.X, rotorSize.Y),
                rotorSize.Z,
                CoilVolume(solids, id)));
        }

        var housingArea = PlanArea(housing);
        return new IrisHardwareFrame(
            measured,
            InnerRadius(ring, center),
            OuterRadius(ring, center),
            SealProbe.MeshGap(housing, adapter),
            housingArea > 1e-4f ? housingArea : MathF.PI * (OuterRadius(housing, center) * OuterRadius(housing, center) - InnerRadius(housing, center) * InnerRadius(housing, center)),
            MathF.PI * RigSpec.IrisBoreRadius * RigSpec.IrisBoreRadius,
            solids.Count(solid => solid.Name.Contains("/rotor", StringComparison.OrdinalIgnoreCase)),
            solids.Count(solid => solid.Name.Contains("/guides/guide-", StringComparison.OrdinalIgnoreCase)),
            solids.Count(solid => solid.Name.Contains("iris-hardware/spindle-", StringComparison.OrdinalIgnoreCase)));
    }

    public static double MotorTorqueNm(IrisHardwareFrame hardware)
    {
        var radius = Math.Max(1e-4, hardware.MeanRotorDiameterM * 0.5);
        var length = Math.Max(1e-4, hardware.MeanRotorLengthM);
        return LabAir.IrisMotorAirGapShearPa * 2.0 * Math.PI * radius * radius * length;
    }

    private static float CoilVolume(IReadOnlyList<CadTourSolid> solids, string id)
    {
        var volume = 0f;
        foreach (var solid in solids)
        {
            if (!solid.Name.Contains("iris-hardware/motor-" + id + "/coil-", StringComparison.OrdinalIgnoreCase))
                continue;
            volume += MeshHealth.Measure(solid).VolumeM3;
        }

        return volume;
    }

    private static float PlanArea(CadTourSolid solid)
    {
        var area = 0f;
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
        {
            var a = solid.Vertices[solid.Indices[i]];
            var b = solid.Vertices[solid.Indices[i + 1]];
            var c = solid.Vertices[solid.Indices[i + 2]];
            area += MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) * 0.5f;
        }

        return area * 0.5f;
    }

    private static float Thickness(CadTourSolid leaf)
    {
        var box = SealProbe.Bounds(leaf);
        var size = box.Max - box.Min;
        return new[] { size.X, size.Y, size.Z }.Min();
    }

    private static float Gap(CadTourSolid a, CadTourSolid? b) =>
        b is null ? float.PositiveInfinity : SealProbe.MeshGap(a, b);

    private static float BushingPath(CadTourSolid spindle, CadTourSolid? bushing, CadTourSolid ring)
    {
        if (bushing is null)
            return SealProbe.MeshGap(spindle, ring);
        return MathF.Max(SealProbe.MeshGap(spindle, bushing), SealProbe.MeshGap(bushing, ring));
    }

    private static float ShoePath(
        CadTourSolid leaf,
        CadTourSolid? pad,
        CadTourSolid? finger,
        CadTourSolid? shoePad,
        CadTourSolid? shoeFinger)
    {
        var padPath = shoePad is null
            ? Gap(leaf, pad)
            : MathF.Max(Gap(pad ?? leaf, shoePad), SealProbe.MeshGap(shoePad, leaf));
        var fingerPath = shoeFinger is null
            ? Gap(leaf, finger)
            : MathF.Max(Gap(finger ?? leaf, shoeFinger), SealProbe.MeshGap(shoeFinger, leaf));
        return MathF.Min(padPath, fingerPath);
    }

    private static float SeatFrameGap(CadTourSolid? seat, CadTourSolid adapter, CadTourSolid? annulus, CadTourSolid? support)
    {
        if (seat is null)
            return float.PositiveInfinity;
        return MathF.Min(SealProbe.MeshGap(seat, adapter), MathF.Min(Gap(seat, annulus), Gap(seat, support)));
    }

    private static CadTourSolid? NearestSeat(IReadOnlyList<CadTourSolid> solids, CadTourSolid leaf)
    {
        var leafZ = 0.5f * (SealProbe.Bounds(leaf).Min.Z + SealProbe.Bounds(leaf).Max.Z);
        return solids
            .Where(solid => solid.Name.StartsWith("iris-seat-ring-", StringComparison.OrdinalIgnoreCase))
            .OrderBy(solid => MathF.Abs(0.5f * (SealProbe.Bounds(solid).Min.Z + SealProbe.Bounds(solid).Max.Z) - leafZ))
            .FirstOrDefault();
    }

    private static CadTourSolid Require(IReadOnlyList<CadTourSolid> solids, string name) =>
        SealProbe.Find(solids, name) ?? throw new InvalidOperationException("Iris hardware is missing " + name + ".");

    private static Vector3 Centroid(CadTourSolid solid) =>
        solid.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex) / solid.Vertices.Length;

    private static float Radius(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static float InnerRadius(CadTourSolid solid, Vector3 center) =>
        solid.Vertices.Min(vertex => Radius(vertex, center));

    private static float OuterRadius(CadTourSolid solid, Vector3 center) =>
        solid.Vertices.Max(vertex => Radius(vertex, center));
}
