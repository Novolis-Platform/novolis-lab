using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Training station: a large cylinder with an airlock on a short protrusion.
/// Training craft mates with the Deck 0 side airlock collars.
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
    public const float CaptureClosingMps = 0.15f;
    public const float CaptureLateralMps = 0.08f;
    public const float CaptureOffsetM = 0.40f;
    public const float CaptureAlign = 0.995f;
    public const float CaptureRateRad = 1.5f * MathF.PI / 180f;
    public const float RatingReferenceMps = 0.50f;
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

    /// <summary>Camera housing sitting on top of the Deck 0 port collar.</summary>
    public static Vector3 PortDockCameraBody { get; } =
        new(CollarFaceBody.X, CollarFaceBody.Y - 0.35f, CollarFaceBody.Z + CollarHalfUpM + 0.70f);

    public static Vector3 StarboardDockCameraBody { get; } =
        new(StarboardCollarFaceBody.X, StarboardCollarFaceBody.Y + 0.35f, StarboardCollarFaceBody.Z + CollarHalfUpM + 0.70f);

    public static Vector3 PortDockCameraEyeBody { get; } =
        PortDockCameraBody + new Vector3(0f, 0.85f, 0f);

    public static Vector3 PortDockCameraLookBody { get; } =
        PortDockCameraEyeBody + new Vector3(0.4f, 3.0f, -4.0f);

    public static Vector3 ForwardCameraBody { get; } =
        new(BowOffsetM - 1.6f, 0f, 4.2f);

    public static Vector3 ForwardCameraLookBody { get; } =
        ForwardCameraBody + new Vector3(24f, 0f, -1.2f);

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
        var inhibit = HelmCaptureInhibit.None;
        if (locked)
            inhibit |= HelmCaptureInhibit.Locked;
        if (range > CaptureRangeM)
            inhibit |= HelmCaptureInhibit.Range;
        if (MathF.Abs(closing) > CaptureClosingMps)
            inhibit |= HelmCaptureInhibit.Closing;
        if (lateral > CaptureLateralMps)
            inhibit |= HelmCaptureInhibit.Lateral;
        if (lateralOffset > CaptureOffsetM)
            inhibit |= HelmCaptureInhibit.Offset;
        if (align < CaptureAlign)
            inhibit |= HelmCaptureInhibit.Align;
        if (bodyAngularRate.Length() > CaptureRateRad)
            inhibit |= HelmCaptureInhibit.Rate;

        var ready = inhibit == HelmCaptureInhibit.None;
        var clamps = locked
            ? HelmClampStatus.Locked
            : ready
                ? HelmClampStatus.InRange
                : HelmClampStatus.Approach;
        var alignDeg = MathF.Acos(Math.Clamp(align, -1f, 1f)) * (180f / MathF.PI);
        var corridorLimit = CorridorClosingLimitMps(range);
        var timeToContact = closing > 0.02f ? range / closing : 0f;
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
            ready,
            alignDeg,
            inhibit,
            corridorLimit,
            closing <= corridorLimit + 1e-3f,
            timeToContact);
    }

    /// <summary>
    /// Station approach corridor: closing limit falls as the collar nears the port.
    /// </summary>
    public static float CorridorClosingLimitMps(float rangeM)
    {
        if (rangeM > 25f)
            return 2.5f;
        if (rangeM > 12f)
            return 1.2f;
        if (rangeM > 6f)
            return 0.50f;
        if (rangeM > CaptureRangeM)
            return 0.25f;
        return CaptureClosingMps;
    }

    public static string InhibitLabel(HelmCaptureInhibit inhibit)
    {
        if (inhibit == HelmCaptureInhibit.None)
            return "NONE";
        if (inhibit.HasFlag(HelmCaptureInhibit.Locked))
            return "LOCKED";

        var parts = new List<string>(6);
        if (inhibit.HasFlag(HelmCaptureInhibit.Range))
            parts.Add("RANGE");
        if (inhibit.HasFlag(HelmCaptureInhibit.Closing))
            parts.Add("CLOSING");
        if (inhibit.HasFlag(HelmCaptureInhibit.Lateral))
            parts.Add("LATERAL");
        if (inhibit.HasFlag(HelmCaptureInhibit.Offset))
            parts.Add("OFFSET");
        if (inhibit.HasFlag(HelmCaptureInhibit.Align))
            parts.Add("ALIGN");
        if (inhibit.HasFlag(HelmCaptureInhibit.Rate))
            parts.Add("RATE");
        return parts.Count == 0 ? "NONE" : string.Join(" ", parts);
    }
}
