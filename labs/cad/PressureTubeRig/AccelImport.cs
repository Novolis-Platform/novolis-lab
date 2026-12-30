using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

/// <summary>
/// Places the SlamShutAccelerator CAD on the hold-open stop.
/// Geometry comes from that lab's cadjson. Motion distances match AccelSpec.
/// </summary>
internal static class AccelImport
{
    public const float AxisY = 0.031f;
    public const float AxisX = 0.004f;
    public const float CapsuleLen = 0.008f;
    public const float CapsuleZ = 0.066f;
    public const float CapsuleExpand = 0.004f;
    public const float PinWithdraw = 0.005f;
    public const float NutX = 0.016f;
    public const float NutNotchArm = 0.004f;
    public const float NutSearArm = 0.018f;
    public const float NutFireRad = 0.70f;
    public const float TriggerPullArm = 0.034f;
    public const float TriggerSearArm = 0.008f;
    public const float PinStationZ = 0.055f;
    public const int SpringCoils = 6;
    public const float SpringSeatZ = 0.060f;
    public const float SpringPitchArmed = 0.0018f;
    public const float SpringPitchFired = 0.0028f;
    public const float SpringLead = 0.0024f;
    public const float Stroke = 0.008f;
    public const float ArmedGapM = 0.002f;

    public static readonly string[] MechanismParts =
    [
        "mount-plate", "cylinder", "capsule-housing", "end-bush",
        "capsule", "capsule-stem", "pin-yoke",
        "pin-guide-upper", "pin-guide-lower", "pin-upper", "pin-lower",
        "sear-nut", "sear-nut-pin", "sear", "trigger", "trigger-pin",
        "spring-seat", "spring-00", "spring-01", "spring-02", "spring-03", "spring-04", "spring-05",
        "collar", "plunger", "plunger-head", "cocking-lug",
    ];

    public static readonly string[] MovingParts =
    [
        "capsule", "capsule-stem", "pin-yoke",
        "pin-upper", "pin-lower",
        "sear-nut", "sear", "trigger",
        "collar", "plunger", "plunger-head", "cocking-lug",
        "spring-00", "spring-01", "spring-02", "spring-03", "spring-04", "spring-05",
    ];

    public static AccelPlacement Placement { get; private set; } =
        new(0f, 0f, 0f, 0f);

    public static float MountBackX { get; private set; }

    public static string RigName(string accelName) => "slam-accel-" + accelName;

    public static string SpringCoil(int index) => RigName("spring-" + index.ToString("00"));

    public static float NutAdvantage => NutSearArm / NutNotchArm;

    public static float TriggerAdvantage => TriggerPullArm / TriggerSearArm;

    public static string ResolveSource(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
            return Path.GetFullPath(overridePath);
        var env = Environment.GetEnvironmentVariable("SLAM_ACCEL_CADJSON");
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env);
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "SlamShutAccelerator",
            "slam-shut-accelerator.cadjson");
    }

    public static void Attach(CadSession session, string rigPath, string source)
    {
        if (!File.Exists(source))
        {
            throw new FileNotFoundException(
                "Slam-shut accelerator CAD is required. Build d:\\novolis\\novolis-lab\\labs\\cad\\SlamShutAccelerator\\SlamShutAccelerator.csproj first.",
                source);
        }

        var dest = Path.Combine(Path.GetDirectoryName(rigPath)!, "slam-shut-accelerator.cadjson");
        File.Copy(source, dest, overwrite: true);

        var document = CadQuery.Load(dest);
        var solids = CadTourSolids.Remaining(document);
        var placed = new List<(string Name, Vector3[] Vertices, int[] Indices, float[] Color)>();
        foreach (var name in MechanismParts)
        {
            var solid = SealProbe.Find(solids, name)
                ?? throw new InvalidDataException("Accelerator CAD is missing " + name + ".");
            placed.Add((
                name,
                solid.Vertices.Select(vertex => Map(vertex, Vector3.Zero)).ToArray(),
                [.. solid.Indices],
                [solid.Color.X, solid.Color.Y, solid.Color.Z]));
        }

        var head = placed.Single(part => part.Name == "plunger-head");
        var headMaxX = head.Vertices.Max(vertex => vertex.X);
        var leafWallX = RigSpec.SlamHingeX - RigSpec.SlamLeafT * 0.5f;
        var shiftX = leafWallX - ArmedGapM - headMaxX;
        var translation = new Vector3(
            shiftX,
            RigSpec.SlamHoldY - AxisY,
            RigSpec.SlamTripZ - AxisX);

        foreach (var part in placed)
        {
            var vertices = part.Vertices.Select(vertex => vertex + translation).ToArray();
            var rigName = RigName(part.Name);
            session.AddMesh(rigName, vertices, part.Indices, part.Color);
            session.Material(rigName, part.Name == "capsule" ? "bronze" : "steel");
            session.Tag(rigName, "slam-shut", "trip", "accelerator");
        }

        Placement = new AccelPlacement(
            translation.X - (CapsuleZ + CapsuleLen * 0.5f),
            translation.X - SpringSeatZ,
            RigSpec.SlamHoldY,
            RigSpec.SlamTripZ);
        MountBackX = placed.Single(part => part.Name == "mount-plate").Vertices.Min(vertex => vertex.X) + translation.X;
    }

    public static Vector3 Map(Vector3 point, Vector3 translation) =>
        new(translation.X - point.Z, translation.Y + point.Y, translation.Z + point.X);
}
