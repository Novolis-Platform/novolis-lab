using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Arrest force at the port collar: F = m |v_collar| / t_arrest.
/// Relative force is that value over the 0.50 m/s reference arrest force.
/// </summary>
public static class HelmDockContactMeter
{
    public const float ArrestSeconds = 0.40f;

    public static HelmDockContact Measure(
        Vector3 position,
        Quaternion orientation,
        Vector3 worldVelocity,
        Vector3 bodyAngularRate,
        double massKg,
        bool frozen)
    {
        orientation = Quaternion.Normalize(orientation);
        var collar = HelmDockingTarget.CollarFaceWorld(position, orientation);
        var lever = collar - position;
        var worldRate = Vector3.Transform(bodyAngularRate, orientation);
        var collarVelocity = worldVelocity + Vector3.Cross(worldRate, lever);
        var speed = collarVelocity.Length();
        var mass = (float)Math.Max(massKg, 1.0);
        var force = mass * speed / ArrestSeconds;
        var reference = mass * HelmDockingTarget.RatingReferenceMps / ArrestSeconds;
        var relative = reference <= 1e-3f ? 0f : force / reference;
        return new HelmDockContact(true, frozen, speed, force, relative, Rate(relative));
    }

    public static HelmDockRating Rate(float relativeForce) =>
        relativeForce <= 0.12f ? HelmDockRating.LikeButter
        : relativeForce <= 0.30f ? HelmDockRating.Soft
        : relativeForce <= 0.55f ? HelmDockRating.Firm
        : relativeForce <= 0.80f ? HelmDockRating.Hard
        : HelmDockRating.Slam;

    public static string Label(HelmDockRating rating) =>
        rating switch
        {
            HelmDockRating.LikeButter => "LIKE BUTTER",
            HelmDockRating.Soft => "SOFT",
            HelmDockRating.Firm => "FIRM",
            HelmDockRating.Hard => "HARD",
            HelmDockRating.Slam => "SLAM",
            _ => "--",
        };
}
