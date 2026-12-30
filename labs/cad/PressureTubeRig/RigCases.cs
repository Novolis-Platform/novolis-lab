namespace PressureTubeRig;

internal static class RigCases
{
    public static IReadOnlyList<RigCaseResult> Run(LabResult lab)
    {
        return
        [
            SlamShutMechanism(lab),
            HingeClose(lab),
            SlamBreach(lab),
            Vacuum(lab.Hinged),
            Vacuum(lab.Sliding),
            Vacuum(lab.Iris),
            Isolation(lab.Sliding),
            Isolation(lab.Iris),
            Overpressure(lab.Hinged),
            Overpressure(lab.Sliding),
            Overpressure(lab.Iris),
            SlideDrive(lab),
            IrisDrive(lab),
            IrisLoad(lab),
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
                ? $"Released hinges closed the leaf in {last.TimeS:0.00} s. Measured close torque {lab.Measurements.HingeCloseTorqueNm:0.00} N·m against ball-bearing friction {lab.Measurements.HingeFrictionNm:0.000} N·m. Seated gasket crush is {lab.Measurements.GasketCrushNm:0.00} N·m and opposes the last squeeze."
                : $"Hinge close incomplete: leaf open {last.Slam.Open:0.00}, dogs {last.Slam.Dogged}, time {last.TimeS:0.00} s, close torque {lab.Measurements.HingeCloseTorqueNm:0.00} N·m, friction {lab.Measurements.HingeFrictionNm:0.000} N·m, seated gasket crush {lab.Measurements.GasketCrushNm:0.00} N·m.");
    }

    private static RigCaseResult Witness()
    {
        var witness = LabRun.LastWitness ?? throw new InvalidOperationException("The laboratory witness is required.");
        var ok = witness.GaugesMatchReconstruction && witness.PumpCurveMatchesPlant && witness.HoldIsQuiet && witness.OverpressureMassConserved;
        return new RigCaseResult(
            "witness",
            "Gauge reconstruction, pump-curve, regulated hold, and ramp checks",
            ok,
            witness.Detail);
    }

    private static RigCaseResult SlamShutMechanism(LabResult lab)
    {
        var first = lab.Hinged.Decompression.Samples[0];
        var last = lab.Hinged.LastDecompression;
        var trip = lab.Hinged.Decompression.Samples.FirstOrDefault(sample => sample.Slam.Tripped);
        var dog = lab.Hinged.Decompression.Samples.FirstOrDefault(sample => sample.Slam.Dogged);
        var closed = last.Slam.Open <= 0.02f && last.Slam.Dogged;
        var ok = first.Slam.Held && trip is not null && closed;
        return new RigCaseResult(
            "slam-shut",
            "Slam-shut under slow fault-chamber pump-down",
            ok,
            ok
                ? $"Slow pump-down. Trip at {trip!.TimeS:0.00} s with outside {trip.AftPa / 1000.0:0.00} kPa and inside {trip.CabinPa / 1000.0:0.00} kPa. Dogs at {dog?.TimeS:0.00} s. Both chambers fall together until the leaf seats. This is not a sudden-breach closure. Fault {first.AftPa / 1000.0:0.00}→{last.AftPa / 1000.0:0.00} kPa."
                : $"Fault {first.AftPa / 1000.0:0.00}→{last.AftPa / 1000.0:0.00} kPa, protected {last.CabinPa / 1000.0:0.00} kPa, capsule {last.Slam.Expand:0.00}, pins {last.Slam.Pins:0.00}, plunger {last.Slam.Fire:0.00}, leaf open {last.Slam.Open:0.00}, dogs {last.Slam.Dogged}. Capsule force {lab.Measurements.CapsuleAreaM2 * (LabAir.CabinFillPa - last.AftPa):0.0} N against sear release {lab.Measurements.SearReleaseN:0.00} N. Nut {lab.Measurements.NutAdvantage:0.00}:1, trigger {lab.Measurements.TriggerAdvantage:0.00}:1. Spring {lab.Measurements.SpringArmedForceN:0.0} N against leaf mass {lab.Measurements.LeafMassKg:0.0} kg.");
    }

    private static RigCaseResult SlamBreach(LabResult lab)
    {
        var last = lab.LastBreach;
        var trip = lab.Breach.Samples.FirstOrDefault(sample => sample.Slam.Tripped);
        var dogs = lab.Breach.Samples.FirstOrDefault(sample => sample.Slam.Dogged);
        var ok = last.Slam.Dogged && last.DoorOpen <= 0.02 && last.CabinPa > 80_000.0;
        return new RigCaseResult(
            "slam-breach",
            "Slam-shut sudden outside breach",
            ok,
            $"After the open hatch, the fault chamber was opened to a 200 Pa sink through the slam opening. Trip {(trip is null ? "none" : trip.TimeS.ToString("0.00") + " s")}, dogs {(dogs is null ? "none" : dogs.TimeS.ToString("0.00") + " s")}. End outside {last.AftPa / 1000.0:0.00} kPa, inside {last.CabinPa / 1000.0:0.00} kPa, door open {last.DoorOpen:0.00}. Cabin regulator stayed on. This is the sudden-breach case, not the slow pump-down.",
            ok ? "pass" : "fail");
    }

    private static RigCaseResult Vacuum(TubeRun tube)
    {
        var first = tube.Decompression.Samples[0];
        var last = tube.LastDecompression;
        var delta = (last.CabinPa - last.AftPa) / 1000.0;
        var hoop = HoopMPa((float)((last.CabinPa - last.AftPa) / 1000.0));
        var massLeft = tube.Decompression.InitialMassKg - tube.Decompression.FinalMassKg;
        var closed = last.DoorOpen <= 0.02;
        var insideHeld = closed && Math.Abs(last.CabinPa - LabAir.CabinFillPa) < 3000.0;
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
                ? $"Regulated hold. Inside {last.CabinPa / 1000.0:0.00} kPa against outside {last.AftPa / 1000.0:0.00} kPa. Regulator makeup {last.MakeupKgS:0.000000} kg/s. Stable pressure includes makeup."
                : $"{tube.Id} inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa, door open {last.DoorOpen:0.00}.",
            ok ? "measured" : "fail");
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
            $"Inside rose from {tube.Overpressure.Samples[0].CabinPa / 1000.0:0.00} kPa to {last.CabinPa / 1000.0:0.00} kPa. Outside {last.AftPa / 1000.0:0.00} kPa, measured ΔP {delta:0.00} kPa. Shell hoop {hoop:0.00} MPa. Gasket bearing {gasket:0.00} MPa uses an assumed land of 8% of the opening area. Bottle {LabAir.ChargeFillPa / 1000.0:0.0}→{last.BottlePa / 1000.0:0.00} kPa. Door open {last.DoorOpen:0.00}.");
    }

    private static RigCaseResult SlideDrive(LabResult lab)
    {
        var last = lab.Sliding.LastDecompression;
        var hardware = lab.Measurements.SlideHardware;
        var seated = lab.Sliding.Decompression.Samples.FirstOrDefault(sample => sample.DoorOpen <= 0.02);
        var closed = last.DoorOpen <= 0.02 && hardware.DogContact && hardware.SteelSeatContact && hardware.KeeperContact;
        var seatText = seated is null
            ? "The leaves did not seat."
            : $"The leaves seated at {seated.TimeS:0.00} s with inside {seated.CabinPa / 1000.0:0.00} kPa and outside {seated.AftPa / 1000.0:0.00} kPa.";
        return new RigCaseResult(
            "slide-drive",
            "Double-sliding motor close, seat, and dog while outside pump-down starts",
            closed,
            closed
                ? $"Sliding motors closed, seated, and dogged the leaves. {seatText} Door open {last.DoorOpen:0.00}. Motor force {SlideHardware.MotorForceN(hardware):0.0} N."
                : $"{seatText} Sliding door open {last.DoorOpen:0.00} after pump-down. Inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa. Motor force {SlideHardware.MotorForceN(hardware):0.0} N. Guide contact {hardware.GuideContact}, steel seat {hardware.SteelSeatContact}, keeper {hardware.KeeperContact}, dog contact {hardware.DogContact}.",
            closed ? "measured" : "fail");
    }

    private static RigCaseResult IrisDrive(LabResult lab)
    {
        var last = lab.Iris.LastDecompression;
        var hardware = lab.Measurements.IrisHardware;
        var motor = IrisHardware.MotorTorqueNm(hardware);
        var seated = lab.Iris.Decompression.Samples.FirstOrDefault(sample => sample.DoorOpen <= 0.02);
        var closed = last.DoorOpen <= 0.02 && hardware.LockContact;
        var seatText = seated is null
            ? "The leaves did not seat."
            : $"The leaves seated at {seated.TimeS:0.00} s with inside {seated.CabinPa / 1000.0:0.00} kPa and outside {seated.AftPa / 1000.0:0.00} kPa.";
        return new RigCaseResult(
            "iris-drive",
            "Iris motor close and lock while outside pump-down starts",
            closed,
            closed
                ? $"Iris motors closed and locked the leaves. {seatText} Door open {last.DoorOpen:0.00}. Motor torque {motor:0.00} N·m from each leaf rotor. That close is near-equal-pressure operation."
                : $"{seatText} Iris door open {last.DoorOpen:0.00} after pump-down. Inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa. Motor torque {motor:0.00} N·m. Lock contact {hardware.LockContact}. Close is commanded at the same time as the outside pump, so differential pressure can rise before the leaves seat.",
            closed ? "measured" : "fail");
    }

    private static RigCaseResult IrisLoad(LabResult lab)
    {
        var hardware = lab.Measurements.IrisHardware;
        var ok = hardware.IndependentSupport;
        return new RigCaseResult(
            "iris-load-path",
            "Iris steel load path through spindles, bushings, seats, and locks",
            ok,
            $"Spindle contact {hardware.SpindleContact} at worst {hardware.WorstSpindleGapM * 1000f:0.000} mm. Bushing path {hardware.WorstBushingGapM * 1000f:0.000} mm. Seat gap {hardware.WorstSeatGapM * 1000f:0.000} mm. Seat-to-frame {hardware.WorstSeatFrameGapM * 1000f:0.000} mm. Lock contact {hardware.LockContact} at shoe path {hardware.WorstShoeGapM * 1000f:0.000} mm. Neighbour gap {hardware.WorstNeighborGapM * 1000f:0.000} mm. Independent leaf support {hardware.IndependentSupport}. Housing gasket contact {hardware.HousingContact}.",
            ok ? "measured" : "fail");
    }

    private static RigCaseResult Leak(TubeRun tube)
    {
        var seconds = Math.Max(1e-6, tube.LastIsolatedHold.TimeS - tube.IsolatedHold.Samples[0].TimeS);
        var decay = (tube.IsolatedHold.Samples[0].CabinPa - tube.LastIsolatedHold.CabinPa) / seconds;
        var closed = tube.LastIsolatedHold.DoorOpen <= 0.02;
        var plant = tube.Plant;
        return new RigCaseResult(
            tube.Id + "-leak",
            tube.Id + " geometric leak and isolated hold",
            closed,
            closed
                ? $"Traced mesh path max gap {plant.LeakGapM * 1e6:0.000} µm, open gap after {RigSpec.GasketSqueezeM * 1000.0:0.00} mm squeeze {plant.OpenGapM * 1e6:0.000} µm, path {plant.LeakPerimeterM:0.000} m, geometric area {plant.LeakAreaM2 * 1e6:0.000} mm². Area is the integral of open gap along the sampled CAD seal path. Regulated makeup {tube.LastHold.MakeupKgS:0.000000} kg/s. Isolated leak {tube.LastIsolatedHold.LeakKgS:0.000000} kg/s. Isolated decay {decay:0.000} Pa/s. Acceptance is not determined."
                : $"The {tube.Id} door stayed open, so the isolated hold is not a closed-door leak test. Door open {tube.LastIsolatedHold.DoorOpen:0.00}.",
            closed ? "measured" : "fail");
    }

    private static RigCaseResult Strength(TubeRun tube)
    {
        var vacuumHoop = HoopMPa((float)((tube.LastHold.CabinPa - tube.LastHold.AftPa) / 1000.0));
        var overHoop = HoopMPa((float)((tube.LastOverpressure.CabinPa - tube.LastOverpressure.AftPa) / 1000.0));
        var ok = vacuumHoop < RigSpec.SteelYieldMPa && overHoop < RigSpec.SteelYieldMPa;
        return new RigCaseResult(
            tube.Id + "-strength",
            tube.Id + " tube-shell hoop at measured pressures",
            ok,
            $"Tube-shell hoop only. Pump-down {vacuumHoop:0.00} MPa, charge {overHoop:0.00} MPa, yield {RigSpec.SteelYieldMPa:0} MPa. This is not the hatch retention path.");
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
