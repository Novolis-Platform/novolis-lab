namespace PressureTubeRig;

internal sealed record LabSample(
    double TimeS,
    double AftPa,
    double CabinPa,
    double LockPa,
    double ForwardPa,
    double BottlePa,
    double AftMassKg,
    double CabinMassKg,
    double TemperatureK,
    double AftGaugePa,
    double CabinGaugePa,
    double AftReconstructedPa,
    double CabinReconstructedPa,
    SlamShutState Slam,
    double DoorOpen,
    double LeakKgS,
    double OpeningKgS,
    double MakeupKgS);
