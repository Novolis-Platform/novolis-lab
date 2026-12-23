namespace BridgeCrewClearance;

internal sealed record CrewClearance(
    string Name,
    float HipAboveSeatMeters,
    float HandToConsoleMeters,
    float KneeToConsoleMeters,
    float HeadToOverheadMeters,
    float HeadroomMeters,
    bool KneeInsideConsole);
