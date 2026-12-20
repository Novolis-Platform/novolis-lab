namespace SpaceflightHelm.Simulation;

/// <summary>Collar contact force at docking, live until the clamps freeze the capture sample.</summary>
public readonly record struct HelmDockContact(
    bool HasSample,
    bool Frozen,
    float RelativeSpeedMps,
    float ForceN,
    float RelativeForce,
    HelmDockRating Rating)
{
    public static HelmDockContact None { get; } = new(false, false, 0f, 0f, 0f, HelmDockRating.None);
}
