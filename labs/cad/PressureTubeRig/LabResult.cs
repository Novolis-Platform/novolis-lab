namespace PressureTubeRig;

internal sealed record LabResult(
    LabTrace Decompression,
    LabTrace Hold,
    LabTrace Overpressure,
    LabTrace HingeClose)
{
    public LabMeasurements Measurements => Decompression.Measurements;

    public double PeakVacuumDeltaKPa => Decompression.PeakVacuumDeltaPa / 1000.0;

    public double PeakOverpressureDeltaKPa => Overpressure.PeakOverpressureDeltaPa / 1000.0;

    public LabSample LastDecompression => Decompression.Samples[^1];

    public LabSample LastHold => Hold.Samples[^1];

    public LabSample LastOverpressure => Overpressure.Samples[^1];

    public LabSample LastHingeClose => HingeClose.Samples[^1];
}
