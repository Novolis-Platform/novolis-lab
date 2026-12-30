namespace PressureTubeRig;

internal sealed record SlamShutState(
    float Open,
    bool Held,
    bool Tripped,
    bool Dogged,
    float AftKPa,
    float Expand,
    float Pins,
    float Fire);
