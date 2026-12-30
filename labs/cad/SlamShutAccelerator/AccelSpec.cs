namespace SlamShutAccelerator;

/// <summary>
/// Named driving dimensions for the slam-shut reference.
/// The body follows a typical wall fire-door magnet: about 86 × 86 × 52 mm.
/// A short pressure capsule, roller nut, sear, trigger, cocked spring, and
/// plunger sit in that housing and drive a thick steel door shut.
/// </summary>
internal static class AccelSpec
{
    public const float MagnetH = 0.086f;
    public const float MagnetW = 0.086f;
    public const float MagnetD = 0.052f;

    public const float BenchT = 0.006f;
    public const float BenchW = 0.096f;
    public const float BenchD = 0.088f;

    public const float DoorW = 0.050f;
    public const float DoorH = 0.040f;
    public const float DoorT = 0.010f;
    public const float DoorY = 0.031f;
    public const float FrameT = 0.008f;
    public const float FrameBorder = 0.007f;
    public const float HingeD = 0.006f;
    public const float HingeZ = 0.003f;
    public const float OpenYaw = -MathF.PI * 0.5f;

    public const float AxisY = DoorY;
    public const float AxisX = 0.004f;

    public const float PlateT = 0.005f;
    public const float PlateW = 0.032f;
    public const float PlateH = 0.032f;
    public const float PlateZ = 0.072f;

    public const float CylinderOd = 0.022f;
    public const float CylinderId = 0.017f;
    public const float CylinderLen = 0.034f;
    public const float CylinderZ = 0.052f;

    public const float CapsuleOd = 0.012f;
    public const float CapsuleLen = 0.008f;
    public const float CapsuleZ = 0.066f;
    public const float CapsuleExpand = 0.004f;
    public const float CapsuleHousingOd = 0.016f;
    public const float CapsuleHousingId = 0.0135f;
    public const float CapsuleHousingLen = 0.012f;

    public const float StemD = 0.003f;
    public const float StemLen = 0.006f;
    public const float YokeZ = 0.058f;
    public const float PinStationZ = 0.055f;
    public const float PinD = 0.0035f;
    public const float PinLen = 0.011f;
    public const float PinEngageY = 0.007f;
    public const float PinWithdraw = 0.005f;

    public const float NutD = 0.016f;
    public const float NutT = 0.005f;
    public const float NutX = 0.016f;
    public const float NutNotchArm = 0.004f;
    public const float NutSearArm = 0.018f;
    public const float NutFireRad = 0.70f;
    public const float SearW = 0.004f;
    public const float SearH = 0.003f;
    public const float SearL = 0.014f;
    public const float TriggerPullArm = 0.034f;
    public const float TriggerSearArm = 0.008f;
    public const float TriggerT = 0.0025f;
    public const float SearMu = 0.10f;
    public const float TriggerReturnN = 0.35f;
    public const float GuideOd = 0.006f;
    public const float GuideId = 0.0041f;
    public const float GuideLen = 0.007f;

    public const float SpringOd = 0.014f;
    public const float SpringId = 0.010f;
    public const float SpringRingT = 0.0011f;
    public const int SpringCoils = 6;
    public const float SpringSeatZ = 0.060f;
    public const float SpringPitchArmed = 0.0018f;
    public const float SpringPitchFired = 0.0028f;
    public const float SpringLead = 0.0024f;
    public const float WindowZ = 0.051f;
    public const float WindowLen = 0.026f;

    public const float CollarOd = 0.012f;
    public const float CollarId = 0.007f;
    public const float CollarT = 0.004f;
    public const float CollarZ = 0.055f;

    public const float PlungerD = 0.006f;
    public const float PlungerLen = 0.026f;
    public const float PlungerZ = 0.043f;
    public const float HeadD = 0.010f;
    public const float HeadT = 0.0045f;
    public const float Stroke = 0.008f;

    public const float BushOd = 0.018f;
    public const float BushId = 0.0075f;
    public const float BushT = 0.0045f;
    public const float BushZ = 0.036f;

    public const float CockD = 0.008f;
    public const float CockT = 0.003f;

    public const float CabinKPa = 101.3f;
    public const float TripKPa = 70f;
    public const float VacuumKPa = 0f;

    public static float HingeX => -DoorW * 0.5f;

    public static float EnvelopeLimit => 0.120f;

    public static float NutAdvantage => NutSearArm / NutNotchArm;

    public static float TriggerAdvantage => TriggerPullArm / TriggerSearArm;

    public static string SpringCoil(int index) => "spring-" + index.ToString("00");
}
