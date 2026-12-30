namespace PressureTubeRig;

internal readonly record struct SimFrame(
    SimKind Kind,
    float DeformScale,
    LabSample? Sample = null,
    string? TubeId = null,
    bool Gas = true,
    bool Forces = true,
    bool Caps = true);
