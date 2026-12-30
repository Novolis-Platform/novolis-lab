namespace PressureTubeRig;

internal sealed record SlideDriveState(
    float Open,
    bool CommandedClose,
    bool Closed,
    bool Dogged,
    float MotorForceN,
    float FrictionN,
    float DeltaKPa);
