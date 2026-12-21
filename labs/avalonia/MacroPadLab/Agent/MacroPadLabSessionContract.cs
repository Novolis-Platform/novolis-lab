using Novolis.Agent.Surface;

namespace MacroPadLab.Agent;

internal static class MacroPadLabSessionContract
{
    public static AgentSurfaceDefinition Definition { get; } =
        AgentSurfaceDefinition.From<IMacroPadLabSession>();
}
