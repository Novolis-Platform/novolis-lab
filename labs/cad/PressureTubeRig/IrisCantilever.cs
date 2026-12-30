namespace PressureTubeRig;

/// <summary>
/// Cantilever beam screening for a petal carried at the spindle and free at the inner tip.
/// This is not a contact FEA. It matches the measured supports better than a four-edge simply supported plate.
/// </summary>
internal static class IrisCantilever
{
    public static (float LengthM, float DeflectionM, float StressMPa) Solve(
        float lengthM,
        float widthM,
        float thicknessM,
        float pressurePa)
    {
        var length = MathF.Max(0.020f, lengthM);
        var width = MathF.Max(0.020f, widthM);
        var thickness = MathF.Max(0.001f, thicknessM);
        var inertia = width * thickness * thickness * thickness / 12f;
        var loadPerM = pressurePa * width;
        var deflection = loadPerM * length * length * length * length / (8f * PlateStudy.SteelModulusPa * inertia);
        var moment = loadPerM * length * length * 0.5f;
        var stressMPa = moment * (thickness * 0.5f) / inertia / 1_000_000f;
        return (length, deflection, stressMPa);
    }
}
