namespace PressureTubeRig;

internal sealed record IrisLeafPressure(
    string Id,
    float FullAreaM2,
    float CabinExposedM2,
    float FaultExposedM2,
    float InnerRadiusM,
    float OuterRadiusM,
    float SpindleRadiusM,
    float ThicknessM);
