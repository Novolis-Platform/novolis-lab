using System.Numerics;
using Novolis.Physics.Motion;

namespace SpaceflightHelm.Simulation;

internal static class HelmIntegrator
{
    public static void Step(
        HelmBodyState body,
        HelmDartDefinition craft,
        Vector3 forceBody,
        Vector3 torqueBody,
        double dtSeconds)
    {
        var rotation = Quaternion.Normalize(body.Orientation);
        var forceWorld = Vector3.Transform(forceBody, rotation);
        var accelWorld = forceWorld / (float)craft.MassKg;
        body.Velocity += accelWorld * (float)dtSeconds;
        body.Position += body.Velocity * (float)dtSeconds;

        var inertia = craft.InertiaDiagonalKgM2;
        var omega = body.AngularVelocityBody;
        var inertiaOmega = new Vector3(inertia.X * omega.X, inertia.Y * omega.Y, inertia.Z * omega.Z);
        var gyro = Vector3.Cross(omega, inertiaOmega);
        var angularAccel = new Vector3(
            inertia.X > 1e-6f ? (torqueBody.X - gyro.X) / inertia.X : 0f,
            inertia.Y > 1e-6f ? (torqueBody.Y - gyro.Y) / inertia.Y : 0f,
            inertia.Z > 1e-6f ? (torqueBody.Z - gyro.Z) / inertia.Z : 0f);
        body.AngularVelocityBody += angularAccel * (float)dtSeconds;
        body.Orientation = QuaternionAngularIntegration.IntegrateAngularVelocity(
            rotation,
            body.AngularVelocityBody,
            (float)dtSeconds);
    }
}
