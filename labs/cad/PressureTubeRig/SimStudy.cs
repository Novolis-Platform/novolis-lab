namespace PressureTubeRig;

/// <summary>
/// Screening fields used to paint the 3D simulation.
/// Plate numbers come from the Navier study. Shell hoop uses thin-wall σ = ΔP r / t.
/// </summary>
internal static class SimStudy
{
    public const float DeformScale = 40f;

    public static float HoopMPa(float deltaPa) =>
        MathF.Abs(deltaPa) * RigSpec.InnerRadius / RigSpec.Wall / 1_000_000f;

    public static float ShellRadialM(float deltaPa) =>
        MathF.Abs(deltaPa) * RigSpec.InnerRadius * RigSpec.InnerRadius
        / (PlateStudy.SteelModulusPa * RigSpec.Wall);

    public static float[] StressColor(float stressMPa, float plotMaxMPa) =>
        RigPose.HeatColor(Math.Clamp(stressMPa / MathF.Max(plotMaxMPa, 1f), 0f, 1f));

    public static float[] GasColor(double pressurePa)
    {
        if (pressurePa < LabAir.CabinFillPa)
        {
            var u = (float)Math.Clamp(pressurePa / LabAir.CabinFillPa, 0.0, 1.0);
            return [0.08f + 0.10f * u, 0.18f + 0.42f * u, 0.55f + 0.30f * u];
        }

        var v = (float)Math.Clamp((pressurePa - LabAir.CabinFillPa) / (LabAir.DesignFillPa - LabAir.CabinFillPa), 0.0, 1.0);
        return [0.18f + 0.72f * v, 0.60f - 0.28f * v, 0.85f - 0.70f * v];
    }

    public static float[] FlowColor(double kgS, double scaleKgS)
    {
        var t = (float)Math.Clamp(Math.Abs(kgS) / Math.Max(scaleKgS, 1e-6), 0.0, 1.0);
        return RigPose.HeatColor(t);
    }
}
