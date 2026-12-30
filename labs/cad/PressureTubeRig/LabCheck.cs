namespace PressureTubeRig;

internal static class LabCheck
{
    public static LabWitness Inspect(LabResult lab)
    {
        var gaugeError = 0.0;
        foreach (var sample in lab.Decompression.Samples.Concat(lab.Hold.Samples).Concat(lab.Overpressure.Samples))
        {
            gaugeError = Math.Max(gaugeError, Math.Abs(sample.AftGaugePa - sample.AftReconstructedPa));
            gaugeError = Math.Max(gaugeError, Math.Abs(sample.CabinGaugePa - sample.CabinReconstructedPa));
        }

        var connected = lab.Measurements.AftVolumeM3 + lab.Measurements.CabinVolumeM3;
        var speed = lab.Measurements.PumpDisplacementM3 * LabAir.PumpRevPerS;
        var predictedTau = connected / Math.Max(speed, 1e-9);
        var first = lab.Decompression.Samples[0];
        var half = first.AftPa / Math.E;
        var halfSample = lab.Decompression.Samples.FirstOrDefault(sample => sample.AftPa <= half)
                         ?? lab.LastDecompression;
        var measuredTau = halfSample.TimeS;
        var holdSeconds = Math.Max(1e-6, lab.LastHold.TimeS - lab.Hold.Samples[0].TimeS);
        var holdLeak = (lab.LastHold.AftPa - lab.Hold.Samples[0].AftPa) / holdSeconds;
        var massError = Math.Abs(lab.Overpressure.FinalMassKg - lab.Overpressure.InitialMassKg);
        var gaugesOk = gaugeError < 1.0;
        var curveOk = measuredTau > 0.4 * predictedTau && measuredTau < 2.5 * predictedTau;
        var holdOk = Math.Abs(holdLeak) < 50.0;
        var massOk = massError < 1e-6;
        var detail =
            $"Gauge reconstruction error {gaugeError:0.000} Pa. Pump-down time to P/e is {measuredTau:0.0} s against plant τ {predictedTau:0.0} s from measured volume {connected:0.000} m³ and speed {speed:0.000} m³/s. Hold leak {holdLeak:0.00} Pa/s over {holdSeconds:0} s. Over-pressure mass error {massError:G3} kg.";
        return new LabWitness(gaugesOk, curveOk, holdOk, massOk, gaugeError, measuredTau, predictedTau, holdLeak, detail);
    }
}
