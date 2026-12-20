using SpaceflightHelm.Driver;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.Session;

public readonly record struct HelmAgentView(
    HelmSnapshot Snapshot,
    HelmInput Input,
    bool ChaseCamera,
    HelmCameraMode Camera,
    bool AgentActive,
    double EngineThrottle,
    double EngineGain,
    double TranslationGain,
    double RotationGain);
