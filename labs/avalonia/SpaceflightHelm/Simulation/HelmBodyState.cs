using System.Numerics;

namespace SpaceflightHelm.Simulation;

internal sealed class HelmBodyState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Quaternion Orientation = Quaternion.Identity;
    public Vector3 AngularVelocityBody;
}
