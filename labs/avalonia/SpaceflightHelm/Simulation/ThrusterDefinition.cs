using System.Numerics;

namespace SpaceflightHelm.Simulation;

/// <summary>One individually addressable thruster on Helm Dart.</summary>
public sealed record ThrusterDefinition(
    string Id,
    Vector3 PositionBody,
    Vector3 ForceDirectionBody,
    double MaxThrustN,
    bool IsMainEngine);
