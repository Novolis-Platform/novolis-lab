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
    public const float Length = 7.20f;
    public const float HalfLength = Length * 0.5f;
    public const float TubePitchX = 5.60f;
    public const float HingedOriginX = 0.00f;
    public const float SlidingOriginX = TubePitchX;
    public const float IrisOriginX = -TubePitchX;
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
    public const float SlidingLeafZ = SlidingStationZ + 0.055f;
    public const float SlidingGasketZ = SlidingStationZ + 0.028f;

    public const float SlamClearW = 1.00f;
    public const float SlamClearH = 1.90f;
    public const float SlamLeafT = 0.072f;
    public const float SlamSkinT = 0.004f;
    public const float SlamCornerR = 0.10f;
    public const float SlamGasketBandM = 0.016f;
    public const float SlamGasketThickM = 0.012f;
    public const float SlamDogPinD = 0.024f;
    public const float SlamEmergencySpringWire = 0.009f;
    public const float SlamEmergencySpringMeanD = 0.042f;
    public const int SlamEmergencySpringCoils = 6;
    public const int SlamEmergencySpringBeadsPerCoil = 8;
    public const float SlamEmergencySpringPitch = 0.010f;
    public const float SlamEmergencyStrokeM = 0.220f;
    public const float SlamEmergencyCapsuleD = 0.018f;
    public const float SlamStationZ = 0.00f;
    public const float SlamLeafZ = SlamStationZ + 0.029f + SlamLeafT * 0.5f;
    public const float SlamHingeX = -(SlamClearW * 0.5f + 0.02f);
    public const float SlamOpenYaw = -MathF.PI * 0.5f;
    public const float SlamTripKPa = 70f;
    public const float SlamHoldY = WalkwayTop + SlamClearH * 0.5f + 0.42f;
    public const float SlamTripZ = SlamLeafZ + 0.90f;
    public const float SlamHoldStopT = 0.040f;
    public const float SlamHoldStopH = 0.120f;
    public const float SlamHoldStopD = 0.220f;
    public const float SlamShellClearM = 0.008f;
    public const int SlamHingeCount = 3;
    public const float SlamHingePinD = 0.016f;
    public const float SlamHingeInnerRaceOd = 0.022f;
    public const float SlamHingeOuterRaceId = 0.038f;
    public const float SlamHingeOuterRaceOd = 0.046f;
    public const float SlamHingeBarrelOd = 0.052f;
    public const float SlamHingeBarrelH = 0.120f;
    public const float SlamHingeBallD = 0.008f;
    public const int SlamHingeBalls = 8;
    public const float SlamHingeSpringWire = 0.006f;
    public const float SlamHingeSpringMeanD = 0.040f;
    public const int SlamHingeSpringCoils = 6;
    public const int SlamHingeSpringBeadsPerCoil = 8;
    public const float SlamHingeSpringPitch = 0.0072f;
    public const float SlamHingePreloadRad = 0.35f;
    public const float SlamHingeBearingPreloadN = 80f;

    public const float IrisStationZ = 0.00f;
    public const float IrisModuleZ = 0.032f;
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
