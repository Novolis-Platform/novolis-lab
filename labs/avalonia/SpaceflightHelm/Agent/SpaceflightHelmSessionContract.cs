using Novolis.Agent.Surface;

namespace SpaceflightHelm.Agent;

public static class SpaceflightHelmSessionContract
{
    public static AgentSurfaceDefinition Definition { get; } =
        AgentSurfaceDefinition.From<ISpaceflightHelmSession>();
}
