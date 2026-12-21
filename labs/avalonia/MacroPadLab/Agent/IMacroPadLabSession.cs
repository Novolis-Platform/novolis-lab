using Novolis.Agent.Core;
using Novolis.Agent.Surface;

namespace MacroPadLab.Agent;

[AgentSurface("macropadlab",
    HttpPort = 18801,
    TcpPort = 18802,
    EnableEnv = "NOVOLIS_MACROPAD_SESSION",
    MarkerPrefix = "novolis-macropad-session",
    Description = "FeiMa F_K16 macro pad configurator — read, stage, write, lighting, LEDs, macros.")]
[AgentAction("pad.refresh", Summary = "Rescan HID and auto-read the exact 6D7D:DCFC F_K16", Capability = "pad.read", SafetyClass = "mutate")]
[AgentAction("pad.read", Summary = "Read the factory action table, lighting, LED map, and macros", Capability = "pad.read", SafetyClass = "read", Idempotency = "repeatable")]
[AgentAction("pad.select", Summary = "Select one of the 25 action slots", Params = "slot|0-24", Capability = "pad.read", SafetyClass = "mutate")]
[AgentAction("pad.stageEveryday", Summary = "Stage the everyday numpad map without writing flash", Capability = "pad.mutate", SafetyClass = "mutate")]
[AgentAction("pad.stageSafe", Summary = "Stage the F13–F24 safe testing map without writing flash", Capability = "pad.mutate", SafetyClass = "mutate")]
[AgentAction("pad.setAction", Summary = "Stage one slot from type and two parameter bytes", Params = "slot; type; p1; p2", Capability = "pad.mutate", SafetyClass = "mutate")]
[AgentAction("pad.writeSelected", Summary = "Write the selected slot to flash and read it back", Capability = "pad.flash", SafetyClass = "mutate", ApprovalRequired = true, EffectPreview = "Writes one F_K16 action slot to flash.")]
[AgentAction("pad.writeStaged", Summary = "Write every staged action to flash and read them back", Capability = "pad.flash", SafetyClass = "mutate", ApprovalRequired = true, EffectPreview = "Writes the staged F_K16 action table to flash.")]
[AgentAction("pad.readLighting", Summary = "Read the factory lighting effect", Capability = "pad.read", SafetyClass = "read", Idempotency = "repeatable")]
[AgentAction("pad.writeLighting", Summary = "Write lighting mode, brightness, speed, and RGB", Params = "mode?; brightness?; speed?; red?; green?; blue?", Capability = "pad.flash", SafetyClass = "mutate", ApprovalRequired = true, EffectPreview = "Writes F_K16 lighting to flash.")]
[AgentAction("pad.setLed", Summary = "Stage one per-key LED color", Params = "key|0-15; red; green; blue", Capability = "pad.mutate", SafetyClass = "mutate")]
[AgentAction("pad.writeLeds", Summary = "Write the 16-key LED map and read it back", Capability = "pad.flash", SafetyClass = "mutate", ApprovalRequired = true, EffectPreview = "Writes the F_K16 per-key LED map to flash.")]
[AgentAction("pad.sos", Summary = "Blink SOS as blue blue blue, red red red, blue blue blue", Capability = "pad.flash", SafetyClass = "mutate", ApprovalRequired = true, EffectPreview = "Blinks SOS on the F_K16 LED map, then restores the previous colors.")]
[AgentAction("pad.stageMacro", Summary = "Stage one macro slot from press/release lines", Params = "slot|0-15; events", Capability = "pad.mutate", SafetyClass = "mutate")]
[AgentAction("pad.writeMacros", Summary = "Write staged macro tables and read them back", Capability = "pad.flash", SafetyClass = "mutate", ApprovalRequired = true, EffectPreview = "Writes F_K16 macro tables to flash.")]
[AgentAction("pad.verify", Summary = "Read the live pad and report whether configuration is complete", Capability = "pad.read", SafetyClass = "read", Idempotency = "repeatable")]
public interface IMacroPadLabSession : IAgentHost;
