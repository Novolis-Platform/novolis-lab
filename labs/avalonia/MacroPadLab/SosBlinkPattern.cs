using Avalonia.Media;
using Novolis.IO.ConnectedDevices;

namespace MacroPadLab;

internal static class SosBlinkPattern
{
    public static readonly KeytronLegacyLedColor Blue = new(0, 0, 255);
    public static readonly KeytronLegacyLedColor Red = new(255, 0, 0);
    public static readonly KeytronLegacyLedColor Off = new(0, 0, 0);

    public const int DitMilliseconds = 220;
    public const int DahMilliseconds = 660;
    public const int GapMilliseconds = 220;
    public const int LetterGapMilliseconds = 660;

    public static IReadOnlyList<SosPulse> Pulses { get; } =
    [
        new("S", Blue, DitMilliseconds),
        new("S", Blue, DitMilliseconds),
        new("S", Blue, DitMilliseconds),
        new("O", Red, DahMilliseconds),
        new("O", Red, DahMilliseconds),
        new("O", Red, DahMilliseconds),
        new("S", Blue, DitMilliseconds),
        new("S", Blue, DitMilliseconds),
        new("S", Blue, DitMilliseconds),
    ];

    public static Color ToAvalonia(KeytronLegacyLedColor color) =>
        Color.FromRgb(color.Red, color.Green, color.Blue);
}
