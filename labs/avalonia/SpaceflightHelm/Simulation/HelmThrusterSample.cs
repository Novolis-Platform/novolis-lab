namespace SpaceflightHelm.Simulation;

public readonly record struct HelmThrusterSample(
    string Id,
    double ThrustN,
    double MaxThrustN,
    double Fraction,
    bool Saturated);
