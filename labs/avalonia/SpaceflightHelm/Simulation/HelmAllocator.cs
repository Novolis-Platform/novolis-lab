using System.Numerics;

namespace SpaceflightHelm.Simulation;

internal static class HelmAllocator
{
    public static void Allocate(
        HelmDartDefinition craft,
        Vector3 requestedForceBody,
        Vector3 requestedTorqueBody,
        double engineRequestN,
        Span<double> thrustsN,
        out Vector3 deliveredForceBody,
        out Vector3 deliveredTorqueBody,
        out double engineDeliveredN)
    {
        var count = craft.Thrusters.Count;
        if (thrustsN.Length < count)
            throw new ArgumentException("Thrust buffer is too small.", nameof(thrustsN));

        thrustsN[..count].Clear();
        var demand = new double[6];
        demand[0] = requestedForceBody.X;
        demand[1] = requestedForceBody.Y;
        demand[2] = requestedForceBody.Z;
        demand[3] = requestedTorqueBody.X;
        demand[4] = requestedTorqueBody.Y;
        demand[5] = requestedTorqueBody.Z;

        var engineIndex = -1;
        for (var i = 0; i < count; i++)
        {
            if (!craft.Thrusters[i].IsMainEngine)
                continue;
            engineIndex = i;
            var engine = Math.Clamp(engineRequestN, 0, craft.Thrusters[i].MaxThrustN);
            thrustsN[i] = engine;
            Subtract(demand, Wrench(craft, i), engine);
            break;
        }

        for (var iter = 0; iter < 10; iter++)
        {
            for (var i = 0; i < count; i++)
            {
                if (i == engineIndex)
                    continue;
                var wrench = Wrench(craft, i);
                var denom = Dot(wrench, wrench);
                if (denom < 1e-12)
                    continue;
                var delta = Dot(demand, wrench) / denom;
                var next = Math.Clamp(thrustsN[i] + delta, 0, craft.Thrusters[i].MaxThrustN);
                var applied = next - thrustsN[i];
                thrustsN[i] = next;
                Subtract(demand, wrench, applied);
            }
        }

        deliveredForceBody = Vector3.Zero;
        deliveredTorqueBody = Vector3.Zero;
        engineDeliveredN = engineIndex >= 0 ? thrustsN[engineIndex] : 0;
        for (var i = 0; i < count; i++)
        {
            var t = (float)thrustsN[i];
            var dir = Vector3.Normalize(craft.Thrusters[i].ForceDirectionBody);
            var force = dir * t;
            deliveredForceBody += force;
            deliveredTorqueBody += Vector3.Cross(craft.Thrusters[i].PositionBody - craft.CenterOfMassBody, force);
        }
    }

    private static double[] Wrench(HelmDartDefinition craft, int index)
    {
        var thruster = craft.Thrusters[index];
        var dir = Vector3.Normalize(thruster.ForceDirectionBody);
        var torque = Vector3.Cross(thruster.PositionBody - craft.CenterOfMassBody, dir);
        return [dir.X, dir.Y, dir.Z, torque.X, torque.Y, torque.Z];
    }

    private static double Dot(double[] demand, double[] wrench)
    {
        var sum = 0.0;
        for (var i = 0; i < 6; i++)
            sum += demand[i] * wrench[i];
        return sum;
    }

    private static void Subtract(double[] demand, double[] wrench, double thrust)
    {
        for (var i = 0; i < 6; i++)
            demand[i] -= wrench[i] * thrust;
    }
}
