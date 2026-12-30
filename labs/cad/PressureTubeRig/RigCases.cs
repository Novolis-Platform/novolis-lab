namespace PressureTubeRig;

internal static class RigCases
{
    public static IReadOnlyList<RigCaseResult> Run(LabResult lab)
    {
        return
        [
            SlamShutMechanism(lab),
            HingeClose(lab),
            Vacuum(lab.Hinged),
            Vacuum(lab.Sliding),
            Vacuum(lab.Iris),
            Isolation(lab.Sliding),
            Isolation(lab.Iris),
            Overpressure(lab.Hinged),
            Overpressure(lab.Sliding),
            Overpressure(lab.Iris),
            Leak(lab.Hinged),
            Leak(lab.Sliding),
            Leak(lab.Iris),
            Strength(lab.Hinged),
            Strength(lab.Sliding),
            Strength(lab.Iris),
            MassBalance(lab),
            Witness(),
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

    private static RigCaseResult Witness()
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
        var first = lab.Hinged.Decompression.Samples[0];
        var last = lab.Hinged.LastDecompression;
        var tripped = lab.Hinged.Decompression.Samples.Any(sample => sample.Slam.Tripped);
        var closed = last.Slam.Open <= 0.02f && last.Slam.Dogged;
        var ok = first.Slam.Held && tripped && closed;
        return new RigCaseResult(
            "slam-shut",
            "Slam-shut under measured fault-chamber pressure loss",
            ok,
            ok
                ? $"Fault pressure fell from {first.AftPa / 1000.0:0.00} kPa to {last.AftPa / 1000.0:0.00} kPa. The capsule, sear, plunger, and leaf followed the measured forces, and the leaf seated."
                : $"Fault {first.AftPa / 1000.0:0.00}→{last.AftPa / 1000.0:0.00} kPa, protected {last.CabinPa / 1000.0:0.00} kPa, capsule {last.Slam.Expand:0.00}, pins {last.Slam.Pins:0.00}, plunger {last.Slam.Fire:0.00}, leaf open {last.Slam.Open:0.00}, dogs {last.Slam.Dogged}. Capsule force {lab.Measurements.CapsuleAreaM2 * (LabAir.CabinFillPa - last.AftPa):0.0} N against sear release {lab.Measurements.SearReleaseN:0.00} N. Nut {lab.Measurements.NutAdvantage:0.00}:1, trigger {lab.Measurements.TriggerAdvantage:0.00}:1. Spring {lab.Measurements.SpringArmedForceN:0.0} N against leaf mass {lab.Measurements.LeafMassKg:0.0} kg.");
    }

    private static RigCaseResult Vacuum(TubeRun tube)
    {
        var first = tube.Decompression.Samples[0];
        var last = tube.LastDecompression;
        var delta = (last.CabinPa - last.AftPa) / 1000.0;
        var hoop = HoopMPa((float)((last.CabinPa - last.AftPa) / 1000.0));
        var massLeft = tube.Decompression.InitialMassKg - tube.Decompression.FinalMassKg;
        var closed = last.DoorOpen <= 0.02;
        var insideHeld = !closed || Math.Abs(last.CabinPa - LabAir.CabinFillPa) < 3000.0;
        var ok = last.AftPa < first.AftPa - 20000.0 && massLeft > 1.0 && hoop < RigSpec.SteelYieldMPa && insideHeld;
        return new RigCaseResult(
            tube.Id + "-vacuum",
            tube.Id + " outside vacuum with inside held at 1 atm",
            ok,
            $"Pump removed {massLeft:0.00} kg from the {tube.Plant.FaultVolumeM3:0.000} m³ outside chamber. Outside gauge {first.AftPa / 1000.0:0.00}→{last.AftPa / 1000.0:0.00} kPa, inside gauge {last.CabinPa / 1000.0:0.00} kPa, ΔP {delta:0.00} kPa, shell hoop {hoop:0.00} MPa.");
    }

    private static RigCaseResult Isolation(TubeRun tube)
    {
        var last = tube.LastHold;
        var ok = last.DoorOpen <= 0.02 && last.CabinPa > 90000.0 && last.CabinPa - last.AftPa > 50000.0;
        return new RigCaseResult(
            tube.Id + "-isolation",
            tube.Id + " closed-door isolation",
            ok,
            ok
                ? $"Closed {tube.Id} door held inside {last.CabinPa / 1000.0:0.00} kPa against outside {last.AftPa / 1000.0:0.00} kPa."
                : $"{tube.Id} inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa, door open {last.DoorOpen:0.00}.");
    }

    private static RigCaseResult Overpressure(TubeRun tube)
    {
        var last = tube.LastOverpressure;
        var delta = (last.CabinPa - last.AftPa) / 1000.0;
        var hoop = HoopMPa((float)((last.CabinPa - last.AftPa) / 1000.0));
        var gasket = GasketMPa((float)delta, tube.Plant.OpeningAreaM2);
        var closed = last.DoorOpen <= 0.02;
        var ok = closed
                 && last.CabinPa > LabAir.DesignFillPa - 4000.0
                 && last.AftPa < 5000.0
                 && hoop < RigSpec.SteelYieldMPa
                 && gasket > 0f
                 && last.BottlePa < LabAir.ChargeFillPa;
        return new RigCaseResult(
            tube.Id + "-overpressure",
            tube.Id + " slow inside ramp to 2 atm with vacuum outside",
            ok,
            $"Inside rose from {tube.Overpressure.Samples[0].CabinPa / 1000.0:0.00} kPa to {last.CabinPa / 1000.0:0.00} kPa. Outside {last.AftPa / 1000.0:0.00} kPa, ΔP {delta:0.00} kPa, hoop {hoop:0.00} MPa, gasket bearing {gasket:0.00} MPa. Bottle {LabAir.ChargeFillPa / 1000.0:0.0}→{last.BottlePa / 1000.0:0.00} kPa. Door open {last.DoorOpen:0.00}.");
    }

    private static RigCaseResult Leak(TubeRun tube)
    {
        var holdSeconds = Math.Max(1e-6, tube.LastHold.TimeS - tube.Hold.Samples[0].TimeS);
        var leak = (tube.Hold.Samples[0].CabinPa - tube.LastHold.CabinPa) / holdSeconds;
        var closed = tube.LastHold.DoorOpen <= 0.02;
        var ok = closed && tube.Plant.LeakAreaM2 > 0.0 && Math.Abs(leak) < 50.0 && tube.LastHold.CabinPa > 90000.0;
        return new RigCaseResult(
            tube.Id + "-leak",
            tube.Id + " measured leak protection",
            ok,
            closed
                ? $"Leak gap {tube.Plant.LeakGapM * 1000.0:0.000} mm, leak area {tube.Plant.LeakAreaM2 * 1e6:0.00} mm². Hold leak flow {tube.LastHold.LeakKgS:0.000000} kg/s. Inside hold {tube.LastHold.CabinPa / 1000.0:0.00} kPa, drift {leak:0.00} Pa/s."
                : $"The {tube.Id} door stayed open, so the hold is not a closed-door leak test. Door open {tube.LastHold.DoorOpen:0.00}.");
    }

    private static RigCaseResult Strength(TubeRun tube)
    {
        var vacuumHoop = HoopMPa((float)((tube.LastHold.CabinPa - tube.LastHold.AftPa) / 1000.0));
        var overHoop = HoopMPa((float)((tube.LastOverpressure.CabinPa - tube.LastOverpressure.AftPa) / 1000.0));
        var ok = vacuumHoop < RigSpec.SteelYieldMPa && overHoop < RigSpec.SteelYieldMPa;
        return new RigCaseResult(
            tube.Id + "-strength",
            tube.Id + " shell strength at measured pressures",
            ok,
            $"Pump-down hoop {vacuumHoop:0.00} MPa, charge hoop {overHoop:0.00} MPa, yield {RigSpec.SteelYieldMPa:0} MPa.");
    }

    private static RigCaseResult MassBalance(LabResult lab)
    {
        var slidingGain = lab.Sliding.LastOverpressure.CabinMassKg - lab.Sliding.Overpressure.Samples[0].CabinMassKg;
        var irisGain = lab.Iris.LastOverpressure.CabinMassKg - lab.Iris.Overpressure.Samples[0].CabinMassKg;
        var closedOk = lab.Sliding.LastOverpressure.CabinPa > LabAir.DesignFillPa - 4000.0
                       && lab.Iris.LastOverpressure.CabinPa > LabAir.DesignFillPa - 4000.0;
        var ok = closedOk && slidingGain > 20.0 && irisGain > 20.0;
        return new RigCaseResult(
            "mass-balance",
            "Inside ramp mass from the charged bottle",
            ok,
            $"Sliding inside mass change {slidingGain:0.00} kg. Iris inside mass change {irisGain:0.00} kg. Hinged inside mass change {lab.Hinged.LastOverpressure.CabinMassKg - lab.Hinged.Overpressure.Samples[0].CabinMassKg:0.00} kg.");
    }

    public static float HoopMPa(float deltaKPa)
    {
        var pressurePa = deltaKPa * 1000f;
        return pressurePa * RigSpec.InnerRadius / RigSpec.Wall / 1_000_000f;
    }

    public static float GasketMPa(float deltaKPa, double openingAreaM2)
    {
        var gasketArea = Math.Max(0.01, openingAreaM2 * 0.08);
        return (float)(deltaKPa * 1000.0 * openingAreaM2 / gasketArea / 1_000_000.0);
    }
}
