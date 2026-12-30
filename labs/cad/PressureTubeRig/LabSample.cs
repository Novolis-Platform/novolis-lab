namespace PressureTubeRig;

internal sealed record LabSample(
    double TimeS,
    double AftPa,
    double CabinPa,
    double LockPa,
    double ForwardPa,
    double BottlePa,
    SlamShutState Slam);
