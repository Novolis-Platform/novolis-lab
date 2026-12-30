namespace PressureTubeRig;

internal sealed record SlideHardwareFrame(
    float PortMassKg,
    float StarboardMassKg,
    float TravelM,
    float LeafAreaM2,
    float PinionRadiusM,
    float MotorDiameterM,
    float MotorLengthM,
    float GuideGapM,
    float SteelSeatGapM,
    float KeeperGapM,
    float DogGapM,
    bool GuideContact,
    bool SteelSeatContact,
    bool KeeperContact,
    bool DogContact);
