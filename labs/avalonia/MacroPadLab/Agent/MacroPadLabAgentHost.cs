using System.Globalization;
using Novolis.Agent.Core;
using Novolis.Agent.Surface;

namespace MacroPadLab.Agent;

internal sealed class MacroPadLabAgentHost : IAgentHost
{
    private readonly MainWindow _window;
    private readonly object _gate = new();

    public MacroPadLabAgentHost(MainWindow window) =>
        _window = window ?? throw new ArgumentNullException(nameof(window));

#pragma warning disable CS0067
    public event Action<AgentDecisionEvent>? Decision;
    public event Action<AgentChangedEvent>? Changed;
    public event Action<AgentActionResultEvent>? ActionResult;
#pragma warning restore CS0067

    public AgentHello Hello() => new()
    {
        ProtocolVersion = "1.0",
        AppId = "macropadlab",
        AppTitle = "Novolis FeiMa F_K16",
        ProcessId = Environment.ProcessId,
        SurfaceId = "macropadlab",
        HttpPort = 18801,
        TcpPort = 18802,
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
        lock (_gate)
        {
            return SnapshotCore();
        }
    }

    public AgentActionsResponse Actions()
    {
        var loaded = _window.CaptureAgentView().Loaded;
        return new AgentActionsResponse
        {
            Actions =
            [
                Action(MacroPadLabActionIds.Refresh, "Refresh F_K16", true),
                Action(MacroPadLabActionIds.Read, "Read F_K16", true),
                Action(MacroPadLabActionIds.Select, "Select slot", loaded),
                Action(MacroPadLabActionIds.StageEveryday, "Stage everyday numpad", loaded),
                Action(MacroPadLabActionIds.StageSafe, "Stage safe testing map", loaded),
                Action(MacroPadLabActionIds.SetAction, "Stage one action", loaded),
                Action(MacroPadLabActionIds.WriteSelected, "Write selected action", loaded, approval: true),
                Action(MacroPadLabActionIds.WriteStaged, "Write staged changes", loaded, approval: true),
                Action(MacroPadLabActionIds.ReadLighting, "Read lighting", loaded),
                Action(MacroPadLabActionIds.WriteLighting, "Write lighting", loaded, approval: true),
                Action(MacroPadLabActionIds.SetLed, "Stage one LED", loaded),
                Action(MacroPadLabActionIds.WriteLeds, "Write LED map", loaded, approval: true),
                Action(MacroPadLabActionIds.Sos, "Blink SOS", loaded, approval: true),
                Action(MacroPadLabActionIds.StageMacro, "Stage macro", loaded),
                Action(MacroPadLabActionIds.WriteMacros, "Write macros", loaded, approval: true),
                Action(MacroPadLabActionIds.Verify, "Verify live pad", true),
            ],
        };
    }

    public AgentCommandResult Continue() =>
        new() { Ok = true, ActionId = AgentActionIds.Continue, Message = "no gate", Snapshot = Snapshot() };

    public void Subscribe()
    {
    }

    public AgentCommandResult Execute(AgentCommand command)
    {
        lock (_gate)
        {
            var id = command.ActionId?.Trim() ?? "";
            var action = Actions().Actions.FirstOrDefault(item => item.Id == id);
            var rejected = AgentCommandGate.Reject(action, command, SnapshotCore().StateRevision);
            if (rejected is not null)
            {
                return rejected;
            }

            try
            {
                var message = id switch
                {
                    MacroPadLabActionIds.Refresh => _window.AgentRefresh(),
                    MacroPadLabActionIds.Read => _window.AgentRead(),
                    MacroPadLabActionIds.Select => _window.AgentSelect(RequireInt(command, "slot")),
                    MacroPadLabActionIds.StageEveryday => _window.AgentStageEveryday(),
                    MacroPadLabActionIds.StageSafe => _window.AgentStageSafe(),
                    MacroPadLabActionIds.SetAction => _window.AgentSetAction(
                        RequireInt(command, "slot"),
                        RequireByte(command, "type"),
                        RequireByte(command, "p1"),
                        RequireByte(command, "p2")),
                    MacroPadLabActionIds.WriteSelected => _window.AgentWriteSelected(),
                    MacroPadLabActionIds.WriteStaged => _window.AgentWriteStaged(),
                    MacroPadLabActionIds.ReadLighting => _window.AgentReadLighting(),
                    MacroPadLabActionIds.WriteLighting => _window.AgentWriteLighting(
                        OptionalByte(command, "mode"),
                        OptionalByte(command, "brightness"),
                        OptionalByte(command, "speed"),
                        OptionalByte(command, "red"),
                        OptionalByte(command, "green"),
                        OptionalByte(command, "blue")),
                    MacroPadLabActionIds.SetLed => _window.AgentSetLed(
                        RequireInt(command, "key"),
                        RequireByte(command, "red"),
                        RequireByte(command, "green"),
                        RequireByte(command, "blue")),
                    MacroPadLabActionIds.WriteLeds => _window.AgentWriteLeds(),
                    MacroPadLabActionIds.Sos => _window.AgentBlinkSos(),
                    MacroPadLabActionIds.StageMacro => _window.AgentStageMacro(
                        RequireInt(command, "slot"),
                        command.Get("events") ?? string.Empty),
                    MacroPadLabActionIds.WriteMacros => _window.AgentWriteMacros(),
                    MacroPadLabActionIds.Verify => _window.AgentVerify(),
                    _ => throw new InvalidOperationException($"Unknown action '{id}'."),
                };

                var snapshot = SnapshotCore();
                return new AgentCommandResult
                {
                    Ok = true,
                    ActionId = id,
                    Message = message,
                    Snapshot = snapshot,
                    StateRevision = snapshot.StateRevision,
                    CorrelationId = command.CorrelationId,
                };
            }
            catch (Exception exception)
            {
                return new AgentCommandResult
                {
                    Ok = false,
                    ActionId = id,
                    Message = exception.Message,
                    Snapshot = SnapshotCore(),
                    CorrelationId = command.CorrelationId,
                };
            }
        }
    }

    private AgentSnapshot SnapshotCore()
    {
        var view = _window.CaptureAgentView();
        var lines = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["connected"] = view.Connected ? "true" : "false",
            ["loaded"] = view.Loaded ? "true" : "false",
            ["status"] = view.Status,
            ["selected"] = view.SelectedSlot.ToString(CultureInfo.InvariantCulture),
            ["pending"] = view.Pending ? "true" : "false",
            ["lighting"] = view.Lighting,
            ["leds"] = view.LedMap,
            ["macros"] = view.MacroCount.ToString(CultureInfo.InvariantCulture),
            ["everyday"] = view.EverydayMatch,
            ["activity"] = view.LastActivity,
        };
        for (var index = 0; index < view.Actions.Length; index++)
        {
            lines[$"slot{index}"] = view.Actions[index];
        }

        return new AgentSnapshot
        {
            Sequence = view.Revision,
            StateRevision = view.Revision,
            PauseReason = view.Loaded ? "Ready" : "Waiting",
            StatusLines = lines,
        };
    }

    private static AgentAction Action(string id, string label, bool enabled, bool approval = false) =>
        new()
        {
            Id = id,
            Label = label,
            Enabled = enabled,
            ApprovalRequired = approval,
            SafetyClass = approval ? AgentSafetyClass.Mutate : AgentSafetyClass.Read,
        };

    private static int RequireInt(AgentCommand command, string key)
    {
        if (!command.TryGetInt(key, out var value))
        {
            throw new InvalidOperationException($"Missing integer param '{key}'.");
        }

        return value;
    }

    private static byte RequireByte(AgentCommand command, string key) =>
        ParseByte(RequireRaw(command, key), key);

    private static byte? OptionalByte(AgentCommand command, string key)
    {
        var raw = command.Get(key);
        return string.IsNullOrWhiteSpace(raw) ? null : ParseByte(raw, key);
    }

    private static string RequireRaw(AgentCommand command, string key)
    {
        var raw = command.Get(key);
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException($"Missing param '{key}'.");
        }

        return raw;
    }

    private static byte ParseByte(string raw, string key)
    {
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && byte.TryParse(raw[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
        {
            return hex;
        }

        if (byte.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        throw new InvalidOperationException($"Param '{key}' must be a byte.");
    }
}
