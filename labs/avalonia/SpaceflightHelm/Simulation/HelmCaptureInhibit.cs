namespace SpaceflightHelm.Simulation;

/// <summary>Why the port collar is not ready to lock.</summary>
[Flags]
public enum HelmCaptureInhibit
{
    None = 0,
    Range = 1,
    Closing = 2,
    Lateral = 4,
    Offset = 8,
    Align = 16,
    Rate = 32,
    Locked = 64,
}
