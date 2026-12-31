namespace CalypsoCad.Structure;

/// <summary>
/// Standard Calypso pressure-hatch sizes and the sill / swing / gasket balance.
/// Cabin and stair share S. Room doors, including engineering, share M.
/// Hold entries share L. Airlock sliders keep the pallet clear.
/// </summary>
internal static class HatchCatalog
{
    public const float SizeSW = 1.00f;
    public const float SizeSH = 1.90f;
    public const float SizeMW = 1.20f;
    public const float SizeMH = 2.10f;
    public const float SizeLW = 2.00f;
    public const float SizeLH = 2.20f;

    /// <summary>Cabin coaming. Pallet traffic does not use the cabin hatch.</summary>
    public const float SillS = 0.028f;

    /// <summary>
    /// Pallet-jack lip for M, L and airlock sliders. Tall enough for the
    /// 4 mm gasket land, low enough for a loaded jack.
    /// </summary>
    public const float SillPallet = 0.012f;

    /// <summary>Closed slider drops into the deck so the walking face stays nearly flush.</summary>
    public const float SlideRebate = 0.010f;

    public const float GasketT = 0.004f;
    public const float GasketW = 0.008f;
    public const float LeafHalfT = 0.026f;
    public const float LeafLap = 0.010f;
    public const float CornerR = 0.090f;

    /// <summary>
    /// Leaf underside during swing. Larger than an M8 washer stack so a
    /// dropped nut cannot jam the leaf, while the closed leaf still lands
    /// on the sill gasket.
    /// </summary>
    public const float SwingClear = 0.014f;

    /// <summary>Rising hinge lift from closed seat to swing path.</summary>
    public const float HingeRise = 0.012f;

    /// <summary>
    /// Extra park offset so a 90° leaf clears the host bulkhead thickness
    /// and neighbouring jambs.
    /// </summary>
    public const float ParkClear = 0.025f;

    /// <summary>Closed leaf stand-off from the opening plane onto the seat face.</summary>
    public const float SeatOff = 0.160f;

    /// <summary>Hold leaf stand-off onto the hold face of the aft engineering bulkhead.</summary>
    public const float HoldSeatOff = 0.360f;

    public const float SlideLeafT = 0.060f;

    public static bool IsSliding(string id) =>
        id.StartsWith("D1-", StringComparison.Ordinal)
        || id.StartsWith("D2-", StringComparison.Ordinal)
        || id.StartsWith("D3-", StringComparison.Ordinal);

    public static bool IsSlam(string id) => SizeClass(id) is "S" or "M" or "L";

    public static string? SizeClass(string id)
    {
        if (id.StartsWith("CREW", StringComparison.Ordinal)
            || id.StartsWith("PAX", StringComparison.Ordinal)
            || id.StartsWith("STAIR-ACCESS-", StringComparison.Ordinal))
            return "S";
        if (id.StartsWith("HOLD-", StringComparison.Ordinal))
            return "L";
        if (id is "INF-P" or "GAL-S" or "LOUNGE-ACCESS-DP1"
            || id.StartsWith("ENG-", StringComparison.Ordinal)
            || id.StartsWith("UTILITY-", StringComparison.Ordinal)
            || id.StartsWith("STORE-", StringComparison.Ordinal))
            return "M";
        return null;
    }

    public static (float W, float H) Clear(string size) => size switch
    {
        "S" => (SizeSW, SizeSH),
        "M" => (SizeMW, SizeMH),
        "L" => (SizeLW, SizeLH),
        _ => throw new InvalidOperationException(size),
    };

    public static float Sill(string id)
    {
        if (IsSliding(id))
            return SillPallet;
        return SizeClass(id) == "S" ? SillS : SillPallet;
    }

    public static string ModuleName(string size, bool leftHand) =>
        leftHand ? $"slam-shut-{size.ToLowerInvariant()}-lh" : $"slam-shut-{size.ToLowerInvariant()}";
}
