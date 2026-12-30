namespace PressureTubeRig;

/// <summary>
/// Prescribed iris load-path screening from measured contacts.
/// Stacked petals stay non-bearing. Each leaf is carried by its spindle, bushing, seat ring, and lock.
/// Seals are not the steel path.
/// </summary>
internal static class IrisLoadPath
{
    public static IEnumerable<AirlockFinding> Screen(IrisHardwareFrame hardware, LabResult lab)
    {
        yield return Inventory(hardware);
        yield return Contacts(hardware);
        foreach (var load in Loads(lab.Iris))
        {
            yield return Direction(hardware, load.KPa, load.Name, cabinHigh: true);
            yield return Direction(hardware, load.KPa, load.Name, cabinHigh: false);
        }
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

    private static AirlockFinding Direction(IrisHardwareFrame hardware, float deltaKPa, string loadName, bool cabinHigh)
    {
        var direction = cabinHigh ? "cabin-high" : "fault-high";
        var pressurePa = deltaKPa * 1000f;
        var leafForce = pressurePa * hardware.MeanLeafAreaM2;
        var boreForce = pressurePa * hardware.BoreAreaM2;
        var spindleRadius = Math.Max(1e-4f, hardware.MeanSpindleDiameterM * 0.5f);
        var spindleArea = MathF.PI * spindleRadius * spindleRadius;
        var shearMPa = leafForce / spindleArea / 1_000_000f;
        var supportGap = hardware.FrameContact
            ? Math.Min(hardware.WorstSeatGapM, hardware.WorstSeatFrameGapM)
            : cabinHigh ? hardware.WorstAnnulusGapM : hardware.WorstSupportGapM;
        var steelPath = hardware.SpindleContact && hardware.SpindleSupported;
        var framePath = hardware.FrameContact;
        var lockPath = hardware.LockContact;
        var gasketMPa = hardware.HousingGasketAreaM2 > 1e-6f
            ? boreForce / hardware.HousingGasketAreaM2 / 1_000_000f
            : float.PositiveInfinity;
        var shearOk = shearMPa < RigSpec.SteelYieldMPa * 0.577f;
        var ok = steelPath && framePath && lockPath && shearOk;
        var detail =
            $"{loadName} {direction}: bore force {boreForce / 1000f:0.0} kN, mean leaf force {leafForce / 1000f:0.00} kN. " +
            $"Spindle shear {shearMPa:0.00} MPa on Ø{hardware.MeanSpindleDiameterM * 1000f:0.00} mm. " +
            $"Housing gasket compression {gasketMPa:0.00} MPa is a seal check, not the steel path. " +
            $"Support gap on this face {supportGap * 1000f:0.000} mm. " +
            $"Spindle contact {hardware.SpindleContact}, spindle supported {hardware.SpindleSupported}, lock contact {hardware.LockContact}, frame contact {hardware.FrameContact}, independent leaf support {hardware.IndependentSupport}. " +
            (ok
                ? "Measured steel contacts carry this prescribed load in screening. This is not a contact FEA."
                : "The measured steel path does not close on this face. Stacked petals stay non-bearing; each leaf needs its own spindle, bushing, seat, and lock.");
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
