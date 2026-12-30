namespace PressureTubeRig;

/// <summary>
/// Named driving dimensions for the pressure-tube test rig.
/// Closure sizes follow the accepted Calypso lock. The iris envelope follows
/// the Books 2 m spine iris. Screening allowables are lab assumptions, not class rules.
/// </summary>
internal static class RigSpec
{
    public const float InnerDiameter = 3.60f;
    public const float Wall = 0.030f;
    public const float OuterDiameter = InnerDiameter + 2f * Wall;
    public const float InnerRadius = InnerDiameter * 0.5f;
    public const float OuterRadius = OuterDiameter * 0.5f;
    public const float Length = 12.0f;
    public const float HalfLength = Length * 0.5f;
    public const float AxisY = 1.92f;
    public const int ShellSlices = 64;

    public const float CapThickness = 0.080f;
    public const float FlangeOuter = 3.92f;
    public const float FlangeThickness = 0.050f;
    public const int CapBolts = 24;
    public const float BoltCircle = 3.76f;
    public const float BoltDiameter = 0.024f;

    public const float WalkwayWidth = 0.84f;
    public const float WalkwayLength = 10.4f;
    public const float GratingDepth = 0.040f;
    public const float GratingWeb = 0.008f;
    public const float GratingBar = 0.008f;
    public const float GratingPitch = 0.040f;
    public const float WalkwayTop = AxisY - InnerRadius + 0.16f;

    public const float SlidingClearW = 1.20f;
    public const float SlidingClearH = 1.985f;
    public const float SlidingLeafT = 0.060f;
    public const float SlidingStationZ = 0.00f;

    public const float SlamClearW = 1.00f;
    public const float SlamClearH = 1.90f;
    public const float SlamLeafT = 0.052f;
    public const float SlamCornerR = 0.10f;
    public const float SlamStationZ = -3.20f;
    public const float SlamLeafZ = SlamStationZ + 0.055f;
    public const float SlamHingeX = -(SlamClearW * 0.5f + 0.02f);
    public const float SlamOpenYaw = -MathF.PI;
    public const float SlamTripKPa = 70f;
    public const float SlamHoldX = SlamHingeX - (SlamClearW + 0.08f) + 0.06f;
    public const float SlamHoldY = WalkwayTop + SlamClearH * 0.5f + 0.42f;
    public const float SlamTripZ = SlamStationZ + 0.14f;
    public const float SlamCylinderX = SlamHoldX - 0.16f;
    public const float SlamSpringSeatX = SlamCylinderX - 0.08f;
    public const float SlamLeverY = SlamHoldY + 0.055f;
    public const float SlamBladderX = SlamCylinderX;

    public const float IrisStationZ = 3.20f;
    public const float IrisHousingRadius = 1.6415f;
    public const float IrisBoreRadius = 1.00f;
    public const float IrisDepth = 0.171f;
    public const float IrisSpindleDrop = 0.008f;
    public const int IrisMeshCount = 558;

    public const float BulkheadT = 0.040f;
    public const float FramePitch = 1.20f;
    public const float FrameWeb = 0.080f;

    public const float CabinPressureKPa = 101.3f;
    public const float DesignDeltaKPa = 101.3f;
    public const float OverpressureKPa = 202.6f;
    public const float VacuumKPa = 0.0f;

    public const float SteelYieldMPa = 250f;
    public const float SteelDensity = 7850f;
    public const float ElastomerDensity = 1100f;
    public const float GasketSqueezeM = 0.0015f;
    public const float GasketModulusMPa = 8f;

    public static float InnerBottom => AxisY - InnerRadius;
}
