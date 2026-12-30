namespace PressureTubeRig;

internal static class PlateStudy
{
    public const float SteelModulusPa = 200e9f;
    public const float Poisson = 0.30f;

    /// <summary>
    /// Navier series for a simply supported rectangular plate under uniform pressure.
    /// Dimensions must come from the CAD leaf mesh, not from nominal lock numbers alone.
    /// </summary>
    public static PlateResult Solve(float spanA, float spanB, float thickness, float pressurePa, int terms = 19)
    {
        if (spanA <= 0f || spanB <= 0f || thickness <= 0f)
            throw new ArgumentOutOfRangeException(nameof(spanA), "Plate spans and thickness must be positive.");

        var d = SteelModulusPa * thickness * thickness * thickness / (12f * (1f - Poisson * Poisson));
        var wMax = 0f;
        var mxMax = 0f;
        var myMax = 0f;
        const int samples = 21;
        for (var ix = 0; ix < samples; ix++)
        for (var iy = 0; iy < samples; iy++)
        {
            var x = spanA * ix / (samples - 1);
            var y = spanB * iy / (samples - 1);
            var w = 0f;
            var mx = 0f;
            var my = 0f;
            for (var m = 1; m <= terms; m += 2)
            for (var n = 1; n <= terms; n += 2)
            {
                var pmn = 16f * pressurePa / (MathF.PI * MathF.PI * m * n);
                var alpha = m * MathF.PI / spanA;
                var beta = n * MathF.PI / spanB;
                var denom = d * MathF.Pow(alpha * alpha + beta * beta, 2f);
                var wmn = pmn / denom;
                var s = MathF.Sin(alpha * x) * MathF.Sin(beta * y);
                w += wmn * s;
                mx += d * wmn * (alpha * alpha + Poisson * beta * beta) * s;
                my += d * wmn * (beta * beta + Poisson * alpha * alpha) * s;
            }

            wMax = MathF.Max(wMax, MathF.Abs(w));
            mxMax = MathF.Max(mxMax, MathF.Abs(mx));
            myMax = MathF.Max(myMax, MathF.Abs(my));
        }

        var stress = 6f * MathF.Max(mxMax, myMax) / (thickness * thickness) / 1_000_000f;
        return new PlateResult(spanA, spanB, thickness, pressurePa, wMax, stress, wMax * 0.15f);
    }

    /// <summary>Deflection and bending stress at one plate point, in metres from a simply supported corner.</summary>
    public static PlateSample Sample(float spanA, float spanB, float thickness, float pressurePa, float x, float y, int terms = 19)
    {
        if (spanA <= 0f || spanB <= 0f || thickness <= 0f)
            throw new ArgumentOutOfRangeException(nameof(spanA), "Plate spans and thickness must be positive.");

        x = Math.Clamp(x, 0f, spanA);
        y = Math.Clamp(y, 0f, spanB);
        var d = SteelModulusPa * thickness * thickness * thickness / (12f * (1f - Poisson * Poisson));
        var w = 0f;
        var mx = 0f;
        var my = 0f;
        for (var m = 1; m <= terms; m += 2)
        for (var n = 1; n <= terms; n += 2)
        {
            var pmn = 16f * pressurePa / (MathF.PI * MathF.PI * m * n);
            var alpha = m * MathF.PI / spanA;
            var beta = n * MathF.PI / spanB;
            var denom = d * MathF.Pow(alpha * alpha + beta * beta, 2f);
            var wmn = pmn / denom;
            var s = MathF.Sin(alpha * x) * MathF.Sin(beta * y);
            w += wmn * s;
            mx += d * wmn * (alpha * alpha + Poisson * beta * beta) * s;
            my += d * wmn * (beta * beta + Poisson * alpha * alpha) * s;
        }

        var stress = 6f * MathF.Max(MathF.Abs(mx), MathF.Abs(my)) / (thickness * thickness) / 1_000_000f;
        return new PlateSample(MathF.Abs(w), stress);
    }
}
