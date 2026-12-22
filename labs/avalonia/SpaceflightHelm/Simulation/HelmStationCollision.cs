using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Keeps the Training craft hull and docking collars outside the station cylinder,
/// airlock protrusion, and port mating plane.
/// </summary>
internal static class HelmStationCollision
{
    public const float HullHalfLengthM = HelmDockingTarget.BowOffsetM;
    public const float HullHalfHeightM = HelmDockingTarget.HullCenterUpM;
    private const int ResolvePasses = 4;
    private const float SkinM = 0.01f;

    public readonly record struct Hit(bool Touched, bool CollarPlane, Vector3 Normal, float DepthM);

    public static Hit Resolve(HelmBodyState body)
    {
        var touched = false;
        var collarPlane = false;
        var normal = Vector3.Zero;
        var depth = 0f;
        for (var pass = 0; pass < ResolvePasses; pass++)
        {
            if (!TryDeepest(body, out var hit))
                break;

            body.Position += hit.Normal * (hit.DepthM + SkinM);
            touched = true;
            collarPlane |= hit.CollarPlane;
            if (hit.DepthM >= depth)
            {
                depth = hit.DepthM;
                normal = hit.Normal;
            }
        }

        if (touched)
            Arrest(body, normal);

        return new Hit(touched, collarPlane, normal, depth);
    }

    private static bool TryDeepest(HelmBodyState body, out Hit hit)
    {
        hit = default;
        var orientation = Quaternion.Normalize(body.Orientation);
        foreach (var sample in Samples(body.Position, orientation))
        {
            if (TryStation(sample.World, out var station) && station.DepthM > hit.DepthM)
                hit = station;
            if (TryProtrusion(sample.World, out var protrusion) && protrusion.DepthM > hit.DepthM)
                hit = protrusion;
            if (sample.Collar && TryPortPlane(sample.World, out var plane) && plane.DepthM > hit.DepthM)
                hit = plane;
        }

        return hit.Touched;
    }

    private static bool TryStation(Vector3 world, out Hit hit)
    {
        hit = default;
        var local = world - HelmDockingTarget.StationCenter;
        if (MathF.Abs(local.X) > HelmDockingTarget.StationLengthM * 0.5f)
            return false;

        var radial = new Vector3(0f, local.Y, local.Z);
        var radius = radial.Length();
        if (radius >= HelmDockingTarget.StationRadiusM)
            return false;

        var normal = radius > 1e-4f ? radial / radius : -HelmDockingTarget.ApproachAxis;
        hit = new Hit(true, false, normal, HelmDockingTarget.StationRadiusM - radius);
        return true;
    }

    private static bool TryProtrusion(Vector3 world, out Hit hit)
    {
        hit = default;
        var port = HelmDockingTarget.PortPosition;
        var along = world.Y - port.Y;
        if (along <= 0f || along > HelmDockingTarget.ProtrusionLengthM)
            return false;

        var radial = new Vector3(world.X - port.X, 0f, world.Z - port.Z);
        var radius = radial.Length();
        if (radius >= HelmDockingTarget.ProtrusionRadiusM)
            return false;

        var radialDepth = HelmDockingTarget.ProtrusionRadiusM - radius;
        var capDepth = along;
        if (capDepth <= radialDepth)
        {
            hit = new Hit(true, true, -HelmDockingTarget.ApproachAxis, capDepth);
            return true;
        }

        var normal = radius > 1e-4f ? radial / radius : Vector3.UnitX;
        hit = new Hit(true, false, normal, radialDepth);
        return true;
    }

    private static bool TryPortPlane(Vector3 world, out Hit hit)
    {
        hit = default;
        var toPort = world - HelmDockingTarget.PortPosition;
        var past = Vector3.Dot(toPort, HelmDockingTarget.ApproachAxis);
        if (past <= 0f)
            return false;

        var lateral = (toPort - (HelmDockingTarget.ApproachAxis * past)).Length();
        if (lateral > HelmDockingTarget.ProtrusionRadiusM + 0.4f)
            return false;

        hit = new Hit(true, true, -HelmDockingTarget.ApproachAxis, past);
        return true;
    }

    private static void Arrest(HelmBodyState body, Vector3 normal)
    {
        var closing = Vector3.Dot(body.Velocity, normal);
        if (closing < 0f)
            body.Velocity -= normal * closing;
    }

    private static IEnumerable<(Vector3 World, bool Collar)> Samples(Vector3 position, Quaternion orientation)
    {
        for (var x = -HullHalfLengthM; x <= HullHalfLengthM + 0.01f; x += 3.5f)
        for (var z = -HullHalfHeightM; z <= HullHalfHeightM + 0.01f; z += 1.6f)
        {
            yield return (World(position, orientation, new Vector3(x, HelmDockingTarget.HullHalfBeamM, z)), false);
            yield return (World(position, orientation, new Vector3(x, -HelmDockingTarget.HullHalfBeamM, z)), false);
        }

        for (var x = -1; x <= 1; x += 2)
        for (var y = -1; y <= 1; y += 2)
        for (var z = -1; z <= 1; z += 2)
        {
            yield return (World(position, orientation, new Vector3(
                x * HullHalfLengthM,
                y * HelmDockingTarget.HullHalfBeamM,
                z * HullHalfHeightM)), false);
        }
        yield return (World(position, orientation, HelmDockingTarget.CollarFaceBody), true);
        yield return (World(position, orientation, HelmDockingTarget.StarboardCollarFaceBody), true);
        yield return (World(position, orientation, HelmDockingTarget.CollarCenterBody), true);
        yield return (World(position, orientation, HelmDockingTarget.StarboardCollarCenterBody), true);
    }

    private static Vector3 World(Vector3 position, Quaternion orientation, Vector3 body) =>
        position + Vector3.Transform(body, orientation);
}
