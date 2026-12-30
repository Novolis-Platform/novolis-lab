using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class LabRun
{
    public static LabResult? Last { get; private set; }

    public static LabResult Execute(CadSession session)
    {
        var measurements = LabMeasure.From(session);
        Last = new LabResult(
            Decompress(measurements),
            Overpress(measurements));
        return Last;
    }

    private static LabTrace Decompress(LabMeasurements lab)
    {
        var gas = new LabGas(lab, chargeBottle: false);
        var slam = new LabSlam(lab);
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

    private static LabTrace Overpress(LabMeasurements lab)
    {
        var gas = new LabGas(lab, chargeBottle: true);
        var slam = new LabSlam(lab);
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
                samples.Add(new LabSample(
                    t,
                    gas.Aft.PressurePa,
                    gas.Cabin.PressurePa,
                    gas.Lock.PressurePa,
                    gas.Forward.PressurePa,
                    gas.Bottle.PressurePa,
                    ClosedState(gas.Aft.PressurePa)));
                nextSample += sampleDt;
            }

            if (t > 0.4 && Math.Abs(gas.Bottle.PressurePa - gas.Cabin.PressurePa) < 500.0)
                break;
        }

        samples.Add(new LabSample(
            samples[^1].TimeS + sampleDt,
            gas.Aft.PressurePa,
            gas.Cabin.PressurePa,
            gas.Lock.PressurePa,
            gas.Forward.PressurePa,
            gas.Bottle.PressurePa,
            ClosedState(gas.Aft.PressurePa)));

        return new LabTrace("overpressure", lab, samples, initial, gas.TotalMassKg, 0.0, peak);
    }

    private static LabSample Capture(double t, LabGas gas, LabSlam slam) =>
        new(
            t,
            gas.Aft.PressurePa,
            gas.Cabin.PressurePa,
            gas.Lock.PressurePa,
            gas.Forward.PressurePa,
            gas.Bottle.PressurePa,
            slam.State(gas.Aft.PressurePa));

    private static SlamShutState ClosedState(double aftPa) =>
        new(0f, false, false, true, (float)(aftPa / 1000.0), 0f, 0f, 0f);
}
