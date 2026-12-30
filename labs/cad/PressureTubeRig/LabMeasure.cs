using System.Numerics;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class LabMeasure
{
    public static LabMeasurements From(CadSession session)
    {
        var solids = CadTourSolids.Remaining(session.Document);
        var hinged = MeasureTube(solids, "hinged", RigSpec.HingedOriginX, "bulkhead-slam", RigSpec.SlamClearW * RigSpec.SlamClearH, SlamLeak(solids));
        var sliding = MeasureTube(solids, "sliding", RigSpec.SlidingOriginX, "bulkhead-sliding", RigSpec.SlidingClearW * RigSpec.SlidingClearH, SlidingLeak(solids));
        var iris = MeasureTube(solids, "iris", RigSpec.IrisOriginX, "bulkhead-iris", Math.PI * RigSpec.IrisBoreRadius * RigSpec.IrisBoreRadius, IrisLeak(solids));
        var capsule = Require(solids, "slam-accel-capsule");
        var pin = Require(solids, "slam-accel-pin-upper");
        var nutPin = Require(solids, "slam-accel-sear-nut-pin");
        var sear = Require(solids, "slam-accel-sear");
        var trigger = Require(solids, "slam-accel-trigger");
        var plunger = Require(solids, "slam-accel-plunger");
        var spring = Require(solids, "slam-accel-spring-00");
        var leaf = Require(solids, "slam-leaf");
        var magnet = Require(solids, "slam-magnet");
        var hingePin = Require(solids, SlamHinge.Name("upper", "pin"));
        var hingeBall = Require(solids, SlamHinge.Ball("upper", 0));
        var hingeSpring = Require(solids, SlamHinge.SpringBead("upper", 0));
        var shell = Require(solids, "hinged-shell-port");
        var innerRadius = RadiusAbout(shell, RigSpec.HingedOriginX) - RigSpec.Wall;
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
        var nutPinBox = SealProbe.Bounds(nutPin);
        var searBox = SealProbe.Bounds(sear);
        var triggerBox = SealProbe.Bounds(trigger);
        var nutPinCenter = (nutPinBox.Min + nutPinBox.Max) * 0.5f;
        var searCenter = (searBox.Min + searBox.Max) * 0.5f;
        var searHalf = Math.Min(searBox.Max.X - searBox.Min.X, Math.Min(searBox.Max.Y - searBox.Min.Y, searBox.Max.Z - searBox.Min.Z)) * 0.5f;
        var measuredNutSearArm = Math.Max(0.0, Vector3.Distance(nutPinCenter, searCenter) - searHalf);
        var measuredTriggerPull = Math.Max(triggerBox.Max.X - triggerBox.Min.X, Math.Max(triggerBox.Max.Y - triggerBox.Min.Y, triggerBox.Max.Z - triggerBox.Min.Z));
        var nutAdvantage = measuredNutSearArm / AccelImport.NutNotchArm;
        var triggerAdvantage = measuredTriggerPull / AccelImport.TriggerSearArm;
        var searRelease = LabAir.SearFriction * (rate * armedDeflection) / Math.Max(nutAdvantage, 1e-6) / Math.Max(triggerAdvantage, 1e-6)
                          + LabAir.TriggerReturnN;

        return new LabMeasurements(
            innerRadius,
            hinged,
            sliding,
            iris,
            hinged.FaultVolumeM3,
            hinged.ProtectedVolumeM3,
            hinged.PumpDisplacementM3,
            hinged.ChargeBottleVolumeM3,
            hinged.SupplyVolumeM3,
            hinged.VacuumLineAreaM2,
            hinged.ChargeLineAreaM2,
            hinged.RegulatorAreaM2,
            hinged.OpeningAreaM2,
            Math.PI * capsuleOd * capsuleOd * 0.25,
            MeshHealth.Measure(capsule).VolumeM3 * 8500.0,
            MeshHealth.Measure(pin).VolumeM3 * RigSpec.SteelDensity,
            MeshHealth.Measure(plunger).VolumeM3 * RigSpec.SteelDensity,
            rate,
            rate * armedDeflection,
            nutAdvantage,
            triggerAdvantage,
            searRelease,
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

    private static TubePlant MeasureTube(
        IReadOnlyList<CadTourSolid> solids,
        string id,
        float originX,
        string bulkheadName,
        double openingArea,
        (double GapM, double OpenGapM, double PerimeterM, double AreaM2) leak)
    {
        var shell = Require(solids, id + "-shell-port");
        var aftCap = Require(solids, id + "-cap-aft");
        var forwardCap = Require(solids, id + "-cap-forward");
        var bulkhead = Require(solids, bulkheadName);
        var pump = Require(solids, id + "-vacuum-pump-chamber");
        var bottle = Require(solids, id + "-charge-bottle");
        var supply = Require(solids, id + "-cabin-supply");
        var vacuumLine = Require(solids, id + "-vacuum-line");
        var chargeLine = Require(solids, id + "-charge-line");
        var regulator = Require(solids, id + "-cabin-regulator");
        var innerRadius = RadiusAbout(shell, originX) - RigSpec.Wall;
        var area = Math.PI * innerRadius * innerRadius;
        var aftFace = SealProbe.Bounds(aftCap).Max.Z;
        var forwardFace = SealProbe.Bounds(forwardCap).Min.Z;
        var station = MidZ(bulkhead);
        return new TubePlant(
            id,
            area * Math.Max(0.05, station - aftFace),
            area * Math.Max(0.05, forwardFace - station),
            MeshHealth.Measure(pump).VolumeM3,
            MeshHealth.Measure(bottle).VolumeM3,
            MeshHealth.Measure(supply).VolumeM3,
            LineArea(vacuumLine),
            LineArea(chargeLine),
            LineArea(regulator),
            openingArea,
            leak.GapM,
            leak.OpenGapM,
            leak.PerimeterM,
            leak.AreaM2);
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) SlamLeak(IReadOnlyList<CadTourSolid> solids)
    {
        var leaf = Require(solids, "slam-leaf");
        var gaps = SealProbe.Named(solids, "slam-gasket").Select(seat => SealProbe.Measure(leaf, seat)).ToArray();
        var gap = gaps.Length == 0 ? 0.012 : gaps.Max(item => item.GapM);
        var perimeter = 2.0 * (RigSpec.SlamClearW + RigSpec.SlamClearH);
        return LeakFromGap(gap, perimeter);
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) SlidingLeak(IReadOnlyList<CadTourSolid> solids)
    {
        var port = Require(solids, "slide-leaf-port");
        var starboard = Require(solids, "slide-leaf-starboard");
        var seatPort = Require(solids, "slide-seat-port");
        var seatStarboard = Require(solids, "slide-seat-starboard");
        var gap = new[]
        {
            SealProbe.Measure(port, seatPort).GapM,
            SealProbe.Measure(starboard, seatStarboard).GapM,
            SealProbe.Measure(port, starboard).GapM,
        }.Max();
        var perimeter = 2.0 * (RigSpec.SlidingClearW + RigSpec.SlidingClearH) + RigSpec.SlidingClearH;
        return LeakFromGap(gap, perimeter);
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) IrisLeak(IReadOnlyList<CadTourSolid> solids)
    {
        var leaves = solids.Where(solid =>
            solid.Name.Contains("leaves/leaf", StringComparison.OrdinalIgnoreCase)
            || solid.Name.Contains("/leaf-", StringComparison.OrdinalIgnoreCase)).ToArray();
        var gap = 0.0;
        if (leaves.Length >= 2)
        {
            for (var i = 0; i < Math.Min(leaves.Length, 24); i++)
            {
                var a = SealProbe.Bounds(leaves[i]);
                var b = SealProbe.Bounds(leaves[(i + 1) % Math.Min(leaves.Length, 24)]);
                var dx = Math.Max(0.0, Math.Max(a.Min.X - b.Max.X, b.Min.X - a.Max.X));
                var dy = Math.Max(0.0, Math.Max(a.Min.Y - b.Max.Y, b.Min.Y - a.Max.Y));
                gap = Math.Max(gap, Math.Sqrt(dx * dx + dy * dy));
            }
        }

        return LeakFromGap(gap, 2.0 * Math.PI * RigSpec.IrisBoreRadius);
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) LeakFromGap(double gapM, double perimeterM)
    {
        var open = Math.Max(0.0, gapM - RigSpec.GasketSqueezeM);
        return (gapM, open, perimeterM, perimeterM * open);
    }

    private static CadTourSolid Require(IReadOnlyList<CadTourSolid> solids, string name) =>
        SealProbe.Find(solids, name) ?? throw new InvalidOperationException("Laboratory measurement is missing " + name + ".");

    private static double RadiusAbout(CadTourSolid solid, float originX)
    {
        var radius = 0.0;
        foreach (var vertex in solid.Vertices)
            radius = Math.Max(radius, Math.Abs(vertex.X - originX));
        return radius;
    }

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
