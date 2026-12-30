namespace PressureTubeRig;

/// <summary>
/// Prescribed iris load-path screening from measured contacts.
/// Stacked petals stay non-bearing. Each leaf is carried by its spindle, bushing, seat ring, and lock.
/// Seals are not the steel path.
/// </summary>
internal static class IrisLoadPath
{
    public static IEnumerable<AirlockFinding> Screen(IrisHardwareFrame hardware, IrisPressureFrame pressure, LabResult lab)
    {
        yield return Inventory(hardware);
        yield return Contacts(hardware);
        yield return ForceBalance(pressure);
        foreach (var load in Loads(lab.Iris))
        {
            yield return Direction(hardware, pressure, load.KPa, load.Name, cabinHigh: true);
            yield return Direction(hardware, pressure, load.KPa, load.Name, cabinHigh: false);
        }
    }

    private static AirlockFinding ForceBalance(IrisPressureFrame pressure)
    {
        var cabinCloses = MathF.Abs(pressure.CabinExposedSumM2 - pressure.UnionAreaM2) <= 0.02f;
        var faultCloses = MathF.Abs(pressure.FaultExposedSumM2 - pressure.UnionAreaM2) <= 0.02f;
        var ok = cabinCloses && faultCloses && pressure.UnionAreaM2 > pressure.CrewBoreAreaM2;
        return Finding(
            "iris-force-balance",
            "Iris pressure-area force balance",
            ok,
            $"Crew bore area {pressure.CrewBoreAreaM2:0.000} m² is the 1.000 m opening. Housing-gasket inner radius {pressure.SealInnerRadiusM:0.000} m gives seal-disk area {pressure.SealDiskAreaM2:0.000} m². Closed leaves cover a union of {pressure.UnionAreaM2:0.000} m². Sum of full leaf plan areas {pressure.FullLeafAreaSumM2:0.000} m² counts overlapping petals twice. Cabin-facing exposed sum {pressure.CabinExposedSumM2:0.000} m² and fault-facing exposed sum {pressure.FaultExposedSumM2:0.000} m² assign each covered point to one leaf. Worst cabin-facing leaf {pressure.WorstCabinExposedM2:0.000} m², worst fault-facing leaf {pressure.WorstFaultExposedM2:0.000} m². Leaves run from r={pressure.LeafInnerRadiusM:0.000} m to r={pressure.LeafOuterRadiusM:0.000} m. Spindles sit at r={pressure.MeanSpindleRadiusM:0.000} m. Seat rings start at r={pressure.SeatInnerRadiusM:0.000} m.",
            ok ? "measured" : "fail");
    }

    private static AirlockFinding Inventory(IrisHardwareFrame hardware)
    {
        var ok = hardware.Leaves.Count == 24 && hardware.MotorCount == 24 && hardware.SpindleCount == 24 && hardware.LockCount == 24;
        return Finding(
            "iris-hardware",
            "Iris spindles, motors, and locks",
            ok,
            ok
                ? $"Measured {hardware.SpindleCount} spindles, {hardware.MotorCount} rotors, and {hardware.LockCount} lock guides. Support ring inner radius {hardware.RingInnerRadiusM * 1000f:0.0} mm, outer {hardware.RingOuterRadiusM * 1000f:0.0} mm."
                : $"Iris hardware count is leaves {hardware.Leaves.Count}, spindles {hardware.SpindleCount}, rotors {hardware.MotorCount}, lock guides {hardware.LockCount}.",
            ok ? "measured" : "fail");
    }

    private static AirlockFinding Contacts(IrisHardwareFrame hardware)
    {
        var ok = hardware.IndependentSupport;
        return Finding(
            "iris-contacts",
            "Iris closed-pose steel contacts",
            ok,
            $"Leaf-to-spindle worst {hardware.WorstSpindleGapM * 1000f:0.000} mm. Spindle-to-ring worst {hardware.WorstSpindleRingGapM * 1000f:0.000} mm. Bushing path worst {hardware.WorstBushingGapM * 1000f:0.000} mm. Motor-to-ring worst {hardware.Leaves.Max(leaf => leaf.MotorRingGapM) * 1000f:0.000} mm. Leaf-to-ring worst {hardware.WorstRingGapM * 1000f:0.000} mm. Leaf-to-seat worst {hardware.WorstSeatGapM * 1000f:0.000} mm. Seat-to-frame worst {hardware.WorstSeatFrameGapM * 1000f:0.000} mm. Leaf-to-annulus worst {hardware.WorstAnnulusGapM * 1000f:0.000} mm. Leaf-to-support worst {hardware.WorstSupportGapM * 1000f:0.000} mm. Pad worst {hardware.WorstPadGapM * 1000f:0.000} mm. Finger worst {hardware.WorstFingerGapM * 1000f:0.000} mm. Lock-shoe path worst {hardware.WorstShoeGapM * 1000f:0.000} mm. Neighbour steel gap worst {hardware.WorstNeighborGapM * 1000f:0.000} mm. Housing gasket contact {hardware.HousingContact}. Independent leaf support {hardware.IndependentSupport}. Petal steel bearing {hardware.PetalSteelBearing}.",
            ok ? "measured" : "fail");
    }

    private static AirlockFinding Direction(IrisHardwareFrame hardware, IrisPressureFrame pressure, float deltaKPa, string loadName, bool cabinHigh)
    {
        var direction = cabinHigh ? "cabin-high" : "fault-high";
        var pressurePa = deltaKPa * 1000f;
        var crewBoreForce = pressurePa * pressure.CrewBoreAreaM2;
        var sealDiskForce = pressurePa * pressure.SealDiskAreaM2;
        var unionForce = pressurePa * pressure.UnionAreaM2;
        var fullLeafSum = pressurePa * pressure.FullLeafAreaSumM2;
        var exposedSum = pressurePa * pressure.ExposedSumM2(cabinHigh);
        var worstLeafForce = pressurePa * pressure.WorstExposedM2(cabinHigh);
        var spindleRadius = Math.Max(1e-4f, hardware.MeanSpindleDiameterM * 0.5f);
        var spindleArea = MathF.PI * spindleRadius * spindleRadius;
        var shearMPa = worstLeafForce / spindleArea / 1_000_000f;
        var supportGap = hardware.FrameContact
            ? Math.Min(hardware.WorstSeatGapM, hardware.WorstSeatFrameGapM)
            : cabinHigh ? hardware.WorstAnnulusGapM : hardware.WorstSupportGapM;
        var steelPath = hardware.SpindleContact && hardware.SpindleSupported;
        var framePath = hardware.FrameContact;
        var lockPath = hardware.LockContact;
        var gasketMPa = hardware.HousingGasketAreaM2 > 1e-6f
            ? sealDiskForce / hardware.HousingGasketAreaM2 / 1_000_000f
            : float.PositiveInfinity;
        var shearOk = shearMPa < RigSpec.SteelYieldMPa * 0.577f;
        var sumsClose = MathF.Abs(exposedSum - unionForce) <= 0.03f * MathF.Max(unionForce, 1f);
        var ok = steelPath && framePath && lockPath && shearOk && sumsClose;
        var detail =
            $"{loadName} {direction}: crew-bore force {crewBoreForce / 1000f:0.0} kN on {pressure.CrewBoreAreaM2:0.000} m². " +
            $"Seal-disk force {sealDiskForce / 1000f:0.0} kN on gasket inner radius {pressure.SealInnerRadiusM:0.000} m. " +
            $"Union leaf force {unionForce / 1000f:0.0} kN. Exposed leaf-force sum {exposedSum / 1000f:0.0} kN. " +
            $"Full-leaf force sum {fullLeafSum / 1000f:0.0} kN counts overlap. Worst exposed leaf {worstLeafForce / 1000f:0.00} kN. " +
            $"Spindle shear {shearMPa:0.00} MPa on Ø{hardware.MeanSpindleDiameterM * 1000f:0.00} mm from that worst exposed leaf. " +
            $"Housing gasket compression {gasketMPa:0.00} MPa uses the seal-disk force and is a seal check, not the steel path. " +
            $"Support gap on this face {supportGap * 1000f:0.000} mm. " +
            $"Spindle contact {hardware.SpindleContact}, spindle supported {hardware.SpindleSupported}, lock contact {hardware.LockContact}, frame contact {hardware.FrameContact}, independent leaf support {hardware.IndependentSupport}. " +
            (ok
                ? "Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA."
                : "The measured steel path or the exposed-force sum does not close on this face. Stacked petals stay non-bearing; each leaf needs its own spindle, bushing, seat, and lock.");
        return Finding("iris-load-" + loadName + "-" + direction, "Iris load path " + loadName + " " + direction, ok, detail, ok ? "measured" : "fail");
    }

    private static IEnumerable<(string Name, float KPa)> Loads(TubeRun tube)
    {
        yield return ("design-100", 100f);
        yield return ("design-200", 200f);
        yield return ("vacuum", (float)tube.PeakVacuumDeltaKPa);
        yield return ("overpressure", (float)tube.PeakOverpressureDeltaKPa);
    }

    private static AirlockFinding Finding(string id, string title, bool ok, string detail, string verdict) =>
        new(id, "iris", title, ok, detail, verdict);
}
