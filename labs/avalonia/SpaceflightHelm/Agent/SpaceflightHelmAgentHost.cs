using System.Globalization;
using Novolis.Agent.Core;
using SpaceflightHelm.Session;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.Agent;

internal sealed class SpaceflightHelmAgentHost : IAgentHost
{
    private readonly HelmSession _session;

    public SpaceflightHelmAgentHost(HelmSession session) =>
        _session = session ?? throw new ArgumentNullException(nameof(session));

#pragma warning disable CS0067
    public event Action<AgentDecisionEvent>? Decision;
    public event Action<AgentChangedEvent>? Changed;
    public event Action<AgentActionResultEvent>? ActionResult;
#pragma warning restore CS0067

    public AgentHello Hello() => new()
    {
        ProtocolVersion = "1.0",
        AppId = "spaceflighthelm",
        AppTitle = "Spaceflight Helm v0",
        ProcessId = Environment.ProcessId,
        Capabilities =
        [
            AgentMethodNames.Hello,
            AgentMethodNames.Snapshot,
            AgentMethodNames.Actions,
            AgentMethodNames.Command,
            AgentMethodNames.Continue,
            AgentMethodNames.Subscribe,
        ],
    };

    public AgentSnapshot Snapshot()
    {
        var view = _session.CaptureAgentView();
        var snap = view.Snapshot;
        var input = view.Input;
        return new AgentSnapshot
        {
            Sequence = snap.Tick,
            PauseReason = snap.Paused ? "Paused" : "Running",
            StatusLines =
            {
                ["tick"] = snap.Tick.ToString(CultureInfo.InvariantCulture),
                ["paused"] = snap.Paused ? "true" : "false",
                ["camera"] = CameraName(view.Camera),
                ["frame"] = "body",
                ["scenario"] = snap.Scenario == HelmScenarioKind.Dock ? "dock" : "free",
                ["mass"] = MassName(snap.MassKind),
                ["agent"] = view.AgentActive ? "true" : "false",
                ["sasRot"] = _session.SasRotational ? "true" : "false",
                ["sasTrans"] = _session.SasTranslational ? "true" : "false",
                ["pos"] = Vec(snap.Position),
                ["vel"] = Vec(snap.BodyVelocity),
                ["spd"] = snap.WorldVelocity.Length().ToString("0.###", CultureInfo.InvariantCulture),
                ["att"] = Vec(snap.InertialEulerDeg),
                ["rate"] = Vec(snap.BodyAngularRate),
                ["range"] = snap.Target.HasTarget ? snap.Target.RangeM.ToString("0.###", CultureInfo.InvariantCulture) : "",
                ["closing"] = snap.Target.HasTarget ? snap.Target.ClosingMps.ToString("0.###", CultureInfo.InvariantCulture) : "",
                ["lateral"] = snap.Target.HasTarget ? snap.Target.LateralDriftMps.ToString("0.###", CultureInfo.InvariantCulture) : "",
                ["offset"] = snap.Target.HasTarget ? Vec(snap.Target.OffsetBodyM) : "",
                ["clamps"] = ClampName(snap.Target.Clamps),
                ["collarPort"] = CollarName(snap.Target),
                ["collarStbd"] = "open",
                ["capture"] = snap.Target.CaptureReady ? "true" : "false",
                ["docked"] = snap.Target.Clamps == HelmClampStatus.Locked ? "true" : "false",
                ["contactN"] = snap.Contact.HasSample ? snap.Contact.ForceN.ToString("0.###", CultureInfo.InvariantCulture) : "",
                ["contactRel"] = snap.Contact.HasSample ? snap.Contact.RelativeForce.ToString("0.###", CultureInfo.InvariantCulture) : "",
                ["contactSpeed"] = snap.Contact.HasSample ? snap.Contact.RelativeSpeedMps.ToString("0.###", CultureInfo.InvariantCulture) : "",
                ["rating"] = snap.Contact.Frozen ? HelmDockContactMeter.Label(snap.Contact.Rating) : "",
                ["predict"] = PredictLabel(snap),
                ["inhibit"] = HelmDockingTarget.InhibitLabel(snap.Target.Inhibit),
                ["corridor"] = snap.Target.CorridorOk ? "ok" : "overspeed",
                ["corridorLimit"] = snap.Target.CorridorLimitMps.ToString("0.###", CultureInfo.InvariantCulture),
                ["ttc"] = snap.Target.TimeToContactS.ToString("0.###", CultureInfo.InvariantCulture),
                ["alignDeg"] = snap.Target.AlignDeg.ToString("0.###", CultureInfo.InvariantCulture),
                ["propKg"] = snap.PropellantKg.ToString("0.###", CultureInfo.InvariantCulture),
                ["propUsedKg"] = snap.PropellantUsedKg.ToString("0.###", CultureInfo.InvariantCulture),
                ["propCapKg"] = snap.PropellantCapacityKg.ToString("0.###", CultureInfo.InvariantCulture),
                ["thc"] = Vec(input.Translation),
                ["rhc"] = Vec(input.Rotation),
                ["zEnable"] = input.VerticalEnable ? "true" : "false",
                ["throttle"] = view.EngineThrottle.ToString("0.###", CultureInfo.InvariantCulture),
                ["engineCmd"] = snap.EngineCmd.ToString("0.###", CultureInfo.InvariantCulture),
                ["engineAct"] = snap.EngineAct.ToString("0.###", CultureInfo.InvariantCulture),
                ["engineGain"] = view.EngineGain.ToString("0.###", CultureInfo.InvariantCulture),
                ["translationGain"] = view.TranslationGain.ToString("0.###", CultureInfo.InvariantCulture),
                ["rotationGain"] = view.RotationGain.ToString("0.###", CultureInfo.InvariantCulture),
                ["forceReq"] = Vec(snap.RequestedForce),
                ["forceDel"] = Vec(snap.DeliveredForce),
                ["torqueReq"] = Vec(snap.RequestedTorque),
                ["torqueDel"] = Vec(snap.DeliveredTorque),
            },
        };
    }

    public AgentActionsResponse Actions() => new()
    {
        Actions =
        [
            Mutate(SpaceflightHelmActionIds.SetHelm, "Set helm"),
            Mutate(SpaceflightHelmActionIds.ClearHelm, "Clear helm"),
            Mutate(SpaceflightHelmActionIds.Pause, "Pause"),
            Mutate(SpaceflightHelmActionIds.Resume, "Resume"),
            Mutate(SpaceflightHelmActionIds.Reset, "Reset"),
            Mutate(SpaceflightHelmActionIds.SetCamera, "Set camera"),
            Mutate(SpaceflightHelmActionIds.SetSas, "Set SAS"),
            Mutate(SpaceflightHelmActionIds.SetScenario, "Set scenario"),
            Mutate(SpaceflightHelmActionIds.SetMass, "Set mass"),
            Mutate(SpaceflightHelmActionIds.SetClamps, "Set clamps"),
            Mutate(SpaceflightHelmActionIds.SetCollar, "Set collar"),
        ],
    };

    public AgentCommandResult Continue() =>
        new() { Ok = true, ActionId = AgentActionIds.Continue, Message = "no gate", Snapshot = Snapshot() };

    public void Subscribe()
    {
    }

    public AgentCommandResult Execute(AgentCommand command)
    {
        var id = command.ActionId?.Trim() ?? "";
        try
        {
            return id switch
            {
                SpaceflightHelmActionIds.SetHelm => DoSetHelm(command),
                SpaceflightHelmActionIds.ClearHelm => DoClearHelm(),
                SpaceflightHelmActionIds.Pause => DoPause(),
                SpaceflightHelmActionIds.Resume => DoResume(),
                SpaceflightHelmActionIds.Reset => DoReset(),
                SpaceflightHelmActionIds.SetCamera => DoSetCamera(command),
                SpaceflightHelmActionIds.SetSas => DoSetSas(command),
                SpaceflightHelmActionIds.SetScenario => DoSetScenario(command),
                SpaceflightHelmActionIds.SetMass => DoSetMass(command),
                SpaceflightHelmActionIds.SetClamps => DoSetClamps(command),
                SpaceflightHelmActionIds.SetCollar => DoSetCollar(command),
                _ => Fail(id, $"Unknown action '{id}'."),
            };
        }
        catch (Exception ex)
        {
            return Fail(id, ex.Message);
        }
    }

    private AgentCommandResult DoSetHelm(AgentCommand command)
    {
        var fwd = Axis(command, "fwd");
        var port = Axis(command, "port");
        var up = Axis(command, "up");
        var roll = Axis(command, "roll");
        var pitch = Axis(command, "pitch");
        var yaw = Axis(command, "yaw");
        var verticalEnable = command.TryGetBool("verticalEnable", out var z)
            ? z
            : Math.Abs(up) > 1e-4f;
        _session.SetAgentHelm(
            fwd,
            port,
            up,
            roll,
            pitch,
            yaw,
            verticalEnable,
            Optional(command, "throttle"),
            Optional(command, "engineGain"),
            Optional(command, "translationGain"),
            Optional(command, "rotationGain"));
        return Ok(SpaceflightHelmActionIds.SetHelm, "helm held");
    }

    private AgentCommandResult DoClearHelm()
    {
        _session.ClearAgentHelm();
        return Ok(SpaceflightHelmActionIds.ClearHelm, "helm released");
    }

    private AgentCommandResult DoPause()
    {
        _session.Pause();
        return Ok(SpaceflightHelmActionIds.Pause, "paused");
    }

    private AgentCommandResult DoResume()
    {
        _session.Resume();
        return Ok(SpaceflightHelmActionIds.Resume, "resumed");
    }

    private AgentCommandResult DoReset()
    {
        _session.Reset();
        return Ok(SpaceflightHelmActionIds.Reset, "reset");
    }

    private AgentCommandResult DoSetCamera(AgentCommand command)
    {
        HelmCameraMode camera;
        if (command.TryGetBool("chase", out var flag))
            camera = flag ? HelmCameraMode.Chase : HelmCameraMode.Forward;
        else
        {
            var mode = command.Get("mode")?.Trim() ?? "";
            if (mode.Equals("chase", StringComparison.OrdinalIgnoreCase) || mode.Length == 0)
                camera = HelmCameraMode.Chase;
            else if (mode.Equals("fwd", StringComparison.OrdinalIgnoreCase) || mode.Equals("forward", StringComparison.OrdinalIgnoreCase))
                camera = HelmCameraMode.Forward;
            else if (mode.Equals("dock", StringComparison.OrdinalIgnoreCase))
                camera = HelmCameraMode.Dock;
            else
                return Fail(SpaceflightHelmActionIds.SetCamera, "mode must be fwd, chase, or dock.");
        }

        _session.SetCamera(camera);
        return Ok(SpaceflightHelmActionIds.SetCamera, CameraName(camera));
    }

    private AgentCommandResult DoSetScenario(AgentCommand command)
    {
        var scenario = command.Get("scenario")?.Trim() ?? command.Get("mode")?.Trim() ?? "";
        if (scenario.Equals("dock", StringComparison.OrdinalIgnoreCase) || scenario.Equals("docking", StringComparison.OrdinalIgnoreCase))
            _session.SetScenario(HelmScenarioKind.Dock);
        else if (scenario.Equals("free", StringComparison.OrdinalIgnoreCase) || scenario.Length == 0)
            _session.SetScenario(HelmScenarioKind.Free);
        else
            return Fail(SpaceflightHelmActionIds.SetScenario, "scenario must be free or dock.");

        return Ok(SpaceflightHelmActionIds.SetScenario, scenario.Equals("dock", StringComparison.OrdinalIgnoreCase) || scenario.Equals("docking", StringComparison.OrdinalIgnoreCase) ? "dock" : "free");
    }

    private AgentCommandResult DoSetMass(AgentCommand command)
    {
        var mass = command.Get("mass")?.Trim() ?? "";
        if (mass.Equals("loaded", StringComparison.OrdinalIgnoreCase))
            _session.SetMass(HelmMassKind.Loaded);
        else if (mass.Equals("asymmetric", StringComparison.OrdinalIgnoreCase) || mass.Equals("asym", StringComparison.OrdinalIgnoreCase))
            _session.SetMass(HelmMassKind.Asymmetric);
        else if (mass.Equals("empty", StringComparison.OrdinalIgnoreCase) || mass.Length == 0)
            _session.SetMass(HelmMassKind.Empty);
        else
            return Fail(SpaceflightHelmActionIds.SetMass, "mass must be empty, loaded, or asymmetric.");

        return Ok(SpaceflightHelmActionIds.SetMass, MassName(_session.Capture().MassKind));
    }

    private AgentCommandResult DoSetClamps(AgentCommand command) =>
        SetCollarLock(
            SpaceflightHelmActionIds.SetClamps,
            !command.TryGetBool("engage", out var flag) || flag);

    private AgentCommandResult DoSetCollar(AgentCommand command) =>
        SetCollarLock(
            SpaceflightHelmActionIds.SetCollar,
            !command.TryGetBool("lock", out var flag) || flag);

    private AgentCommandResult SetCollarLock(string actionId, bool locked)
    {
        if (locked)
        {
            return _session.TryEngageClamps()
                ? Ok(actionId, "locked")
                : Fail(actionId, "capture envelope not met.");
        }

        return _session.ReleaseClamps()
            ? Ok(actionId, "unlocked")
            : Fail(actionId, "collar is not locked.");
    }

    private AgentCommandResult DoSetSas(AgentCommand command)
    {
        var rotational = command.TryGetBool("rotational", out var rot) ? rot : _session.SasRotational;
        var translational = command.TryGetBool("translational", out var trans) ? trans : _session.SasTranslational;
        _session.SetSas(rotational, translational);
        return Ok(
            SpaceflightHelmActionIds.SetSas,
            $"rot={(rotational ? "on" : "off")}; trans={(translational ? "on" : "off")}");
    }

    private static AgentAction Mutate(string id, string label) =>
        new() { Id = id, Label = label, Enabled = true, SafetyClass = AgentSafetyClass.Mutate };

    private static string PredictLabel(HelmSnapshot snap) =>
        snap.Contact.HasSample && snap.Target.RangeM <= 8f
            ? HelmDockContactMeter.Label(snap.Contact.Rating)
            : "";

    private AgentCommandResult Ok(string id, string message) =>
        new() { Ok = true, ActionId = id, Message = message, Snapshot = Snapshot() };

    private static AgentCommandResult Fail(string id, string message) =>
        new() { Ok = false, ActionId = id, Message = message, ErrorCode = "error" };

    private static float Axis(AgentCommand command, string key)
    {
        if (!command.TryGetDouble(key, out var value))
            return 0f;
        return (float)Math.Clamp(value, -1, 1);
    }

    private static double? Optional(AgentCommand command, string key) =>
        command.TryGetDouble(key, out var value) ? value : null;

    private static string Vec(System.Numerics.Vector3 value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value.X:0.###},{value.Y:0.###},{value.Z:0.###}");

    private static string CameraName(HelmCameraMode camera) =>
        camera switch
        {
            HelmCameraMode.Forward => "fwd",
            HelmCameraMode.Dock => "dock",
            _ => "chase",
        };

    private static string MassName(HelmMassKind mass) =>
        mass switch
        {
            HelmMassKind.Loaded => "loaded",
            HelmMassKind.Asymmetric => "asymmetric",
            _ => "empty",
        };

    private static string CollarName(HelmTargetSolution target) =>
        target.Clamps switch
        {
            HelmClampStatus.Locked => "locked",
            HelmClampStatus.InRange => "ready",
            _ => "open",
        };

    private static string ClampName(HelmClampStatus clamps) =>
        clamps switch
        {
            HelmClampStatus.Free => "free",
            HelmClampStatus.Approach => "approach",
            HelmClampStatus.InRange => "in-range",
            HelmClampStatus.Locked => "locked",
            _ => "none",
        };
}
