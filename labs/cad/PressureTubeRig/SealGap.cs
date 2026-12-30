namespace PressureTubeRig;

internal sealed record SealGap(
    string Leaf,
    string Seat,
    float GapM,
    float OverlapXM,
    float OverlapYM,
    bool Contact,
    string Detail);
