namespace CalypsoCad.Session;

internal static class GoodsMotion
{
    public const float Lead = 2.2f;
    public const float Radius = .05f;
    public const float Stroke = Radius * MathF.PI / 2;

    // Signed hinge angle about world X. The detent holds the end
    // position until the rack re-engages from above on descent.
    public static float Angle(float bed, float landing, int side) =>
        -side * Math.Clamp((bed + Lead - landing) / Radius, 0, MathF.PI / 2);
}