using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class LabRun
{
    public const double OpenHatchS = 2.0;
    public const double HoldS = 5.0;
    public const double IsolatedHoldS = 5.0;
    public const double ChargeS = 20.0;
    public const double RampS = 60.0;
    public const double BreachS = 8.0;
    public const double DesignInsidePa = 202650.0;

    public static LabResult? Last { get; private set; }

    public static LabWitness? LastWitness { get; private set; }

    public static LabResult Execute(CadSession session)
    {
        var measurements = LabMeasure.From(session);
        var hinged = RunProtocol(measurements, measurements.Hinged, hinged: true, iris: false);
        var sliding = RunProtocol(measurements, measurements.Sliding, hinged: false, iris: false);
        var iris = RunProtocol(measurements, measurements.Iris, hinged: false, iris: true);
        var hingeClose = CloseHinges(measurements);
        var breach = RunBreach(measurements);
        Last = new LabResult(measurements, hinged, sliding, iris, hingeClose, breach);
        LastWitness = LabCheck.Inspect(Last);
        return Last;
    }

    private static TubeRun RunProtocol(LabMeasurements lab, TubePlant plant, bool hinged, bool iris)
    {
        var gas = new LabGas(plant);
        var slam = hinged ? new LabSlam(lab) : null;
        var irisDrive = iris ? new LabIris(lab.IrisHardware) : null;
        var slide = !hinged && !iris ? new LabSlide(lab.SlideHardware) : null;
        var protocol = new List<LabSample>();
        var decompression = new List<LabSample>();
        var hold = new List<LabSample>();
        var isolated = new List<LabSample>();
        var overpressure = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.001;
        const double sampleDt = 0.10;
        var t = 0.0;
        var nextSample = 0.0;
        var peakVacuum = 0.0;
        var peakOver = 0.0;

        void Sample(List<LabSample> phase)
        {
            if (t + 1e-12 < nextSample)
                return;
            var sample = Capture(t, gas, slam, hinged, DoorOpen(t, hinged, slam, irisDrive, slide, gas));
            protocol.Add(sample);
            if (!ReferenceEquals(phase, protocol))
                phase.Add(sample);
            nextSample += sampleDt;
        }

        void Advance(List<LabSample> phase, bool pump, double? setpoint, bool bottle, bool charge = false)
        {
            var open = DoorOpen(t, hinged, slam, irisDrive, slide, gas);
            gas.Step(dt, open, pump, setpoint, bottle, charge);
            slam?.Step(dt, gas.Fault.PressurePa, gas.Protected.PressurePa);
            irisDrive?.Step(dt, gas.Fault.PressurePa, gas.Protected.PressurePa);
            slide?.Step(dt, gas.Fault.PressurePa, gas.Protected.PressurePa);
            t += dt;
            Sample(phase);
        }

        while (t < OpenHatchS)
            Advance(protocol, pump: false, setpoint: null, bottle: false);

        irisDrive?.CommandClose();
        slide?.CommandClose();
        var vacuumMass0 = gas.TotalMassKg;
        var vacuumLimit = t + 1200.0;
        while (t < vacuumLimit)
        {
            Advance(decompression, pump: true, setpoint: LabAir.CabinFillPa, bottle: false);
            peakVacuum = Math.Max(peakVacuum, gas.Protected.PressurePa - gas.Fault.PressurePa);
            if (t > OpenHatchS + 20.0 && gas.Fault.PressurePa < 1500.0)
                break;
        }

        var vacuumMass1 = gas.TotalMassKg;
        var holdEnd = t + HoldS;
        while (t < holdEnd)
        {
            Advance(hold, pump: true, setpoint: LabAir.CabinFillPa, bottle: false);
            peakVacuum = Math.Max(peakVacuum, gas.Protected.PressurePa - gas.Fault.PressurePa);
        }

        var holdMass = gas.TotalMassKg;
        var isolatedMass0 = gas.TotalMassKg;
        var isolatedEnd = t + IsolatedHoldS;
        while (t < isolatedEnd)
        {
            Advance(isolated, pump: true, setpoint: null, bottle: false);
            peakVacuum = Math.Max(peakVacuum, gas.Protected.PressurePa - gas.Fault.PressurePa);
        }

        var isolatedMass1 = gas.TotalMassKg;

        var chargeLimit = t + ChargeS;
        while (t < chargeLimit && gas.Bottle.PressurePa < LabAir.ChargeFillPa - 5000.0)
        {
            Advance(protocol, pump: true, setpoint: LabAir.CabinFillPa, bottle: false, charge: true);
            peakVacuum = Math.Max(peakVacuum, gas.Protected.PressurePa - gas.Fault.PressurePa);
        }

        var rampMass0 = gas.TotalMassKg;
        var rampStart = t;
        var rampLimit = t + RampS + 30.0;
        while (t < rampLimit)
        {
            var u = Math.Clamp((t - rampStart) / RampS, 0.0, 1.0);
            var setpoint = LabAir.CabinFillPa + (DesignInsidePa - LabAir.CabinFillPa) * u;
            Advance(overpressure, pump: true, setpoint: setpoint, bottle: true);
            peakOver = Math.Max(peakOver, gas.Protected.PressurePa - gas.Fault.PressurePa);
            if (t > rampStart + RampS && gas.Protected.PressurePa >= DesignInsidePa - 500.0)
                break;
        }

        if (protocol.Count == 0)
            protocol.Add(Capture(0.0, gas, slam, hinged, DoorOpen(0.0, hinged, slam, irisDrive, slide, gas)));
        if (decompression.Count == 0)
            decompression.Add(protocol[^1]);
        if (hold.Count == 0)
            hold.Add(decompression[^1]);
        if (isolated.Count == 0)
            isolated.Add(hold[^1]);
        if (overpressure.Count == 0)
            overpressure.Add(isolated[^1]);

        return new TubeRun(
            plant.Id,
            plant,
            new LabTrace(plant.Id + "-protocol", lab, protocol, initial, gas.TotalMassKg, peakVacuum, peakOver),
            new LabTrace(plant.Id + "-decompression", lab, decompression, vacuumMass0, vacuumMass1, peakVacuum, 0.0),
            new LabTrace(plant.Id + "-hold", lab, hold, vacuumMass1, holdMass, peakVacuum, 0.0),
            new LabTrace(plant.Id + "-isolated-hold", lab, isolated, isolatedMass0, isolatedMass1, peakVacuum, 0.0),
            new LabTrace(plant.Id + "-overpressure", lab, overpressure, rampMass0, gas.TotalMassKg, 0.0, peakOver));
    }

    private static double DoorOpen(double t, bool hinged, LabSlam? slam, LabIris? irisDrive, LabSlide? slide, LabGas gas)
    {
        if (t < OpenHatchS)
            return 1.0;
        if (hinged)
            return slam!.State(gas.Fault.PressurePa).Open;
        if (irisDrive is not null)
            return irisDrive.State(gas.Fault.PressurePa, gas.Protected.PressurePa).Open;
        return slide!.State(gas.Fault.PressurePa, gas.Protected.PressurePa).Open;
    }

    private static LabTrace RunBreach(LabMeasurements lab)
    {
        var gas = new LabGas(lab.Hinged);
        var slam = new LabSlam(lab);
        var samples = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.001;
        const double sampleDt = 0.02;
        var t = 0.0;
        var nextSample = 0.0;
        var peak = 0.0;
        while (t < OpenHatchS + BreachS)
        {
            var open = t < OpenHatchS ? 1.0 : slam.State(gas.Fault.PressurePa).Open;
            var breach = t < OpenHatchS ? 0.0 : lab.Hinged.OpeningAreaM2;
            gas.Step(dt, open, pumpOutside: false, insideSetpointPa: LabAir.CabinFillPa, feedFromBottle: false, breachAreaM2: breach);
            slam.Step(dt, gas.Fault.PressurePa, gas.Protected.PressurePa);
            t += dt;
            peak = Math.Max(peak, gas.Protected.PressurePa - gas.Fault.PressurePa);
            if (t + 1e-12 >= nextSample)
            {
                samples.Add(Capture(t, gas, slam, hinged: true, t < OpenHatchS ? 1.0 : slam.State(gas.Fault.PressurePa).Open));
                nextSample += sampleDt;
            }

            if (t > OpenHatchS + 0.2 && slam.State(gas.Fault.PressurePa).Dogged)
            {
                samples.Add(Capture(t, gas, slam, hinged: true, slam.State(gas.Fault.PressurePa).Open));
                break;
            }
        }

        if (samples.Count == 0)
            samples.Add(Capture(t, gas, slam, hinged: true, slam.State(gas.Fault.PressurePa).Open));
        return new LabTrace("slam-breach", lab, samples, initial, gas.TotalMassKg, peak, 0.0);
    }

    private static LabTrace CloseHinges(LabMeasurements lab)
    {
        var gas = new LabGas(lab.Hinged);
        var slam = new LabSlam(lab, magnetArmed: false);
        var samples = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.001;
        const double sampleDt = 0.02;
        var nextSample = 0.0;
        for (var t = 0.0; t <= 20.0; t += dt)
        {
            slam.Step(dt, gas.Fault.PressurePa, gas.Protected.PressurePa);
            if (t + 1e-12 >= nextSample)
            {
                samples.Add(Capture(t, gas, slam, hinged: true, slam.State(gas.Fault.PressurePa).Open));
                nextSample += sampleDt;
            }

            if (t > 0.2 && slam.State(gas.Fault.PressurePa).Dogged)
                break;
        }

        samples.Add(Capture(samples[^1].TimeS + sampleDt, gas, slam, hinged: true, slam.State(gas.Fault.PressurePa).Open));
        return new LabTrace("hinge-close", lab, samples, initial, gas.TotalMassKg, 0.0, 0.0);
    }

    private static LabSample Capture(double t, LabGas gas, LabSlam? slam, bool hinged, double doorOpen)
    {
        var state = hinged && slam is not null
            ? slam.State(gas.Fault.PressurePa)
            : new SlamShutState((float)doorOpen, false, false, doorOpen < 0.05, (float)(gas.Fault.PressurePa / 1000.0), 0f, 0f, 0f);
        var aftPa = gas.Fault.PressurePa;
        var cabinPa = gas.Protected.PressurePa;
        return new LabSample(
            t,
            aftPa,
            cabinPa,
            cabinPa,
            cabinPa,
            gas.Bottle.PressurePa,
            gas.Fault.MassKg,
            gas.Protected.MassKg,
            LabAir.TemperatureK,
            aftPa,
            cabinPa,
            LabAir.Pressure(gas.Fault.MassKg, gas.Fault.VolumeM3),
            LabAir.Pressure(gas.Protected.MassKg, gas.Protected.VolumeM3),
            state,
            doorOpen,
            gas.LastLeakKgS,
            gas.LastOpeningKgS,
            gas.LastMakeupKgS);
    }
}
