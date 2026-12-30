namespace PressureTubeRig;

internal sealed record TubeRun(
    string Id,
    TubePlant Plant,
    LabTrace Protocol,
    LabTrace Decompression,
    LabTrace Hold,
    LabTrace IsolatedHold,
    LabTrace Overpressure)
{
    public LabSample LastProtocol => Protocol.Samples[^1];

    public LabSample LastDecompression => Decompression.Samples[^1];

    public LabSample LastHold => Hold.Samples[^1];

    public LabSample LastIsolatedHold => IsolatedHold.Samples[^1];

    public LabSample LastOverpressure => Overpressure.Samples[^1];

    public double PeakVacuumDeltaKPa => Decompression.PeakVacuumDeltaPa / 1000.0;

    public double PeakOverpressureDeltaKPa => Overpressure.PeakOverpressureDeltaPa / 1000.0;
}
