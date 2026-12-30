namespace PressureTubeRig;

internal sealed record LabResult(
    LabMeasurements Measurements,
    TubeRun Hinged,
    TubeRun Sliding,
    TubeRun Iris,
    LabTrace HingeClose,
    LabTrace Breach)
{
    public LabTrace Decompression => Hinged.Decompression;

    public LabTrace Hold => Hinged.Hold;

    public LabTrace Overpressure => Hinged.Overpressure;

    public double PeakVacuumDeltaKPa => Hinged.PeakVacuumDeltaKPa;

    public double PeakOverpressureDeltaKPa => Hinged.PeakOverpressureDeltaKPa;

    public LabSample LastDecompression => Hinged.LastDecompression;

    public LabSample LastHold => Hinged.LastHold;

    public LabSample LastOverpressure => Hinged.LastOverpressure;

    public LabSample LastHingeClose => HingeClose.Samples[^1];

    public LabSample LastBreach => Breach.Samples[^1];

    public IEnumerable<TubeRun> Tubes => [Hinged, Sliding, Iris];
}
