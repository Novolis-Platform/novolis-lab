namespace SlamShutAccelerator;

internal sealed record AccelState(
    float PressureKPa,
    bool Armed,
    float Expand,
    float Pins,
    float Fire,
    float DoorOpen);
