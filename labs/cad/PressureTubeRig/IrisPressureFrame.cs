namespace PressureTubeRig;

internal sealed record IrisPressureFrame(
    float CrewBoreAreaM2,
    float SealInnerRadiusM,
    float SealDiskAreaM2,
    float UnionAreaM2,
    float FullLeafAreaSumM2,
    float CabinExposedSumM2,
    float FaultExposedSumM2,
    float WorstCabinExposedM2,
    float WorstFaultExposedM2,
    float LeafInnerRadiusM,
    float LeafOuterRadiusM,
    float MeanSpindleRadiusM,
    float SeatInnerRadiusM,
    float MeanThicknessM,
    float MeanFreeWidthM,
    float PetalGasketMinSpanZM,
    float PetalGasketMaxSpanZM,
    IReadOnlyList<IrisLeafPressure> Leaves)
{
    public float ExposedSumM2(bool cabinHigh) => cabinHigh ? CabinExposedSumM2 : FaultExposedSumM2;

    public float WorstExposedM2(bool cabinHigh) => cabinHigh ? WorstCabinExposedM2 : WorstFaultExposedM2;
}
