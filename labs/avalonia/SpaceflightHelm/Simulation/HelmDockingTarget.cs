using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Training station: a large cylinder with an airlock on a short protrusion.
/// Calypso mates with the Deck 0 side airlock collars.
/// Approach axis points from open space toward the port, along the ship's port side.
/// </summary>
public static class HelmDockingTarget
{
    public const float StationRadiusM = 28f;
    public const float StationLengthM = 96f;
    public const float ProtrusionLengthM = 7f;
    public const float ProtrusionRadiusM = 2.4f;
    public const float BowOffsetM = 34.5f;
    public const float HullCenterUpM = 6.5f;
    public const float HullHalfBeamM = 10.0f;
    public const float Deck0CollarUpM = 6.0f;
    public const float AirlockCenterFromStemM = 22.75f;
    public const float CollarHalfYM = 2.1f;
    public const float CollarHalfUpM = 1.8f;
    public const float CollarLengthM = 1.6f;
    public const float CollarProtrusionM = 1.2f;
    public const float CollarClearDiameterM = 2.0f;
    public const float CaptureRangeM = 4f;
    public const float CaptureClosingMps = 0.50f;
    public const float CaptureLateralMps = 0.30f;
    public const float CaptureOffsetM = 2.0f;
    public const float CaptureAlign = 0.98f;
    public const float CaptureRateRad = 3f * MathF.PI / 180f;
    public const float ReleasePushMps = 0.25f;

    public static Vector3 ApproachAxis { get; } = Vector3.UnitY;

    public static Vector3 CollarNormalBody { get; } = Vector3.UnitY;

    public static Vector3 PortPosition { get; } = new(40f, 36f, -0.5f);

    public static Vector3 StationFace { get; } = PortPosition + (ApproachAxis * ProtrusionLengthM);

    public static Vector3 StationCenter { get; } =
        new(PortPosition.X, StationFace.Y + StationRadiusM, PortPosition.Z);

    public static Vector3 CollarFaceBody { get; } =
        new(BowOffsetM - AirlockCenterFromStemM, HullHalfBeamM + CollarProtrusionM, Deck0CollarUpM - HullCenterUpM);

    public static Vector3 StarboardCollarFaceBody { get; } =
        new(CollarFaceBody.X, -CollarFaceBody.Y, CollarFaceBody.Z);

    public static Vector3 CollarCenterBody { get; } =
        CollarFaceBody - (CollarNormalBody * (CollarLengthM * 0.5f));

    public static Vector3 StarboardCollarCenterBody { get; } =
        StarboardCollarFaceBody + (CollarNormalBody * (CollarLengthM * 0.5f));

    public static Vector3 DockedPosition { get; } = PortPosition - CollarFaceBody;

    public static Quaternion DockedOrientation { get; } = Quaternion.Identity;

    public static Vector3 ApproachStart { get; } = DockedPosition + new Vector3(-6f, -55f, 2.5f);

    public static Vector3 CollarFaceWorld(Vector3 position, Quaternion orientation) =>
        position + Vector3.Transform(CollarFaceBody, Quaternion.Normalize(orientation));

    public static HelmTargetSolution Solve(
        Vector3 position,
        Quaternion orientation,
        Vector3 bodyVelocity,
        Vector3 bodyAngularRate,
        bool locked)
    {
        var collar = CollarFaceWorld(position, orientation);
        var toPort = PortPosition - collar;
        var range = toPort.Length();
        var worldVelocity = Vector3.Transform(bodyVelocity, orientation);
        var closing = range > 1e-3f ? Vector3.Dot(worldVelocity, Vector3.Normalize(toPort)) : 0f;
        var along = Vector3.Dot(worldVelocity, ApproachAxis) * ApproachAxis;
        var lateral = (worldVelocity - along).Length();
        var offsetBody = Vector3.Transform(toPort, Quaternion.Inverse(Quaternion.Normalize(orientation)));
        var lateralOffset = (toPort - (Vector3.Dot(toPort, ApproachAxis) * ApproachAxis)).Length();
        var collarNormal = Vector3.Transform(CollarNormalBody, Quaternion.Normalize(orientation));
        var align = Vector3.Dot(Vector3.Normalize(collarNormal), ApproachAxis);
        var ready = !locked
            && range <= CaptureRangeM
            && MathF.Abs(closing) <= CaptureClosingMps
            && lateral <= CaptureLateralMps
            && lateralOffset <= CaptureOffsetM
            && align >= CaptureAlign
            && bodyAngularRate.Length() <= CaptureRateRad;
        var clamps = locked
            ? HelmClampStatus.Locked
            : ready
                ? HelmClampStatus.InRange
                : HelmClampStatus.Approach;
        return new HelmTargetSolution(
            true,
            range,
            closing,
            lateral,
            offsetBody,
            clamps,
            PortPosition,
            ApproachAxis,
            lateralOffset,
            align,
            ready);
    }
}
