using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class LabRun
{
    public static LabResult? Last { get; private set; }

    public static LabWitness? LastWitness { get; private set; }

    public static LabResult Execute(CadSession session)
    {
        var measurements = LabMeasure.From(session);
        var gas = new LabGas(measurements, chargeBottle: false);
        var slam = new LabSlam(measurements);
        var decompression = Decompress(measurements, gas, slam);
        var hold = Hold(measurements, gas, slam);
        var overpressure = Overpress(measurements);
        var hingeClose = CloseHinges(measurements);
        Last = new LabResult(decompression, hold, overpressure, hingeClose);
        LastWitness = LabCheck.Inspect(Last);
        return Last;
    }

    private static LabTrace Decompress(LabMeasurements lab, LabGas gas, LabSlam slam)
    {
        var samples = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.001;
        const double sampleDt = 0.10;
        var nextSample = 0.0;
        var peak = 0.0;
        for (var t = 0.0; t <= 600.0; t += dt)
        {
            var state = slam.State(gas.Aft.PressurePa);
            gas.StepDecompression(dt, state.Open);
            slam.Step(dt, gas.Aft.PressurePa, gas.Cabin.PressurePa);
            peak = Math.Max(peak, gas.Cabin.PressurePa - gas.Aft.PressurePa);
            if (t + 1e-12 >= nextSample)
            {
                samples.Add(Capture(t, gas, slam));
                nextSample += sampleDt;
            }

            if (t > 20.0 && gas.Aft.PressurePa < 1500.0)
                break;
        }

        if (samples.Count == 0 || samples[^1].TimeS < 179.0)
            samples.Add(Capture(samples.Count == 0 ? 0.0 : samples[^1].TimeS + sampleDt, gas, slam));

        return new LabTrace("decompression", lab, samples, initial, gas.TotalMassKg, peak, 0.0);
    }

    private static LabTrace Hold(LabMeasurements lab, LabGas gas, LabSlam slam)
    {
        var samples = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.01;
        const double sampleDt = 1.0;
        var nextSample = 0.0;
        var peak = 0.0;
        for (var t = 0.0; t <= 60.0; t += dt)
        {
            var state = slam.State(gas.Aft.PressurePa);
            gas.StepHold(dt, state.Open);
            slam.Step(dt, gas.Aft.PressurePa, gas.Cabin.PressurePa);
            peak = Math.Max(peak, gas.Cabin.PressurePa - gas.Aft.PressurePa);
            if (t + 1e-12 >= nextSample)
            {
                samples.Add(Capture(t, gas, slam));
                nextSample += sampleDt;
            }
        }

        samples.Add(Capture(60.0, gas, slam));
        return new LabTrace("hold", lab, samples, initial, gas.TotalMassKg, peak, 0.0);
    }

    private static LabTrace CloseHinges(LabMeasurements lab)
    {
        var gas = new LabGas(lab, chargeBottle: false);
        var slam = new LabSlam(lab, magnetArmed: false);
        var samples = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.001;
        const double sampleDt = 0.02;
        var nextSample = 0.0;
        for (var t = 0.0; t <= 20.0; t += dt)
        {
            slam.Step(dt, gas.Aft.PressurePa, gas.Cabin.PressurePa);
            if (t + 1e-12 >= nextSample)
            {
                samples.Add(Capture(t, gas, slam));
                nextSample += sampleDt;
            }

            if (t > 0.2 && slam.State(gas.Aft.PressurePa).Dogged)
                break;
        }

        samples.Add(Capture(samples[^1].TimeS + sampleDt, gas, slam));
        return new LabTrace("hinge-close", lab, samples, initial, gas.TotalMassKg, 0.0, 0.0);
    }

    private static LabTrace Overpress(LabMeasurements lab)
    {
        var gas = new LabGas(lab, chargeBottle: true);
        var samples = new List<LabSample>();
        var initial = gas.TotalMassKg;
        const double dt = 0.0005;
        const double sampleDt = 0.02;
        var nextSample = 0.0;
        var peak = 0.0;
        for (var t = 0.0; t <= 8.0; t += dt)
        {
            gas.StepOverpressure(dt);
            peak = Math.Max(peak, gas.Cabin.PressurePa - gas.Aft.PressurePa);
            if (t + 1e-12 >= nextSample)
            {
                samples.Add(CaptureClosed(t, gas));
                nextSample += sampleDt;
            }

            if (t > 0.4 && Math.Abs(gas.Bottle.PressurePa - gas.Cabin.PressurePa) < 500.0)
                break;
        }

        samples.Add(CaptureClosed(samples[^1].TimeS + sampleDt, gas));
        return new LabTrace("overpressure", lab, samples, initial, gas.TotalMassKg, 0.0, peak);
    }

    private static LabSample Capture(double t, LabGas gas, LabSlam slam) =>
        CaptureState(t, gas, slam.State(gas.Aft.PressurePa));

    private static LabSample CaptureClosed(double t, LabGas gas) =>
        CaptureState(t, gas, new SlamShutState(0f, false, false, true, (float)(gas.Aft.PressurePa / 1000.0), 0f, 0f, 0f));

    private static LabSample CaptureState(double t, LabGas gas, SlamShutState slam)
    {
        var aftPa = gas.Aft.PressurePa;
        var cabinPa = gas.Cabin.PressurePa;
        return new LabSample(
            t,
            aftPa,
            cabinPa,
            gas.Lock.PressurePa,
            gas.Forward.PressurePa,
            gas.Bottle.PressurePa,
            gas.Aft.MassKg,
            gas.Cabin.MassKg,
            LabAir.TemperatureK,
            aftPa,
            cabinPa,
            LabAir.Pressure(gas.Aft.MassKg, gas.Aft.VolumeM3),
            LabAir.Pressure(gas.Cabin.MassKg, gas.Cabin.VolumeM3),
            slam);
    }
}
