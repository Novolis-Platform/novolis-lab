using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class LabMeasure
{
    public static LabMeasurements From(CadSession session)
    {
        var solids = CadTourSolids.Remaining(session.Document);
        var shell = Require(solids, "shell-port");
        var aftCap = Require(solids, "cap-aft");
        var forwardCap = Require(solids, "cap-forward");
        var slamBulkhead = Require(solids, "bulkhead-slam");
        var slidingBulkhead = Require(solids, "bulkhead-sliding");
        var irisBulkhead = Require(solids, "bulkhead-iris");
        var pump = Require(solids, "vacuum-pump-chamber");
        var bottle = Require(solids, "charge-bottle");
        var supply = Require(solids, "cabin-supply");
        var vacuumLine = Require(solids, "vacuum-line");
        var chargeLine = Require(solids, "charge-line");
        var regulator = Require(solids, "cabin-regulator");
        var capsule = Require(solids, "slam-accel-capsule");
        var pin = Require(solids, "slam-accel-pin-upper");
        var plunger = Require(solids, "slam-accel-plunger");
        var spring = Require(solids, "slam-accel-spring-00");
        var leaf = Require(solids, "slam-leaf");
        var magnet = Require(solids, "slam-magnet");
        var hingePin = Require(solids, SlamHinge.Name("upper", "pin"));
        var hingeBall = Require(solids, SlamHinge.Ball("upper", 0));
        var hingeSpring = Require(solids, SlamHinge.SpringBead("upper", 0));

        var shellBox = SealProbe.Bounds(shell);
        var innerRadius = Math.Max(Math.Abs(shellBox.Max.X), Math.Abs(shellBox.Min.X)) - RigSpec.Wall;
        var aftFace = SealProbe.Bounds(aftCap).Max.Z;
        var forwardFace = SealProbe.Bounds(forwardCap).Min.Z;
        var slamZ = MidZ(slamBulkhead);
        var slidingZ = MidZ(slidingBulkhead);
        var irisZ = MidZ(irisBulkhead);
        var area = Math.PI * innerRadius * innerRadius;

        var aftVolume = area * Math.Max(0.05, slamZ - aftFace);
        var cabinVolume = area * Math.Max(0.05, slidingZ - slamZ);
        var lockVolume = area * Math.Max(0.05, irisZ - slidingZ);
        var forwardVolume = area * Math.Max(0.05, forwardFace - irisZ);

        var rate = SpringRate(spring);
        var armedDeflection = AccelImport.Stroke + AccelImport.SpringCoils * (AccelImport.SpringPitchFired - AccelImport.SpringPitchArmed);

        var capsuleBox = SealProbe.Bounds(capsule);
        var capsuleOd = Math.Max(capsuleBox.Max.Y - capsuleBox.Min.Y, capsuleBox.Max.Z - capsuleBox.Min.Z);
        var leafHealth = MeshHealth.Measure(leaf);
        var leafBox = SealProbe.Bounds(leaf);
        var leafSize = leafBox.Max - leafBox.Min;
        var leafSpans = new[] { leafSize.X, leafSize.Y, leafSize.Z }.OrderByDescending(value => value).ToArray();
        var leafMass = leafHealth.VolumeM3 * RigSpec.SteelDensity;
        var leafArm = leafSpans[1] * 0.5;
        var magnetBox = SealProbe.Bounds(magnet);
        var magnetSize = magnetBox.Max - magnetBox.Min;
        var magnetArea = Math.Max(magnetSize.X, magnetSize.Z) * magnetSize.Y;

        var pinBox = SealProbe.Bounds(hingePin);
        var pinRadius = Math.Max(pinBox.Max.X - pinBox.Min.X, pinBox.Max.Z - pinBox.Min.Z) * 0.5;
        var ballBox = SealProbe.Bounds(hingeBall);
        var ballDiameter = Math.Max(ballBox.Max.X - ballBox.Min.X, Math.Max(ballBox.Max.Y - ballBox.Min.Y, ballBox.Max.Z - ballBox.Min.Z));
        var springBox = SealProbe.Bounds(hingeSpring);
        var springWire = Math.Max(springBox.Max.X - springBox.Min.X, Math.Max(springBox.Max.Y - springBox.Min.Y, springBox.Max.Z - springBox.Min.Z));
        var pinCenterX = (pinBox.Min.X + pinBox.Max.X) * 0.5;
        var pinCenterZ = (pinBox.Min.Z + pinBox.Max.Z) * 0.5;
        var springCenterX = (springBox.Min.X + springBox.Max.X) * 0.5;
        var springCenterZ = (springBox.Min.Z + springBox.Max.Z) * 0.5;
        var springMean = 2.0 * Math.Sqrt((springCenterX - pinCenterX) * (springCenterX - pinCenterX) + (springCenterZ - pinCenterZ) * (springCenterZ - pinCenterZ));
        var hingeRate = LabAir.TorsionRateNmPerRad(springWire, springMean, RigSpec.SlamHingeSpringCoils);
        var hingeCount = SlamHinge.Stations.Length;
        var hingeClose = hingeCount * hingeRate * (Math.PI * 0.5 + LabAir.HingePreloadRad);
        var hingeFriction = hingeCount * LabAir.BallBearingMu * LabAir.BearingPreloadN * pinRadius;

        return new LabMeasurements(
            innerRadius,
            aftVolume,
            cabinVolume,
            lockVolume,
            forwardVolume,
            MeshHealth.Measure(pump).VolumeM3,
            MeshHealth.Measure(bottle).VolumeM3,
            MeshHealth.Measure(supply).VolumeM3,
            LineArea(vacuumLine),
            LineArea(chargeLine),
            LineArea(regulator),
            RigSpec.SlamClearW * RigSpec.SlamClearH,
            RigSpec.SlidingClearW * RigSpec.SlidingClearH,
            Math.PI * RigSpec.IrisBoreRadius * RigSpec.IrisBoreRadius,
            Math.PI * capsuleOd * capsuleOd * 0.25,
            MeshHealth.Measure(capsule).VolumeM3 * 8500.0,
            MeshHealth.Measure(pin).VolumeM3 * RigSpec.SteelDensity,
            MeshHealth.Measure(plunger).VolumeM3 * RigSpec.SteelDensity,
            rate,
            rate * armedDeflection,
            leafMass,
            leafSpans[0] * leafSpans[1],
            leafMass * leafArm * leafArm / 3.0,
            leafArm,
            magnetArea,
            LabAir.MagnetHoldPa * magnetArea,
            hingeCount,
            pinRadius,
            ballDiameter,
            springWire,
            springMean,
            hingeRate,
            hingeClose,
            hingeFriction);
    }

    private static CadTourSolid Require(IReadOnlyList<CadTourSolid> solids, string name) =>
        SealProbe.Find(solids, name) ?? throw new InvalidOperationException("Laboratory measurement is missing " + name + ".");

    private static double MidZ(CadTourSolid solid)
    {
        var box = SealProbe.Bounds(solid);
        return (box.Min.Z + box.Max.Z) * 0.5;
    }

    private static double SpringRate(CadTourSolid spring)
    {
        var box = SealProbe.Bounds(spring);
        var centerY = (box.Min.Y + box.Max.Y) * 0.5;
        var centerZ = (box.Min.Z + box.Max.Z) * 0.5;
        var minR = double.MaxValue;
        var maxR = 0.0;
        foreach (var vertex in spring.Vertices)
        {
            var dy = vertex.Y - centerY;
            var dz = vertex.Z - centerZ;
            var radius = Math.Sqrt(dy * dy + dz * dz);
            minR = Math.Min(minR, radius);
            maxR = Math.Max(maxR, radius);
        }

        var wire = Math.Max(0.0004, maxR - minR);
        var mean = Math.Max(wire * 2.0, maxR + minR);
        return LabAir.HelicalRateNPerM(wire, mean, AccelImport.SpringCoils);
    }

    private static double LineArea(CadTourSolid solid)
    {
        var box = SealProbe.Bounds(solid);
        var size = box.Max - box.Min;
        var length = Math.Max(size.X, Math.Max(size.Y, size.Z));
        var outer = new[] { size.X, size.Y, size.Z }.Where(value => value < length - 1e-4).DefaultIfEmpty(size.X).Max();
        var volume = MeshHealth.Measure(solid).VolumeM3;
        var innerSq = outer * outer - 4.0 * volume / (Math.PI * Math.Max(length, 1e-4));
        var inner = Math.Sqrt(Math.Max(innerSq, 1e-8));
        return Math.PI * inner * inner * 0.25;
    }
}
