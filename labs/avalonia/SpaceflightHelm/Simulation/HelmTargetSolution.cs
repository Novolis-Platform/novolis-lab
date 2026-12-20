using System.Numerics;

namespace SpaceflightHelm.Simulation;

public readonly record struct HelmTargetSolution(
    bool HasTarget,
    float RangeM,
    float ClosingMps,
    float LateralDriftMps,
    Vector3 OffsetBodyM,
    HelmClampStatus Clamps,
    Vector3 PortPosition,
    Vector3 ApproachAxis,
    float LateralOffsetM,
    float Align,
    bool CaptureReady,
    float AlignDeg,
    HelmCaptureInhibit Inhibit,
    float CorridorLimitMps,
    bool CorridorOk,
    float TimeToContactS);
