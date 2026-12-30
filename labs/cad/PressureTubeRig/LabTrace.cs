namespace PressureTubeRig;

internal sealed record LabTrace(
    string Name,
    LabMeasurements Measurements,
    IReadOnlyList<LabSample> Samples,
    double InitialMassKg,
    double FinalMassKg,
    double PeakVacuumDeltaPa,
    double PeakOverpressureDeltaPa);
