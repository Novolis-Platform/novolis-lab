namespace PressureTubeRig;

internal sealed record IrisHardwareFrame(
    IReadOnlyList<IrisLeafHardware> Leaves,
    float RingInnerRadiusM,
    float RingOuterRadiusM,
    float HousingAdapterGapM,
    float HousingGasketAreaM2,
    float BoreAreaM2,
    int MotorCount,
    int LockCount,
    int SpindleCount)
{
    public float WorstSpindleGapM => Leaves.Max(leaf => leaf.SpindleGapM);

    public float WorstRingGapM => Leaves.Max(leaf => leaf.RingGapM);

    public float WorstAnnulusGapM => Leaves.Max(leaf => leaf.AnnulusGapM);

    public float WorstSupportGapM => Leaves.Max(leaf => leaf.SupportGapM);

    public float WorstSpindleRingGapM => Leaves.Max(leaf => leaf.SpindleRingGapM);

    public float WorstPadGapM => Leaves.Max(leaf => leaf.PadGapM);

    public float WorstFingerGapM => Leaves.Max(leaf => leaf.FingerGapM);

    public float WorstNeighborGapM => Leaves.Max(leaf => leaf.NeighborGapM);

    public float MeanLeafAreaM2 => Leaves.Average(leaf => leaf.LeafAreaM2);

    public float MeanArmM => Leaves.Average(leaf => leaf.ArmM);

    public float MeanMassKg => Leaves.Average(leaf => leaf.LeafMassKg);

    public float MeanRotorDiameterM => Leaves.Average(leaf => leaf.RotorDiameterM);

    public float MeanRotorLengthM => Leaves.Average(leaf => leaf.RotorLengthM);

    public float MeanSpindleDiameterM => Leaves.Average(leaf => leaf.SpindleDiameterM);

    public float MeanCoilVolumeM3 => Leaves.Average(leaf => leaf.CoilVolumeM3);

    public bool SpindleContact => Leaves.All(leaf => leaf.SpindleGapM <= LabAir.IrisSteelContactM);

    public bool RingContact => Leaves.All(leaf => leaf.RingGapM <= LabAir.IrisSteelContactM);

    public bool FrameContact => Leaves.All(leaf =>
        leaf.AnnulusGapM <= LabAir.IrisSteelContactM || leaf.SupportGapM <= LabAir.IrisSteelContactM);

    public bool SpindleSupported => Leaves.All(leaf =>
        leaf.SpindleRingGapM <= LabAir.IrisSteelContactM || leaf.MotorRingGapM <= LabAir.IrisSteelContactM);

    public bool LockContact => Leaves.All(leaf =>
        leaf.PadGapM <= LabAir.IrisSteelContactM || leaf.FingerGapM <= LabAir.IrisSteelContactM);

    public bool HousingContact => Leaves.All(leaf => leaf.HousingGapM <= RigSpec.GasketSqueezeM + 0.0005f)
                                  && HousingAdapterGapM <= RigSpec.GasketSqueezeM + 0.0005f;

    public bool PetalSteelBearing => Leaves.All(leaf => leaf.NeighborGapM <= RigSpec.GasketSqueezeM + 0.002f);
}
