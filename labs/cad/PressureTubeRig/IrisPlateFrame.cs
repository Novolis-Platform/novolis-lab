namespace PressureTubeRig;

internal sealed record IrisPlateFrame(
    float RadialSpanM,
    float FreeWidthM,
    float ThicknessM,
    float OverlapM,
    int Neighbors,
    float PlanOverlapM,
    float NeighborGapM);
