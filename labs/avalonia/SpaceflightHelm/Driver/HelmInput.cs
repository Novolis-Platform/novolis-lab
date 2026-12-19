using System.Numerics;

namespace SpaceflightHelm.Driver;

/// <summary>Normalized helm command sampled by the simulation tick.</summary>
public sealed record HelmInput(
    Vector3 Translation,
    Vector3 Rotation,
    bool VerticalEnable,
    double EngineThrottle,
    double EngineGain,
    double TranslationGain,
    double RotationGain,
    bool SasRotational = false,
    bool SasTranslational = false)
{
    public static HelmInput Neutral { get; } = new(
        Vector3.Zero,
        Vector3.Zero,
        false,
        0,
        1,
        1,
        1);

    public HelmInput Clamp() =>
        new(
            new Vector3(
                ClampAxis(Translation.X),
                ClampAxis(Translation.Y),
                ClampAxis(Translation.Z)),
            new Vector3(
                ClampAxis(Rotation.X),
                ClampAxis(Rotation.Y),
                ClampAxis(Rotation.Z)),
            VerticalEnable,
            Math.Clamp(EngineThrottle, 0, 1),
            Math.Clamp(EngineGain, 0, 1),
            Math.Clamp(TranslationGain, 0, 1),
            Math.Clamp(RotationGain, 0, 1),
            SasRotational,
            SasTranslational);

    private static float ClampAxis(float value) => Math.Clamp(value, -1f, 1f);
}
