using Novolis.Cad.Evaluation;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class PlateStudy
{
    public const float SteelModulusPa = CadPlateStudy.SteelModulusPa;
    public const float Poisson = CadPlateStudy.Poisson;

    public static PlateResult Solve(float spanA, float spanB, float thickness, float pressurePa, int terms = 19)
    {
        var plate = CadQuery.Plate(spanA, spanB, thickness, pressurePa, terms);
        return new PlateResult(
            plate.SpanAM,
            plate.SpanBM,
            plate.ThicknessM,
            plate.PressurePa,
            plate.MaxDeflectionM,
            plate.MaxStressMPa,
            plate.EdgeLiftM);
    }

    public static PlateSample Sample(float spanA, float spanB, float thickness, float pressurePa, float x, float y, int terms = 19)
    {
        var sample = CadPlateStudy.Sample(spanA, spanB, thickness, pressurePa, x, y, terms);
        return new PlateSample(sample.DeflectionM, sample.StressMPa);
    }
}
