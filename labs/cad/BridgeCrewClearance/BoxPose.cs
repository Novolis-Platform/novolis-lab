using System.Numerics;

namespace BridgeCrewClearance;

internal readonly record struct BoxPose(string Name, Vector3 Center, Vector3 Half)
{
    public float Top => Center.Y + Half.Y;

    public float Bottom => Center.Y - Half.Y;
}
