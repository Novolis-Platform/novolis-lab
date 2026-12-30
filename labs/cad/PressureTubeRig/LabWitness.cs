namespace PressureTubeRig;

internal sealed record LabWitness(
    bool GaugesMatchReconstruction,
    bool PumpCurveMatchesPlant,
    bool HoldIsQuiet,
    bool OverpressureMassConserved,
    double GaugeErrorPa,
    double MeasuredTauS,
    double PredictedTauS,
    double HoldLeakPaPerS,
    string Detail);
