using Novolis.IO.ConnectedDevices;

namespace MacroPadLab;

internal readonly record struct SosPulse(
    string Letter,
    KeytronLegacyLedColor Color,
    int OnMilliseconds);
