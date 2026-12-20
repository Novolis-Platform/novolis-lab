using System.Numerics;
using SpaceflightHelm.Driver;

namespace SpaceflightHelm.Simulation;

/// <summary>Immutable telemetry published after each simulation sample.</summary>
public sealed record HelmSnapshot(
    long Tick,
    bool Paused,
    Vector3 Position,
    Quaternion Orientation,
    Vector3 BodyVelocity,
    Vector3 BodyAngularRate,
    HelmInput LastInput,
    Vector3 RequestedForce,
    Vector3 DeliveredForce,
    Vector3 RequestedTorque,
    Vector3 DeliveredTorque,
    double EngineCmd,
    double EngineAct,
    HelmMassKind MassKind,
    HelmScenarioKind Scenario,
    HelmTargetSolution Target,
    HelmThrusterSample[] Thrusters,
    Vector3 WorldVelocity,
    Vector3 InertialEulerDeg,
    HelmDockContact Contact,
    double PropellantKg,
    double PropellantCapacityKg,
    double PropellantUsedKg);
