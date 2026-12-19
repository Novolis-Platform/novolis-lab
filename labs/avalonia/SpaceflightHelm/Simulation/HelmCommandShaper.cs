using System.Numerics;
using SpaceflightHelm.Driver;

namespace SpaceflightHelm.Simulation;

internal static class HelmCommandShaper
{
    public static void Shape(
        HelmDartDefinition craft,
        HelmInput input,
        out Vector3 requestedForceBody,
        out Vector3 requestedTorqueBody,
        out double engineRequestN)
    {
        var gated = input.Clamp();
        var z = gated.VerticalEnable ? gated.Translation.Z : 0f;
        requestedForceBody = new Vector3(
            gated.Translation.X * (float)(gated.TranslationGain * craft.NominalForceN),
            gated.Translation.Y * (float)(gated.TranslationGain * craft.NominalForceN),
            z * (float)(gated.TranslationGain * craft.NominalForceN));
        requestedTorqueBody = new Vector3(
            gated.Rotation.X * (float)(gated.RotationGain * craft.NominalTorqueNm),
            gated.Rotation.Y * (float)(gated.RotationGain * craft.NominalTorqueNm),
            gated.Rotation.Z * (float)(gated.RotationGain * craft.NominalTorqueNm));
        engineRequestN = gated.EngineGain * gated.EngineThrottle * craft.EngineRatedN;
    }
}
