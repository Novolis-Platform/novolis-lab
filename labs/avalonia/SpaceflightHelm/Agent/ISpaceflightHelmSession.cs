using Novolis.Agent.Core;
using Novolis.Agent.Surface;

namespace SpaceflightHelm.Agent;

[AgentSurface("spaceflighthelm",
    HttpPort = 18799,
    TcpPort = 18800,
    EnableEnv = "NOVOLIS_SPACEFLIGHT_HELM_SESSION",
    MarkerPrefix = "novolis-spaceflight-helm-session",
    Description = "Spaceflight Helm v0 — virtual panel, driver, and 6DOF Helm Dart.")]
[AgentAction("helm.set", Summary = "Hold agent THC/RHC (and optional ENG/gains)", Params = "fwd?; port?; up?; roll?; pitch?; yaw?; verticalEnable?; throttle?; engineGain?; translationGain?; rotationGain?")]
[AgentAction("helm.clear", Summary = "Release agent helm; panel and keyboard remain")]
[AgentAction("pause", Summary = "Pause the helm clock")]
[AgentAction("resume", Summary = "Resume the helm clock")]
[AgentAction("reset", Summary = "Reset craft, controls, and camera")]
[AgentAction("camera.set", Summary = "FWD or CHASE camera", Params = "chase?; mode|fwd,chase")]
[AgentAction("sas.set", Summary = "Toggle rotational and translational SAS smoothing", Params = "rotational?; translational?")]
public interface ISpaceflightHelmSession : IAgentHost;
