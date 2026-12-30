namespace PressureTubeRig;

internal static class LabCheck
{
    public static LabWitness Inspect(LabResult lab)
    {
        var parts = lab.Tubes.Select(InspectTube).ToArray();
        var gaugesOk = parts.All(part => part.GaugesMatchReconstruction);
        var curveOk = parts.All(part => part.PumpCurveMatchesPlant);
        var holdOk = parts.All(part => part.HoldIsQuiet);
        var massOk = parts.All(part => part.OverpressureMassConserved);
        var gaugeError = parts.Max(part => part.GaugeErrorPa);
        var measuredTau = parts.Average(part => part.MeasuredTauS);
        var predictedTau = parts.Average(part => part.PredictedTauS);
        var holdLeak = parts.Max(part => Math.Abs(part.HoldLeakPaPerS));
        var detail = string.Join(" ", parts.Select(part => part.Detail));
        return new LabWitness(gaugesOk, curveOk, holdOk, massOk, gaugeError, measuredTau, predictedTau, holdLeak, detail);
    }

    private static LabWitness InspectTube(TubeRun tube)
    {
        var gaugeError = 0.0;
        foreach (var sample in tube.Protocol.Samples)
        {
            gaugeError = Math.Max(gaugeError, Math.Abs(sample.AftGaugePa - sample.AftReconstructedPa));
            gaugeError = Math.Max(gaugeError, Math.Abs(sample.CabinGaugePa - sample.CabinReconstructedPa));
        }

        var closed = tube.LastHold.DoorOpen < 0.05;
        var connected = closed ? tube.Plant.FaultVolumeM3 : tube.Plant.FaultVolumeM3 + tube.Plant.ProtectedVolumeM3;
        var speed = tube.Plant.PumpDisplacementM3 * LabAir.PumpRevPerS;
        var predictedTau = connected / Math.Max(speed, 1e-9);
        var first = tube.Decompression.Samples[0];
        var half = first.AftPa / Math.E;
        var halfSample = tube.Decompression.Samples.FirstOrDefault(sample => sample.AftPa <= half)
                         ?? tube.LastDecompression;
        var measuredTau = halfSample.TimeS - first.TimeS;
        var holdSeconds = Math.Max(1e-6, tube.LastHold.TimeS - tube.Hold.Samples[0].TimeS);
        var isolatedSeconds = Math.Max(1e-6, tube.LastIsolatedHold.TimeS - tube.IsolatedHold.Samples[0].TimeS);
        var holdLeak = closed
            ? (tube.IsolatedHold.Samples[0].CabinPa - tube.LastIsolatedHold.CabinPa) / isolatedSeconds
            : (tube.LastHold.CabinPa - tube.LastHold.AftPa) / holdSeconds;
        var massError = Math.Abs(tube.LastOverpressure.CabinPa - (closed ? LabAir.DesignFillPa : tube.LastOverpressure.AftPa));
        var gaugesOk = gaugeError < 1.0;
        var curveOk = measuredTau > 0.4 * predictedTau && measuredTau < 2.5 * predictedTau;
        var holdOk = closed
            ? Math.Abs(tube.LastHold.CabinPa - LabAir.CabinFillPa) < 3000.0
            : Math.Abs(tube.LastHold.CabinPa - tube.LastHold.AftPa) < 2000.0;
        var massOk = closed
            ? tube.LastOverpressure.CabinPa > LabAir.DesignFillPa - 4000.0 && tube.LastHold.CabinPa > 98000.0
            : Math.Abs(tube.LastOverpressure.CabinPa - tube.LastOverpressure.AftPa) < 2000.0;
        var detail =
            $"{tube.Id}: outside {tube.Plant.FaultVolumeM3:0.000} m³, inside {tube.Plant.ProtectedVolumeM3:0.000} m³, measured gap {tube.Plant.LeakGapM * 1e6:0.000} µm, open gap {tube.Plant.OpenGapM * 1e6:0.000} µm, perimeter {tube.Plant.LeakPerimeterM:0.000} m, geometric leak area {tube.Plant.LeakAreaM2 * 1e6:0.000} mm². Gauge reconstruction error {gaugeError:0.000} Pa. Outside vacuum to P/e {measuredTau:0.0} s against τ {predictedTau:0.0} s. Isolated-hold decay {holdLeak:0.000} Pa/s. Ramp target error {massError:G3} Pa.";
        return new LabWitness(gaugesOk, curveOk, holdOk, massOk, gaugeError, measuredTau, predictedTau, holdLeak, detail);
    }
}
