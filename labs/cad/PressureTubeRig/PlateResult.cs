namespace PressureTubeRig;

internal sealed record PlateResult(
    float SpanAM,
    float SpanBM,
    float ThicknessM,
    float PressurePa,
    float MaxDeflectionM,
    float MaxStressMPa,
    float EdgeLiftM);
