using System.Numerics;
using SpaceflightHelm.Driver;

namespace SpaceflightHelm.Simulation;

/// <summary>
/// Rate and velocity damping. Active only on axes whose stick is near neutral,
/// so the pilot can still command translation or rotation.
/// </summary>
internal static class HelmSasAssist
{
    public const float Deadzone = 0.02f;
    public const float TranslationalTauSeconds = 0.8f;
    public const float RotationalTauSeconds = 0.5f;

    public static void Apply(
        HelmDartDefinition craft,
        Vector3 bodyVelocity,
        Vector3 bodyAngularRate,
        HelmInput input,
        ref Vector3 requestedForceBody,
        ref Vector3 requestedTorqueBody)
    {
        if (input.SasTranslational)
        {
            requestedForceBody.X += DampAxis(input.Translation.X, bodyVelocity.X, (float)craft.MassKg, TranslationalTauSeconds);
            requestedForceBody.Y += DampAxis(input.Translation.Y, bodyVelocity.Y, (float)craft.MassKg, TranslationalTauSeconds);
            var zCommand = input.VerticalEnable ? input.Translation.Z : 0f;
            requestedForceBody.Z += DampAxis(zCommand, bodyVelocity.Z, (float)craft.MassKg, TranslationalTauSeconds);
        }

        if (input.SasRotational)
        {
            var inertia = craft.InertiaDiagonalKgM2;
            requestedTorqueBody.X += DampAxis(input.Rotation.X, bodyAngularRate.X, inertia.X, RotationalTauSeconds);
            requestedTorqueBody.Y += DampAxis(input.Rotation.Y, bodyAngularRate.Y, inertia.Y, RotationalTauSeconds);
            requestedTorqueBody.Z += DampAxis(input.Rotation.Z, bodyAngularRate.Z, inertia.Z, RotationalTauSeconds);
        }
    }

    private static float DampAxis(float command, float rate, float inertiaOrMass, float tauSeconds)
    {
        if (Math.Abs(command) >= Deadzone || tauSeconds <= 1e-4f)
            return 0f;
        return -inertiaOrMass * rate / tauSeconds;
    }
}
