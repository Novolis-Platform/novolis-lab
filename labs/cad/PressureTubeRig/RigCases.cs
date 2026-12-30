namespace PressureTubeRig;

internal static class RigCases
{
    public static IReadOnlyList<RigCaseResult> Run(LabResult lab)
    {
        return
        [
            SlamShutMechanism(lab),
            HingeClose(lab),
            Vacuum(lab),
            Overpressure(lab),
            Materials(lab),
            MassBalance(lab),
            Witness(lab),
        ];
    }

    private static RigCaseResult HingeClose(LabResult lab)
    {
        var last = lab.LastHingeClose;
        var seated = last.Slam.Open <= 0.02f && last.Slam.Dogged;
        var torqueOk = lab.Measurements.HingeCloseTorqueNm > lab.Measurements.HingeFrictionNm * 10.0;
        var ok = seated && torqueOk;
        return new RigCaseResult(
            "hinge-close",
            "Self-closing ball-bearing hinges with the magnet released",
            ok,
            ok
                ? $"Released hinges closed the leaf in {last.TimeS:0.00} s. Measured close torque {lab.Measurements.HingeCloseTorqueNm:0.00} N·m against ball-bearing friction {lab.Measurements.HingeFrictionNm:0.000} N·m."
                : $"Hinge close incomplete: leaf open {last.Slam.Open:0.00}, dogs {last.Slam.Dogged}, time {last.TimeS:0.00} s, close torque {lab.Measurements.HingeCloseTorqueNm:0.00} N·m, friction {lab.Measurements.HingeFrictionNm:0.000} N·m.");
    }

    private static RigCaseResult Witness(LabResult lab)
    {
        var witness = LabRun.LastWitness ?? throw new InvalidOperationException("The laboratory witness is required.");
        var ok = witness.GaugesMatchReconstruction && witness.PumpCurveMatchesPlant && witness.HoldIsQuiet && witness.OverpressureMassConserved;
        return new RigCaseResult(
            "witness",
            "Independent gauge, pump-curve, hold, and mass checks",
            ok,
            witness.Detail);
    }

    private static RigCaseResult SlamShutMechanism(LabResult lab)
    {
        var first = lab.Decompression.Samples[0];
        var last = lab.LastDecompression;
        var tripped = lab.Decompression.Samples.Any(sample => sample.Slam.Tripped);
        var closed = last.Slam.Open <= 0.02f && last.Slam.Dogged;
        var ok = first.Slam.Held && tripped && closed;
        return new RigCaseResult(
            "slam-shut",
            "Slam-shut under measured aft pressure loss",
            ok,
            ok
                ? $"Aft pressure fell from {first.AftPa / 1000.0:0.00} kPa to {last.AftPa / 1000.0:0.00} kPa. The capsule, pins, plunger, and leaf followed the measured forces, and the leaf seated."
                : $"Aft {first.AftPa / 1000.0:0.00}→{last.AftPa / 1000.0:0.00} kPa, cabin {last.CabinPa / 1000.0:0.00} kPa, capsule {last.Slam.Expand:0.00}, pins {last.Slam.Pins:0.00}, plunger {last.Slam.Fire:0.00}, leaf open {last.Slam.Open:0.00}, dogs {last.Slam.Dogged}. Capsule force {lab.Measurements.CapsuleAreaM2 * (LabAir.CabinFillPa - last.AftPa):0.0} N against pin resistance {LabAir.PinFriction * lab.Measurements.SpringArmedForceN:0.0} N. Spring {lab.Measurements.SpringArmedForceN:0.0} N against leaf mass {lab.Measurements.LeafMassKg:0.0} kg.");
    }

    private static RigCaseResult Vacuum(LabResult lab)
    {
        var first = lab.Decompression.Samples[0];
        var last = lab.LastDecompression;
        var delta = (last.CabinPa - last.AftPa) / 1000.0;
        var hoop = HoopMPa((float)((LabAir.CabinFillPa - last.AftPa) / 1000.0));
        var massLeft = lab.Decompression.InitialMassKg - lab.Decompression.FinalMassKg;
        var ok = last.AftPa < first.AftPa - 20000.0 && massLeft > 1.0 && hoop < RigSpec.SteelYieldMPa;
        return new RigCaseResult(
            "vacuum",
            "Pump-down of the aft chamber",
            ok,
            $"Pump removed {massLeft:0.00} kg. Aft gauge {first.AftPa / 1000.0:0.00}→{last.AftPa / 1000.0:0.00} kPa, cabin gauge {last.CabinPa / 1000.0:0.00} kPa, ΔP {delta:0.00} kPa, shell hoop {hoop:0.00} MPa. Slam isolated the cabin: {last.Slam.Open <= 0.02f}.");
    }

    private static RigCaseResult Overpressure(LabResult lab)
    {
        var last = lab.LastOverpressure;
        var delta = (last.CabinPa - last.AftPa) / 1000.0;
        var hoop = HoopMPa((float)((last.CabinPa - LabAir.CabinFillPa) / 1000.0));
        var gasket = GasketMPa((float)delta);
        var ok = delta > 20.0 && hoop < RigSpec.SteelYieldMPa && gasket > 0f && last.BottlePa < LabAir.ChargeFillPa;
        return new RigCaseResult(
            "overpressure",
            "Charge-bottle fill of the closed cabin chamber",
            ok,
            $"Bottle fell from {LabAir.ChargeFillPa / 1000.0:0.0} kPa to {last.BottlePa / 1000.0:0.00} kPa. Cabin gauge {last.CabinPa / 1000.0:0.00} kPa, aft gauge {last.AftPa / 1000.0:0.00} kPa, ΔP {delta:0.00} kPa, hoop {hoop:0.00} MPa, gasket bearing {gasket:0.00} MPa.");
    }

    private static RigCaseResult Materials(LabResult lab)
    {
        var vacuumHoop = HoopMPa((float)((LabAir.CabinFillPa - lab.LastDecompression.AftPa) / 1000.0));
        var overHoop = HoopMPa((float)((lab.LastOverpressure.CabinPa - LabAir.CabinFillPa) / 1000.0));
        var gasket = RigSpec.GasketModulusMPa * (RigSpec.GasketSqueezeM / 0.012f);
        var ok = vacuumHoop > 0f && gasket > 0.5f;
        return new RigCaseResult(
            "materials",
            "Steel shell and elastomer gasket screening",
            ok,
            $"Steel density {RigSpec.SteelDensity:0} kg/m³, elastomer {RigSpec.ElastomerDensity:0} kg/m³. Measured pump-down hoop {vacuumHoop:0.00} MPa, measured charge hoop {overHoop:0.00} MPa. Linearised gasket squeeze {RigSpec.GasketSqueezeM * 1000f:0.0} mm gives {gasket:0.00} MPa.");
    }

    private static RigCaseResult MassBalance(LabResult lab)
    {
        var over = Math.Abs(lab.Overpressure.FinalMassKg - lab.Overpressure.InitialMassKg);
        var ok = over < 1e-6;
        return new RigCaseResult(
            "mass-balance",
            "Closed-plant mass balance",
            ok,
            ok
                ? $"Over-pressure run conserved mass to {over:G3} kg. Decompression removed {lab.Decompression.InitialMassKg - lab.Decompression.FinalMassKg:0.00} kg through the vacuum pump."
                : $"Over-pressure mass changed by {over:G4} kg.");
    }

    public static float HoopMPa(float deltaKPa)
    {
        var pressurePa = deltaKPa * 1000f;
        return pressurePa * RigSpec.InnerRadius / RigSpec.Wall / 1_000_000f;
    }

    public static float GasketMPa(float deltaKPa)
    {
        var area = RigSpec.SlamClearW * RigSpec.SlamClearH;
        var gasketArea = 2f * (RigSpec.SlamClearW + RigSpec.SlamClearH) * 0.030f;
        return deltaKPa * 1000f * area / gasketArea / 1_000_000f;
    }
}
