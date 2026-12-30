namespace PressureTubeRig;

internal sealed record TubePlant(
    string Id,
    double FaultVolumeM3,
    double ProtectedVolumeM3,
    double PumpDisplacementM3,
    double ChargeBottleVolumeM3,
    double SupplyVolumeM3,
    double VacuumLineAreaM2,
    double ChargeLineAreaM2,
    double RegulatorAreaM2,
    double OpeningAreaM2,
    double LeakGapM,
    double OpenGapM,
    double LeakPerimeterM,
    double LeakAreaM2);
