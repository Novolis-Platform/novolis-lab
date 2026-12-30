namespace PressureTubeRig;

internal sealed record IrisDriveState(
    float Open,
    float Position,
    bool CommandedClose,
    bool Closed,
    bool Locked,
    float MotorTorqueNm,
    float FrictionTorqueNm,
    float DeltaKPa);
