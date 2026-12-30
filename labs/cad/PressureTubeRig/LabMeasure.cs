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
        var capsule = SealProbe.Find(solids, "slam-emergency-capsule") ?? Require(solids, "slam-accel-capsule");
        var pin = Require(solids, "slam-accel-pin-upper");
        var nutPin = Require(solids, "slam-accel-sear-nut-pin");
        var sear = Require(solids, "slam-accel-sear");
        var trigger = Require(solids, "slam-accel-trigger");
        var plunger = Require(solids, "slam-accel-plunger");
        var accelSpring = Require(solids, "slam-accel-spring-00");
        var spring = SealProbe.Find(solids, "slam-emergency-spring-00") ?? accelSpring;
        var emergencyPlunger = SealProbe.Find(solids, "slam-emergency-plunger");
        var emergencyStroke = emergencyPlunger is null
            ? AccelImport.Stroke
            : Math.Max(emergencyPlunger.Vertices.Max(vertex => vertex.X) - emergencyPlunger.Vertices.Min(vertex => vertex.X),
                Math.Max(emergencyPlunger.Vertices.Max(vertex => vertex.Y) - emergencyPlunger.Vertices.Min(vertex => vertex.Y),
                    emergencyPlunger.Vertices.Max(vertex => vertex.Z) - emergencyPlunger.Vertices.Min(vertex => vertex.Z)));
        var leaf = Require(solids, "slam-leaf");
        var magnet = Require(solids, "slam-magnet");
        var hingePin = Require(solids, SlamHinge.Name("upper", "pin"));
        var hingeBall = Require(solids, SlamHinge.Ball("upper", 0));
        var hingeSpring = Require(solids, SlamHinge.SpringBead("upper", 0));
        var shell = Require(solids, "hinged-shell-port");
        var innerRadius = RadiusAbout(shell, RigSpec.HingedOriginX) - RigSpec.Wall;
        var accelRate = SpringRate(accelSpring);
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
        var gasketTop = Require(solids, "slam-gasket-top");
        var gasketBox = SealProbe.Bounds(gasketTop);
        var gasketBand = Math.Max(1e-4, gasketBox.Max.Y - gasketBox.Min.Y);
        var gasketThick = Math.Max(1e-4, gasketBox.Max.Z - gasketBox.Min.Z);
        var gasketLand = 2.0 * (RigSpec.SlamClearW + RigSpec.SlamClearH) * gasketBand;
        var gasketStrain = RigSpec.GasketSqueezeM / gasketThick;
        var gasketCrush = RigSpec.GasketModulusMPa * 1_000_000.0 * gasketStrain * gasketLand * leafArm;
        var dogPin = Require(solids, "slam-dog-tl-pin");
        var dogPinBox = SealProbe.Bounds(dogPin);
        var dogPinRadius = Math.Max(dogPinBox.Max.X - dogPinBox.Min.X, dogPinBox.Max.Y - dogPinBox.Min.Y) * 0.5;
        var dogPinArea = Math.PI * dogPinRadius * dogPinRadius;
        var dogShearPa = LabAir.DogPinWorkingFactor * 0.577 * RigSpec.SteelYieldMPa * 1_000_000.0;
        var dogTorque = 4.0 * dogShearPa * dogPinArea * leafArm;
        var dogContact = new[] { "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br" }
            .Select(name => Require(solids, name))
            .All(dog => SealProbe.MeshGap(leaf, dog) <= LabAir.IrisSteelContactM);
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
        var searRelease = LabAir.SearFriction * (accelRate * armedDeflection) / Math.Max(nutAdvantage, 1e-6) / Math.Max(triggerAdvantage, 1e-6)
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
            emergencyStroke,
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
            hingeFriction,
            gasketCrush,
            gasketLand,
            dogTorque,
            dogPinRadius,
            dogContact,
            SlideHardware.Measure(solids),
            IrisHardware.Measure(solids),
            IrisPressure.Measure(solids));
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
        var paths = new List<SealPath>();
        foreach (var seat in SealProbe.Named(solids, "slam-gasket"))
        {
            paths.Add(TraceGasket(leaf, seat));
        }

        return FromPath(SealProbe.Combine(paths));
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) SlidingLeak(IReadOnlyList<CadTourSolid> solids)
    {
        var port = Require(solids, "slide-leaf-port");
        var starboard = Require(solids, "slide-leaf-starboard");
        var paths = new List<SealPath>();
        foreach (var seat in SealProbe.Named(solids, "slide-gasket"))
        {
            var leaf = seat.Name.Contains("starboard", StringComparison.OrdinalIgnoreCase) ? starboard
                : seat.Name.Contains("port", StringComparison.OrdinalIgnoreCase) ? port
                : null;
            if (leaf is not null)
            {
                paths.Add(TraceGasket(leaf, seat));
                continue;
            }

            paths.Add(TraceGasket(port, seat));
            paths.Add(TraceGasket(starboard, seat));
        }

        paths.Add(TraceMeeting(port, starboard));
        return FromPath(SealProbe.Combine(paths));
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) IrisLeak(IReadOnlyList<CadTourSolid> solids)
    {
        var leaves = IrisPlate.SortedLeaves(solids);
        var paths = new List<SealPath>();
        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        if (leaves.Count >= 2)
        {
            for (var i = 0; i < leaves.Count; i++)
            {
                var a = leaves[i];
                var b = leaves[(i + 1) % leaves.Count];
                var gasket = solids.FirstOrDefault(solid =>
                    string.Equals(solid.Name, "iris-petal-gasket-" + i.ToString("00"), StringComparison.OrdinalIgnoreCase));
                if (gasket is not null)
                {
                    foreach (var leaf in new[] { a, b })
                    {
                        var contact = leaf.Vertices
                            .Where(vertex => SealProbe.Distance(vertex, gasket) <= 0.0025f)
                            .OrderBy(vertex => Radius(vertex, center))
                            .ToArray();
                        if (contact.Length >= 2)
                            paths.Add(SealProbe.Trace(contact, leaf, gasket));
                    }

                    continue;
                }

                var joint = a.Vertices
                    .Select(vertex => (Vertex: vertex, Gap: SealProbe.Distance(vertex, b)))
                    .Where(item => item.Gap < 0.020f)
                    .OrderBy(item => Angle(item.Vertex, center))
                    .Select(item => item.Vertex)
                    .ToArray();
                if (joint.Length >= 2)
                    paths.Add(SealProbe.Trace(joint, a, b));
                else
                {
                    var aa = Angle(Centroid(a), center);
                    var ba = Angle(Centroid(b), center);
                    var mid = MathF.Atan2(MathF.Sin(aa) + MathF.Sin(ba), MathF.Cos(aa) + MathF.Cos(ba));
                    var inner = center + new Vector3(MathF.Cos(mid) * 0.04f, MathF.Sin(mid) * 0.04f, 0f);
                    var outer = center + new Vector3(MathF.Cos(mid) * RigSpec.IrisHousingRadius, MathF.Sin(mid) * RigSpec.IrisHousingRadius, 0f);
                    inner.Z = 0.5f * (SealProbe.Bounds(a).Min.Z + SealProbe.Bounds(a).Max.Z);
                    outer.Z = inner.Z;
                    paths.Add(SealProbe.Trace(SealProbe.LineStations(inner, outer, 20), a, b));
                }
            }
        }

        var housing = solids.FirstOrDefault(solid => solid.Name.Contains("iris-housing-gasket", StringComparison.OrdinalIgnoreCase));
        var adapter = solids.FirstOrDefault(solid => solid.Name == "iris-adapter");
        if (housing is not null)
        {
            foreach (var leaf in leaves)
            {
                var maxR = leaf.Vertices.Max(vertex => Radius(vertex, center));
                var z = 0.5f * (SealProbe.Bounds(leaf).Min.Z + SealProbe.Bounds(leaf).Max.Z);
                var rim = leaf.Vertices.Where(vertex => Radius(vertex, center) > maxR - 0.020f).ToArray();
                if (rim.Length >= 2)
                {
                    var origin = Angle(rim[0], center);
                    var angles = rim.Select(vertex => Unwrap(Angle(vertex, center) - origin)).OrderBy(value => value).ToArray();
                    var outer = new Vector3[17];
                    for (var i = 0; i < outer.Length; i++)
                    {
                        var angle = origin + angles[0] + (angles[^1] - angles[0]) * i / (outer.Length - 1);
                        outer[i] = new Vector3(center.X + MathF.Cos(angle) * maxR, center.Y + MathF.Sin(angle) * maxR, z);
                    }

                    paths.Add(SealProbe.Trace(outer, leaf, housing));
                }
            }

            if (adapter is not null)
            {
                var gasketBox = SealProbe.Bounds(housing);
                var adapterInner = adapter.Vertices.Min(vertex =>
                    MathF.Sqrt((vertex.X - center.X) * (vertex.X - center.X) + (vertex.Y - center.Y) * (vertex.Y - center.Y)));
                var stations = SealProbe.CircleStations(
                    new Vector3(center.X, center.Y, 0.5f * (gasketBox.Min.Z + gasketBox.Max.Z)),
                    adapterInner,
                    64);
                paths.Add(SealProbe.Trace(stations, housing, adapter));
            }
        }
        else
        {
            var seals = solids.Where(solid =>
                solid.Name.Contains("frame-seal-primary", StringComparison.OrdinalIgnoreCase)
                || solid.Name.Contains("housing-seal-seat", StringComparison.OrdinalIgnoreCase)
                || solid.Name.Contains("bulkhead-seat-annulus", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (seals.Length == 0 && adapter is not null)
                seals = [adapter];

            foreach (var seal in seals)
            {
                foreach (var leaf in leaves)
                {
                    var z = 0.5f * (SealProbe.Bounds(leaf).Min.Z + SealProbe.Bounds(leaf).Max.Z);
                    var outer = leaf.Vertices
                        .Select(vertex => (Vertex: vertex, Radius: MathF.Sqrt((vertex.X - center.X) * (vertex.X - center.X) + (vertex.Y - center.Y) * (vertex.Y - center.Y))))
                        .Where(item => item.Radius > RigSpec.IrisHousingRadius - 0.20f)
                        .OrderBy(item => Angle(item.Vertex, center))
                        .Select(item => new Vector3(item.Vertex.X, item.Vertex.Y, z))
                        .ToArray();
                    if (outer.Length >= 2)
                        paths.Add(SealProbe.Trace(outer, leaf, seal));
                }
            }
        }

        return FromPath(SealProbe.Combine(paths));
    }

    private static SealPath TraceMeeting(CadTourSolid port, CadTourSolid starboard)
    {
        var portBox = SealProbe.Bounds(port);
        var starBox = SealProbe.Bounds(starboard);
        var meetX = 0.5f * (portBox.Max.X + starBox.Min.X);
        var y0 = MathF.Max(portBox.Min.Y, starBox.Min.Y);
        var y1 = MathF.Min(portBox.Max.Y, starBox.Max.Y);
        var z0 = MathF.Max(portBox.Min.Z, starBox.Min.Z);
        var z1 = MathF.Min(portBox.Max.Z, starBox.Max.Z);
        var stations = new List<Vector3>();
        const int along = 32;
        const int through = 9;
        for (var i = 0; i < along; i++)
        {
            var y = y0 + (y1 - y0) * i / (along - 1);
            var best = new Vector3(meetX, y, 0.5f * (z0 + z1));
            var bestGap = float.PositiveInfinity;
            for (var j = 0; j < through; j++)
            {
                var z = z0 + (z1 - z0) * j / (through - 1);
                var station = new Vector3(meetX, y, z);
                var gap = SealProbe.FacingGap(station, port, starboard);
                if (gap >= bestGap)
                    continue;
                bestGap = gap;
                best = station;
            }

            stations.Add(best);
        }

        return SealProbe.Trace(stations, port, starboard);
    }

    private static SealPath TraceGasket(CadTourSolid leaf, CadTourSolid seat)
    {
        var box = SealProbe.Bounds(seat);
        var leafBox = SealProbe.Bounds(leaf);
        var mid = (box.Min + box.Max) * 0.5f;
        var leafMidZ = 0.5f * (leafBox.Min.Z + leafBox.Max.Z);
        var faceZ = leafMidZ >= mid.Z ? box.Max.Z : box.Min.Z;
        var stations = box.Max.X - box.Min.X >= box.Max.Y - box.Min.Y
            ? SealProbe.LineStations(new Vector3(box.Min.X, mid.Y, faceZ), new Vector3(box.Max.X, mid.Y, faceZ), 24)
            : SealProbe.LineStations(new Vector3(mid.X, box.Min.Y, faceZ), new Vector3(mid.X, box.Max.Y, faceZ), 24);
        return SealProbe.Trace(stations, leaf, seat);
    }

    private static (double GapM, double OpenGapM, double PerimeterM, double AreaM2) FromPath(SealPath path) =>
        (path.MaxGapM, path.OpenGapM, path.PerimeterM, path.AreaM2);

    private static Vector3 Centroid(CadTourSolid solid) =>
        solid.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex) / solid.Vertices.Length;

    private static float Angle(Vector3 point, Vector3 center) =>
        MathF.Atan2(point.Y - center.Y, point.X - center.X);

    private static float Radius(Vector3 point, Vector3 center)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static float Unwrap(float angle)
    {
        while (angle > MathF.PI)
            angle -= MathF.Tau;
        while (angle < -MathF.PI)
            angle += MathF.Tau;
        return angle;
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
        var coils = spring.Name.StartsWith("slam-emergency-spring", StringComparison.OrdinalIgnoreCase)
            ? RigSpec.SlamEmergencySpringCoils
            : AccelImport.SpringCoils;
        return LabAir.HelicalRateNPerM(wire, mean, coils);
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
