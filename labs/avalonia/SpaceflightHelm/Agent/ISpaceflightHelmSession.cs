using Novolis.Agent.Core;
using Novolis.Agent.Surface;

namespace SpaceflightHelm.Agent;

[AgentSurface("spaceflighthelm",
    HttpPort = 18799,
    TcpPort = 18800,
    EnableEnv = "NOVOLIS_SPACEFLIGHT_HELM_SESSION",
    MarkerPrefix = "novolis-spaceflight-helm-session",
    Description = "Calypso training helm — pilot station, driver, and 6DOF view.")]
[AgentAction("helm.set", Summary = "Hold agent THC/RHC (and optional ENG/gains)", Params = "fwd?; port?; up?; roll?; pitch?; yaw?; verticalEnable?; throttle?; engineGain?; translationGain?; rotationGain?")]
[AgentAction("helm.clear", Summary = "Release agent helm; panel and keyboard remain")]
[AgentAction("pause", Summary = "Pause the helm clock")]
[AgentAction("resume", Summary = "Resume the helm clock")]
[AgentAction("reset", Summary = "Reset craft, controls, and camera")]
[AgentAction("camera.set", Summary = "FWD, CHASE, or DOCK camera; does not change the body control frame", Params = "chase?; mode|fwd,chase,dock")]
[AgentAction("sas.set", Summary = "Toggle rotational and translational SAS smoothing", Params = "rotational?; translational?")]
[AgentAction("scenario.set", Summary = "FREE flight or DOCKING drill; docking brings dock camera, relative motion, and clamps", Params = "scenario|free,dock")]
[AgentAction("mass.set", Summary = "EMPTY, LOADED, or ASYM mass configuration", Params = "mass|empty,loaded,asymmetric")]
[AgentAction("clamps.set", Summary = "Engage docking clamps when the capture envelope is met, or release them", Params = "engage|true,false")]
public interface ISpaceflightHelmSession : IAgentHost;
