using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Training station: a large cylinder with an airlock on a short protrusion.
/// Approach axis points from open space toward the port.
/// </summary>
public static class HelmDockingTarget
{
    public const float StationRadiusM = 28f;
    public const float StationLengthM = 96f;
    public const float ProtrusionLengthM = 7f;
    public const float ProtrusionRadiusM = 2.4f;
    public const float BowOffsetM = 34.5f;

    public static Vector3 ApproachAxis { get; } = Vector3.UnitX;

    public static Vector3 PortPosition { get; } = new(92f, 0f, 0f);

    public static Vector3 StationFace { get; } = PortPosition + (ApproachAxis * ProtrusionLengthM);

    public static Vector3 StationCenter { get; } =
        StationFace + (ApproachAxis * (StationLengthM * 0.5f));

    public static Vector3 ApproachStart { get; } = new(-28f, 4f, 2f);

    public static HelmTargetSolution Solve(Vector3 position, Quaternion orientation, Vector3 bodyVelocity)
    {
        var bow = position + Vector3.Transform(new Vector3(BowOffsetM, 0f, 0f), orientation);
        var toPort = PortPosition - bow;
        var range = toPort.Length();
        var worldVelocity = Vector3.Transform(bodyVelocity, orientation);
        var closing = range > 1e-3f ? Vector3.Dot(worldVelocity, Vector3.Normalize(toPort)) : 0f;
        var along = Vector3.Dot(worldVelocity, ApproachAxis) * ApproachAxis;
        var lateral = (worldVelocity - along).Length();
        var offsetBody = Vector3.Transform(toPort, Quaternion.Inverse(Quaternion.Normalize(orientation)));
        var clamps = range <= 4f && MathF.Abs(closing) <= 0.35f && lateral <= 0.25f
            ? HelmClampStatus.InRange
            : HelmClampStatus.Approach;
        return new HelmTargetSolution(true, range, closing, lateral, offsetBody, clamps, PortPosition, ApproachAxis);
    }
}
