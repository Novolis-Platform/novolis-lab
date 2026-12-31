using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class AirlockProof
{
    public static IReadOnlyList<AirlockFinding> Run(CadSession session, LabResult lab)
    {
        var solids = CadTourSolids.Remaining(session.Document);
        var findings = new List<AirlockFinding>();
        findings.AddRange(ProveSlam(solids, lab));
        findings.Add(ProveSlamTrip(session, lab));
        findings.Add(ProveSlamSwing(session, lab));
        findings.AddRange(ProveSliding(solids, lab));
        findings.AddRange(ProveIris(session.Document, solids, lab));
        findings.AddRange(IrisLoadPath.Screen(lab.Measurements.IrisHardware, lab.Measurements.IrisPressure, lab));
        findings.Add(ProveIrisDrive(lab));
        findings.Add(ProveWalkwayLeak(solids));
        findings.Add(ProveLabPlant(lab));
        findings.Add(ProveIsolation(lab.Hinged, "slam-isolation", "slam-shut", "Inside isolation after the 1 atm hold"));
        findings.Add(ProveIsolation(lab.Sliding, "slide-isolation", "double-sliding", "Inside isolation after the 1 atm hold"));
        findings.Add(ProveIsolation(lab.Iris, "iris-isolation", "iris", "Inside isolation after the 1 atm hold"));
        findings.Add(ProveLeak(lab.Hinged, "slam-leak", "slam-shut"));
        findings.Add(ProveLeak(lab.Sliding, "slide-leak", "double-sliding"));
        findings.Add(ProveLeak(lab.Iris, "iris-leak", "iris"));
        findings.Add(ProveHinges(solids, lab));
        findings.Add(ProveWitness());
        return findings;
    }

    private static IEnumerable<AirlockFinding> ProveSlam(IReadOnlyList<CadTourSolid> solids, LabResult lab)
    {
        var leaf = SealProbe.Find(solids, "slam-leaf");
        var bulkhead = SealProbe.Find(solids, "bulkhead-slam");
        if (leaf is null || bulkhead is null)
        {
            yield return Fail("slam-mesh", "slam-shut", "Slam-shut meshes", "Slam leaf or bulkhead mesh is missing.");
            yield break;
        }

        var health = MeshHealth.Measure(leaf);
        yield return Finding("slam-mesh", "slam-shut", "Slam leaf mesh", health.Ok, health.Detail);

        var gasket = SealProbe.Named(solids, "slam-gasket");
        if (gasket.Count == 0)
        {
            yield return Fail("slam-gasket", "slam-shut", "Slam gasket", "No slam gasket solids were found.");
        }
        else
        {
            var gaps = gasket.Select(seat => SealProbe.Measure(leaf, seat)).ToArray();
            var closed = gaps.All(gap => gap.Contact);
            yield return Finding(
                "slam-gasket",
                "slam-shut",
                "Slam gasket contact",
                closed,
                string.Join(" ", gaps.Select(gap => gap.Detail)));
        }

        var opening = new Vector3(0f, RigSpec.WalkwayTop + RigSpec.SlamClearH * 0.5f, RigSpec.SlamStationZ);
        var land = SealProbe.Land(leaf, RigSpec.SlamClearW, RigSpec.SlamClearH, opening);
        yield return Finding(
            "slam-land",
            "slam-shut",
            "Slam leaf land",
            land >= 0.020f,
            $"Measured land around the 1.00 × 1.90 m opening is {land * 1000f:0.0} mm.");

        foreach (var load in Loads(lab.Hinged))
            yield return PlateFinding("slam", "slam-shut", leaf, load.KPa, load.Name);

        var dogs = new[] { "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br" }
            .Count(name => SealProbe.Find(solids, name) is not null);
        yield return Finding(
            "slam-dogs",
            "slam-shut",
            "Slam dogs",
            dogs == 4,
            dogs == 4 ? "Four dogs are present on the closed leaf." : $"Only {dogs} of 4 slam dogs are present.");

        var capsule = SealProbe.Find(solids, "slam-accel-capsule");
        var cylinder = SealProbe.Find(solids, "slam-accel-cylinder");
        var spring = SealProbe.Find(solids, "slam-accel-spring-00");
        var pin = SealProbe.Find(solids, "slam-accel-pin-upper");
        var nut = SealProbe.Find(solids, "slam-accel-sear-nut");
        var sear = SealProbe.Find(solids, "slam-accel-sear");
        var trigger = SealProbe.Find(solids, "slam-accel-trigger");
        var plunger = SealProbe.Find(solids, "slam-accel-plunger-head");
        var magnet = SealProbe.Find(solids, "slam-magnet");
        var keeper = SealProbe.Find(solids, "slam-keeper");
        var pad = SealProbe.Find(solids, "slam-magnet-pad");
        var tripReady = capsule is not null
                        && cylinder is not null
                        && spring is not null
                        && pin is not null
                        && nut is not null
                        && sear is not null
                        && trigger is not null
                        && plunger is not null
                        && SealProbe.Bounds(cylinder).Max.X < RigSpec.SlamHingeX
                        && SealProbe.Bounds(spring).Max.X < RigSpec.SlamHingeX
                        && InsideShell(SealProbe.Bounds(cylinder).Min)
                        && InsideShell(SealProbe.Bounds(cylinder).Max);
        yield return Finding(
            "slam-capsule",
            "slam-shut",
            "Accelerator capsule, nut, sear, trigger, and spring cylinder",
            tripReady,
            tripReady
                ? "The imported accelerator capsule, nut, sear, trigger, and spring cylinder sit on the hold-open stop inside the pipe."
                : "The accelerator capsule, nut, sear, trigger, cylinder, or spring is missing, outside the pipe, or not at the open-leaf stop.");
        yield return Finding(
            "slam-magnet",
            "slam-shut",
            "Magnetic hold-open",
            magnet is not null && keeper is not null && pad is not null,
            magnet is not null && keeper is not null && pad is not null
                ? "The weak magnet and leaf keeper are present on the hold-open stop for the parked-open leaf."
                : "The magnetic hold-open catch, pad, or leaf keeper is missing.");
    }

    private static AirlockFinding ProveSlamTrip(CadSession session, LabResult lab)
    {
        var closed = SlamShutPose.Capture(session.Document);
        try
        {
            SlamShutPose.Apply(session.Document, closed, lab.Decompression.Samples[0].Slam);
            var capsuleArmed = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-capsule"));
            var pinArmed = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-pin-upper"));
            var plungerArmed = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-plunger-head"));
            var springArmed = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-spring-05"));
            var leafArmed = RigPose.Bounds(RigPose.Require(session.Document, "slam-leaf"));
            var armedGap = leafArmed.Min.X - plungerArmed.Max.X;

            SlamShutPose.Apply(session.Document, closed, lab.LastDecompression.Slam);
            var capsuleFired = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-capsule"));
            var pinFired = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-pin-upper"));
            var plungerFired = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-plunger-head"));
            var springFired = RigPose.Bounds(RigPose.Require(session.Document, "slam-accel-spring-05"));
            var leafFired = RigPose.Bounds(RigPose.Require(session.Document, "slam-leaf"));

            var expand = capsuleFired.Max.X - capsuleArmed.Max.X;
            var withdraw = pinFired.Min.Y - pinArmed.Min.Y;
            var stroke = plungerFired.Max.X - plungerArmed.Max.X;
            var springTravel = springFired.Min.X - springArmed.Min.X;
            var shut = leafFired.Max.Z - leafFired.Min.Z <= RigSpec.SlamLeafT + 0.012f;
            var ok = expand >= AccelImport.CapsuleExpand * 0.6f
                     && withdraw >= AccelImport.PinWithdraw * 0.6f
                     && stroke >= AccelImport.Stroke * 0.8f
                     && springTravel >= 0.003f
                     && armedGap >= 0.0005f
                     && armedGap <= 0.004f
                     && plungerFired.Max.X >= leafArmed.Min.X
                     && shut;
            return Finding(
                "slam-trip",
                "slam-shut",
                "Accelerator trip sequence",
                ok,
                ok
                    ? $"Capsule expands {expand * 1000f:0.0} mm, upper pin withdraws {withdraw * 1000f:0.0} mm, plunger travels {stroke * 1000f:0.0} mm into the parked leaf, and the leaf seats. Armed plunger gap {armedGap * 1000f:0.0} mm."
                    : $"Trip incomplete after the pump-down: capsule {expand * 1000f:0.0} mm, pin {withdraw * 1000f:0.0} mm, plunger {stroke * 1000f:0.0} mm, spring {springTravel * 1000f:0.0} mm, armed gap {armedGap * 1000f:0.0} mm, leaf shut {shut}. Aft {lab.LastDecompression.AftPa / 1000.0:0.00} kPa.");
        }
        finally
        {
            SlamShutPose.Restore(session.Document, closed);
        }
    }

    private static AirlockFinding ProveSlamSwing(CadSession session, LabResult lab)
    {
        var closed = SlamShutPose.Capture(session.Document);
        var clashParts = AccelImport.MechanismParts.Select(AccelImport.RigName).Append("slam-hold-stop").Append("slam-hold-bracket").ToArray();
        try
        {
            var worst = 0f;
            var samples = 0;
            var outside = 0;
            var clashes = new List<string>();
            var closestSpring = float.MaxValue;
            var closestWall = float.MaxValue;
            var springMaxX = float.MinValue;
            var leafMinX = float.MaxValue;
            var recorded = lab.Decompression.Samples;
            var frames = SampleTrace(recorded, 72);
            for (var i = 0; i < frames.Count; i++)
            {
                var state = frames[i].Slam;
                SlamShutPose.Apply(session.Document, closed, state);

                foreach (var name in clashParts.Prepend("slam-leaf"))
                    RigPose.BakeMesh(session.Document, RigPose.Require(session.Document, name));

                var solids = CadTourSolids.Remaining(session.Document);
                var leafSolid = SealProbe.Find(solids, "slam-leaf");
                if (leafSolid is null)
                    return Fail("slam-swing", "slam-shut", "Slam leaf swing envelope", "The slam leaf has no mesh to test.");

                foreach (var vertex in leafSolid.Vertices)
                {
                    var radius = Radius(vertex);
                    worst = MathF.Max(worst, radius);
                    samples++;
                    if (radius > RigSpec.InnerRadius - RigSpec.SlamShellClearM)
                        outside++;
                }

                foreach (var name in clashParts)
                {
                    var part = SealProbe.Find(solids, name);
                    if (part is null)
                    {
                        clashes.Add(name + " is missing");
                        continue;
                    }

                    foreach (var vertex in part.Vertices)
                    {
                        var radius = Radius(vertex);
                        worst = MathF.Max(worst, radius);
                        if (radius > RigSpec.InnerRadius - RigSpec.SlamShellClearM)
                            outside++;
                    }

                    var plungerContact = name is "slam-accel-plunger" or "slam-accel-plunger-head"
                                         && state.Open >= 0.80f;
                    if (!plungerContact && MeshesClash(leafSolid, part))
                        clashes.Add($"frame {i:00} leaf through {name}");

                    if (name is "slam-accel-spring-00" or "slam-hold-stop")
                    {
                        var gap = BoundsGap(SealProbe.Bounds(leafSolid), SealProbe.Bounds(part));
                        if (name == "slam-accel-spring-00")
                        {
                            closestSpring = MathF.Min(closestSpring, gap);
                            springMaxX = MathF.Max(springMaxX, SealProbe.Bounds(part).Max.X);
                            leafMinX = MathF.Min(leafMinX, SealProbe.Bounds(leafSolid).Min.X);
                        }
                        else
                        {
                            closestWall = MathF.Min(closestWall, gap);
                        }
                    }
                }
            }

            var ok = outside == 0 && clashes.Count == 0;
            var detail = ok
                ? $"The leaf and hold-open gear stay inside the pipe through the GIF swing. Worst radius {worst * 1000f:0.0} mm against inner radius {RigSpec.InnerRadius * 1000f:0.0} mm. Closest leaf-to-spring {closestSpring * 1000f:0.0} mm, leaf-to-stop {closestWall * 1000f:0.0} mm. Spring max X {springMaxX * 1000f:0.0} mm, leaf min X {leafMinX * 1000f:0.0} mm."
                : outside > 0
                    ? $"{outside} samples pass through the pipe. Worst radius {worst * 1000f:0.0} mm against inner radius {RigSpec.InnerRadius * 1000f:0.0} mm."
                    : string.Join("; ", clashes.Take(6));
            return Finding("slam-swing", "slam-shut", "Slam leaf swing envelope", ok, detail);
        }
        finally
        {
            SlamShutPose.Restore(session.Document, closed);
        }
    }

    private static bool MeshesClash(CadTourSolid a, CadTourSolid b)
    {
        if (!BoundsOverlap(SealProbe.Bounds(a), SealProbe.Bounds(b), 0.001f))
            return false;
        return SamplePoints(a).Any(point => Contains(b, point))
            || SamplePoints(b).Any(point => Contains(a, point));
    }

    private static IEnumerable<Vector3> SamplePoints(CadTourSolid solid)
    {
        foreach (var vertex in solid.Vertices)
            yield return vertex;
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
        {
            var a = solid.Vertices[solid.Indices[i]];
            var b = solid.Vertices[solid.Indices[i + 1]];
            var c = solid.Vertices[solid.Indices[i + 2]];
            yield return (a + b) * 0.5f;
            yield return (b + c) * 0.5f;
            yield return (c + a) * 0.5f;
            yield return (a + b + c) / 3f;
        }
    }

    private static float BoundsGap((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b)
    {
        var dx = MathF.Max(0f, MathF.Max(a.Min.X - b.Max.X, b.Min.X - a.Max.X));
        var dy = MathF.Max(0f, MathF.Max(a.Min.Y - b.Max.Y, b.Min.Y - a.Max.Y));
        var dz = MathF.Max(0f, MathF.Max(a.Min.Z - b.Max.Z, b.Min.Z - a.Max.Z));
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static bool BoundsOverlap((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b, float pad) =>
        a.Min.X <= b.Max.X + pad && a.Max.X >= b.Min.X - pad
        && a.Min.Y <= b.Max.Y + pad && a.Max.Y >= b.Min.Y - pad
        && a.Min.Z <= b.Max.Z + pad && a.Max.Z >= b.Min.Z - pad;

    private static bool InsideShell(Vector3 point) =>
        Radius(point) <= RigSpec.InnerRadius - RigSpec.SlamShellClearM;

    private static float Radius(Vector3 point)
    {
        var dy = point.Y - RigSpec.AxisY;
        return MathF.Sqrt(point.X * point.X + dy * dy);
    }

    private static IEnumerable<AirlockFinding> ProveSliding(IReadOnlyList<CadTourSolid> solids, LabResult lab)
    {
        var port = SealProbe.Find(solids, "slide-leaf-port");
        var starboard = SealProbe.Find(solids, "slide-leaf-starboard");
        if (port is null || starboard is null)
        {
            yield return Fail("slide-mesh", "double-sliding", "Sliding leaf meshes", "A sliding leaf mesh is missing.");
            yield break;
        }

        foreach (var leaf in new[] { port, starboard })
        {
            var health = MeshHealth.Measure(leaf);
            yield return Finding("slide-mesh-" + leaf.Name, "double-sliding", leaf.Name + " mesh", health.Ok, health.Detail);
        }

        var meeting = SealProbe.Measure(port, starboard);
        var meetingClosed = meeting.GapM <= 0.001f && meeting.OverlapYM > 1.5f;
        yield return Finding(
            "slide-meeting",
            "double-sliding",
            "Sliding meeting stile",
            meetingClosed,
            meetingClosed
                ? $"Closed leaves meet with {meeting.GapM * 1000f:0.00} mm gap and {meeting.OverlapYM * 1000f:0} mm vertical overlap."
                : $"Meeting stile is open: gap {meeting.GapM * 1000f:0.00} mm, vertical overlap {meeting.OverlapYM * 1000f:0} mm.");

        foreach (var (leaf, seatName) in new[] { (port, "slide-seat-port"), (starboard, "slide-seat-starboard") })
        {
            var seat = SealProbe.Find(solids, seatName);
            if (seat is null)
            {
                yield return Fail("slide-seat-" + leaf.Name, "double-sliding", leaf.Name + " seat", seatName + " is missing.");
                continue;
            }

            var gap = SealProbe.Measure(leaf, seat);
            yield return Finding("slide-seat-" + leaf.Name, "double-sliding", leaf.Name + " seat", gap.Contact, gap.Detail);
        }

        var gaskets = SealProbe.Named(solids, "slide-gasket");
        if (gaskets.Count < 5)
            yield return Fail("slide-gasket", "double-sliding", "Sliding frame gasket", "The sliding frame gasket or meeting seal is missing.");
        else
        {
            var contacts = new List<string>();
            var gasketOk = true;
            foreach (var gasket in gaskets)
            {
                var leaf = gasket.Name.Contains("starboard", StringComparison.OrdinalIgnoreCase) ? starboard : port;
                if (gasket.Name.Contains("meeting", StringComparison.OrdinalIgnoreCase)
                    || gasket.Name.Contains("top", StringComparison.OrdinalIgnoreCase)
                    || gasket.Name.Contains("bottom", StringComparison.OrdinalIgnoreCase))
                {
                    var portGap = SealProbe.Measure(port, gasket);
                    var starGap = SealProbe.Measure(starboard, gasket);
                    gasketOk &= portGap.Contact && starGap.Contact;
                    contacts.Add(portGap.Detail);
                    contacts.Add(starGap.Detail);
                    continue;
                }

                var gap = SealProbe.Measure(leaf, gasket);
                gasketOk &= gap.Contact;
                contacts.Add(gap.Detail);
            }

            yield return Finding("slide-gasket", "double-sliding", "Sliding frame gasket", gasketOk, string.Join(" ", contacts));
        }

        foreach (var load in Loads(lab.Sliding))
        {
            yield return PlateFinding("slide-port", "double-sliding", port, load.KPa, load.Name);
            yield return PlateFinding("slide-starboard", "double-sliding", starboard, load.KPa, load.Name);
        }

        var slide = lab.Measurements.SlideHardware;
        yield return Finding(
            "slide-steel-path",
            "double-sliding",
            "Sliding steel guides, seats, and keepers",
            slide.GuideContact && slide.SteelSeatContact && slide.KeeperContact && slide.DogContact,
            $"Guide gap {slide.GuideGapM * 1000f:0.000} mm. Steel seat gap {slide.SteelSeatGapM * 1000f:0.000} mm. Keeper gap {slide.KeeperGapM * 1000f:0.000} mm. Dog gap {slide.DogGapM * 1000f:0.000} mm. Travel {slide.TravelM:0.000} m.");
        yield return ProveSlideDrive(lab);
    }

    private static AirlockFinding ProveSlideDrive(LabResult lab)
    {
        var last = lab.Sliding.LastDecompression;
        var hardware = lab.Measurements.SlideHardware;
        var seated = lab.Sliding.Decompression.Samples.FirstOrDefault(sample => sample.DoorOpen <= 0.02);
        var closed = last.DoorOpen <= 0.02 && hardware.DogContact && hardware.SteelSeatContact && hardware.KeeperContact;
        var seatText = seated is null
            ? "The leaves did not seat."
            : $"The leaves seated at {seated.TimeS:0.00} s with inside {seated.CabinPa / 1000.0:0.00} kPa and outside {seated.AftPa / 1000.0:0.00} kPa.";
        return Finding(
            "slide-drive",
            "double-sliding",
            "Sliding motor close, seat, and dog under developing pressure",
            closed,
            closed
                ? $"Sliding motors closed, seated, and dogged the leaves. {seatText} Door open {last.DoorOpen:0.00}. Motor force {SlideHardware.MotorForceN(hardware):0.0} N from measured rotor and pinion."
                : $"{seatText} Sliding door open {last.DoorOpen:0.00} after pump-down. Inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa. Motor force {SlideHardware.MotorForceN(hardware):0.0} N. Guide contact {hardware.GuideContact}, steel seat {hardware.SteelSeatContact}, keeper {hardware.KeeperContact}, dog contact {hardware.DogContact}. Pressure across the leaves raises guide friction.",
            closed ? "measured" : "fail");
    }

    private static IEnumerable<AirlockFinding> ProveIris(CadDocument document, IReadOnlyList<CadTourSolid> solids, LabResult lab)
    {
        var leaves = IrisPlate.SortedLeaves(solids).ToArray();

        if (leaves.Length < 24)
        {
            var named = document.Entities.Count(entity =>
                entity.Name is not null && entity.Name.Contains("leaf-", StringComparison.OrdinalIgnoreCase));
            yield return Fail(
                "iris-leaves",
                "iris",
                "Iris leaves",
                $"Found {leaves.Length} iris leaf solids and {named} leaf entities; expected 24 closed leaves.");
            yield break;
        }

        var healthOk = true;
        var details = new List<string>();
        foreach (var leaf in leaves.Take(24))
        {
            var health = MeshHealth.Measure(leaf);
            healthOk &= health.Ok || health.Triangles > 0 && health.VolumeM3 > 1e-8f;
            if (!health.Ok)
                details.Add(health.Detail);
        }

        yield return Finding(
            "iris-mesh",
            "iris",
            "Iris leaf meshes",
            healthOk,
            healthOk ? $"24 iris leaves tessellate with measurable volume." : string.Join(" ", details.Take(4)));

        var covered = BoreCovered(leaves, RigSpec.IrisStationZ);
        yield return Finding(
            "iris-bore",
            "iris",
            "Closed iris bore",
            covered.Ok,
            covered.Detail + " Sample coverage is not a continuous compressed seal.",
            covered.Ok ? "measured" : "fail");

        var overlap = IrisOverlapFinding(leaves, lab.Measurements.IrisHardware.IndependentSupport);
        yield return overlap;

        var seals = document.Entities.Count(entity =>
            entity.Name is not null
            && (entity.Name.Contains("seal", StringComparison.OrdinalIgnoreCase)
                || entity.Name.Contains("iris-housing-gasket", StringComparison.OrdinalIgnoreCase)
                || entity.Name.Contains("iris-petal-gasket", StringComparison.OrdinalIgnoreCase)));
        yield return Finding(
            "iris-seals",
            "iris",
            "Iris seals",
            seals >= 3,
            seals >= 3 ? $"{seals} iris seal or seat parts are present. Presence is not a compressed continuous seal." : $"Only {seals} iris seal parts are present.",
            seals >= 3 ? "measured" : "fail");

        foreach (var load in Loads(lab.Iris))
            yield return IrisPlateFinding(leaves.Take(24).ToArray(), lab.Measurements.IrisPressure, load.KPa, load.Name);
    }

    private static bool IsIrisLeaf(CadTourSolid solid) =>
        solid.Name.Contains("leaves/leaf", StringComparison.OrdinalIgnoreCase)
        || solid.Name.Contains("/leaf-", StringComparison.OrdinalIgnoreCase);

    private static AirlockFinding ProveWalkwayLeak(IReadOnlyList<CadTourSolid> solids)
    {
        var bulkheads = new[] { "bulkhead-slam", "bulkhead-sliding", "bulkhead-iris" }
            .Select(name => SealProbe.Find(solids, name))
            .Where(solid => solid is not null)
            .Cast<CadTourSolid>()
            .ToArray();
        if (bulkheads.Length != 3)
            return Fail("bulkhead-leak", "rig", "Bulkhead continuity", "A pressure bulkhead mesh is missing.");

        var leaks = new List<string>();
        foreach (var bulkhead in bulkheads)
        {
            var box = SealProbe.Bounds(bulkhead);
            var slotY = RigSpec.WalkwayTop - RigSpec.GratingDepth * 0.5f;
            var station = (box.Min.Z + box.Max.Z) * 0.5f;
            var midX = (box.Min.X + box.Max.X) * 0.5f;
            if (Contains(bulkhead, new Vector3(midX, slotY, station))
                && Contains(bulkhead, new Vector3(midX + 0.20f, slotY, station)))
                continue;
            leaks.Add(bulkhead.Name);
        }

        return Finding(
            "bulkhead-leak",
            "rig",
            "Bulkhead walkway slots",
            leaks.Count == 0,
            leaks.Count == 0
                ? "Bulkhead plates remain continuous at the walkway sample points."
                : "Walkway slots open a leak path through " + string.Join(", ", leaks) + ".");
    }

    private static AirlockFinding PlateFinding(
        string id,
        string closure,
        CadTourSolid leaf,
        float deltaKPa,
        string loadName,
        float? spanOverride = null)
    {
        var box = SealProbe.Bounds(leaf);
        var size = box.Max - box.Min;
        var thickness = new[] { size.X, size.Y, size.Z }.Min();
        var spans = new[] { size.X, size.Y, size.Z }.OrderByDescending(value => value).Take(2).ToArray();
        var spanA = spanOverride ?? spans[0];
        var spanB = spanOverride ?? spans[1];
        if (thickness < 0.004f || spanA < 0.05f || spanB < 0.05f)
        {
            return Fail(id + "-" + loadName, closure, leaf.Name + " " + loadName,
                $"Measured leaf size {size.X:0.000}×{size.Y:0.000}×{size.Z:0.000} m is not a usable plate.");
        }

        var health = MeshHealth.Measure(leaf);
        thickness = RigMeshes.SandwichThickness(thickness, health.VolumeM3, spanA, spanB);
        var sealScale = health.MinEdgeM <= MathF.Max(thickness, 0.012f) * 1.5f;
        var plate = PlateStudy.Solve(spanA, spanB, thickness, deltaKPa * 1000f);
        var stressOk = plate.MaxStressMPa < RigSpec.SteelYieldMPa;
        var sealOk = plate.MaxDeflectionM < RigSpec.GasketSqueezeM;
        var ok = stressOk && sealOk && sealScale;
        var detail =
            $"{loadName}: simply supported Navier plate on the mesh bounds, {spanA:0.000}×{spanB:0.000}×{thickness * 1000f:0.0} mm equivalent, " +
            $"δ={plate.MaxDeflectionM * 1000f:0.00} mm, σ={plate.MaxStressMPa:0.0} MPa, " +
            $"min mesh edge {health.MinEdgeM * 1000f:0.00} mm. " +
            (ok
                ? "Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification."
                : "Screening deflection, stress, or mesh edge exceeds the lab gate.");
        return Finding(id + "-" + loadName, closure, leaf.Name + " " + loadName, ok, detail, ok ? "measured" : "fail");
    }

    private static AirlockFinding IrisOverlapFinding(IReadOnlyList<CadTourSolid> leaves, bool independentSupport)
    {
        var worstPlan = float.PositiveInfinity;
        var worstGap = 0f;
        var worstBearing = float.PositiveInfinity;
        var worstName = "";
        foreach (var leaf in leaves)
        {
            var frame = IrisPlate.Frame(leaf, leaves);
            if (frame.PlanOverlapM < worstPlan)
            {
                worstPlan = frame.PlanOverlapM;
                worstName = leaf.Name;
            }

            worstGap = MathF.Max(worstGap, frame.NeighborGapM);
            worstBearing = MathF.Min(worstBearing, frame.OverlapM);
        }

        var bearing = worstBearing > 0.001f;
        var ok = bearing || independentSupport;
        return Finding(
            "iris-overlap",
            "iris",
            "Iris neighbour overlap",
            ok,
            $"Worst plan overlap {worstPlan * 1000f:0.0} mm on {worstName}. Neighbour mesh gap {worstGap * 1000f:0.000} mm. Bearing overlap {worstBearing * 1000f:0.0} mm. Independent leaf support {independentSupport}. Plan overlap without Z contact is not a compressed steel bearing. Stacked petals are carried by each leaf's spindle, bushing, seat, and lock.",
            ok ? "measured" : "fail");
    }

    private static bool InPlan(CadTourSolid leaf, Vector3 point)
    {
        for (var i = 0; i + 2 < leaf.Indices.Length; i += 3)
        {
            var a = leaf.Vertices[leaf.Indices[i]];
            var b = leaf.Vertices[leaf.Indices[i + 1]];
            var c = leaf.Vertices[leaf.Indices[i + 2]];
            if (ContainsXy(point, a, b, c))
                return true;
        }

        return false;
    }

    private static bool ContainsXy(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
    {
        var v0x = c.X - a.X;
        var v0y = c.Y - a.Y;
        var v1x = b.X - a.X;
        var v1y = b.Y - a.Y;
        var v2x = point.X - a.X;
        var v2y = point.Y - a.Y;
        var dot00 = v0x * v0x + v0y * v0y;
        var dot01 = v0x * v1x + v0y * v1y;
        var dot02 = v0x * v2x + v0y * v2y;
        var dot11 = v1x * v1x + v1y * v1y;
        var dot12 = v1x * v2x + v1y * v2y;
        var denom = dot00 * dot11 - dot01 * dot01;
        if (MathF.Abs(denom) < 1e-12f)
            return false;
        var u = (dot11 * dot02 - dot01 * dot12) / denom;
        var v = (dot00 * dot12 - dot01 * dot02) / denom;
        return u >= -1e-5f && v >= -1e-5f && u + v <= 1.00001f;
    }

    private static (bool Ok, string Detail) BoreCovered(IReadOnlyList<CadTourSolid> leaves, float stationZ)
    {
        var samples = 0;
        var covered = 0;
        for (var ix = -4; ix <= 4; ix++)
        for (var iy = -4; iy <= 4; iy++)
        {
            var localX = ix * 0.18f;
            var y = RigSpec.AxisY + iy * 0.18f;
            if (localX * localX + (y - RigSpec.AxisY) * (y - RigSpec.AxisY) > RigSpec.IrisBoreRadius * RigSpec.IrisBoreRadius)
                continue;
            samples++;
            var point = new Vector3(RigSpec.IrisOriginX + localX, y, stationZ);
            if (leaves.Any(leaf => InPlan(leaf, point)))
                covered++;
        }

        var ok = samples > 0 && covered == samples;
        return (ok, ok
            ? $"Closed iris covers {covered}/{samples} bore sample points."
            : $"Closed iris covers {covered}/{samples} bore sample points; the bore is not sealed.");
    }

    private static bool Contains(CadTourSolid solid, Vector3 point) => ContainsAabb(solid, point, 0f) && PointInMesh(solid, point);

    private static bool ContainsAabb(CadTourSolid solid, Vector3 point, float pad)
    {
        var box = SealProbe.Bounds(solid);
        return point.X >= box.Min.X - pad && point.X <= box.Max.X + pad
            && point.Y >= box.Min.Y - pad && point.Y <= box.Max.Y + pad
            && point.Z >= box.Min.Z - pad && point.Z <= box.Max.Z + pad;
    }

    private static bool PointInMesh(CadTourSolid solid, Vector3 point)
    {
        var hits = 0;
        var direction = Vector3.UnitX;
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
        {
            var a = solid.Vertices[solid.Indices[i]];
            var b = solid.Vertices[solid.Indices[i + 1]];
            var c = solid.Vertices[solid.Indices[i + 2]];
            if (RayTriangle(point, direction, a, b, c))
                hits++;
        }

        return (hits & 1) == 1;
    }

    private static bool RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
    {
        var e1 = b - a;
        var e2 = c - a;
        var p = Vector3.Cross(direction, e2);
        var det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-8f)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = Vector3.Dot(tvec, p) * inv;
        if (u < 0f || u > 1f)
            return false;
        var q = Vector3.Cross(tvec, e1);
        var v = Vector3.Dot(direction, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        return Vector3.Dot(e2, q) * inv > 1e-6f;
    }

    private static AirlockFinding IrisPlateFinding(IReadOnlyList<CadTourSolid> leaves, IrisPressureFrame pressure, float deltaKPa, string loadName)
    {
        var worst = (AirlockFinding?)null;
        var worstName = "";
        var maxStress = 0f;
        var maxDeflection = 0f;
        var worstFrame = new IrisPlateFrame(0f, 0f, 0f, 0f, 0, 0f, 0f);
        foreach (var leaf in leaves)
        {
            var frame = IrisPlate.Frame(leaf, leaves);
            var plate = PlateStudy.Solve(frame.RadialSpanM, frame.FreeWidthM, frame.ThicknessM, deltaKPa * 1000f);
            var finding = Finding(
                "iris-leaf-" + loadName,
                "iris",
                leaf.Name + " " + loadName,
                true,
                $"{loadName}: assumed four-edge Navier plate on measured radial {frame.RadialSpanM:0.000} m and free width {frame.FreeWidthM:0.000} m after {frame.OverlapM * 1000f:0.0} mm bearing overlap, plan overlap {frame.PlanOverlapM * 1000f:0.0} mm, neighbour mesh gap {frame.NeighborGapM * 1000f:0.000} mm, thickness {frame.ThicknessM * 1000f:0.0} mm, δ={plate.MaxDeflectionM * 1000f:0.00} mm, σ={plate.MaxStressMPa:0.0} MPa.",
                "measured");
            if (plate.MaxStressMPa >= maxStress)
            {
                maxStress = plate.MaxStressMPa;
                worstName = leaf.Name;
                worstFrame = frame;
            }

            maxDeflection = MathF.Max(maxDeflection, plate.MaxDeflectionM);
            if (worst is null)
                worst = finding;
        }

        var cantileverLength = MathF.Max(0.020f, pressure.MeanSpindleRadiusM - pressure.LeafInnerRadiusM);
        var cantilever = CadQuery.Cantilever(cantileverLength, pressure.MeanFreeWidthM, pressure.MeanThicknessM, deltaKPa * 1000f);
        var supportsMatchNavier = worstFrame.OverlapM > 0.001f && pressure.LeafInnerRadiusM > 0.050f;
        var cantileverOk = cantilever.MaxStressMPa < RigSpec.SteelYieldMPa && cantilever.MaxDeflectionM < RigSpec.GasketSqueezeM;
        var ok = supportsMatchNavier && cantileverOk;
        return Finding(
            "iris-leaves-" + loadName,
            "iris",
            "Iris leaves " + loadName,
            ok,
            $"24 leaves at {deltaKPa:0.00} kPa. Pressure acts on the closed petal union from r={pressure.LeafInnerRadiusM:0.000} m to r={pressure.LeafOuterRadiusM:0.000} m. Each petal is carried at its spindle r={pressure.MeanSpindleRadiusM:0.000} m and seat ring from r={pressure.SeatInnerRadiusM:0.000} m. The inner tip has no seat. Neighbour steel does not bear. Assumed four-edge Navier plate, worst leaf {worstName}: radial {worstFrame.RadialSpanM:0.000} m, free width {worstFrame.FreeWidthM:0.000} m, plan overlap {worstFrame.PlanOverlapM * 1000f:0.0} mm, bearing overlap {worstFrame.OverlapM * 1000f:0.0} mm, neighbour mesh gap {worstFrame.NeighborGapM * 1000f:0.000} mm, δ={maxDeflection * 1000f:0.00} mm, σ={maxStress:0.0} MPa. Measured-support cantilever from spindle to inner tip: length {cantilever.LengthM:0.000} m, width {pressure.MeanFreeWidthM:0.000} m, thickness {pressure.MeanThicknessM * 1000f:0.0} mm, δ={cantilever.MaxDeflectionM * 1000f:0.00} mm, σ={cantilever.MaxStressMPa:0.0} MPa. The Navier numbers assume edge supports that the CAD does not show. This is not a contact FEA.",
            ok ? "measured" : "fail");
    }

    private static IEnumerable<(string Name, float KPa)> Loads(TubeRun tube)
    {
        yield return ("design-100", 100f);
        yield return ("design-200", 200f);
        yield return ("vacuum", (float)tube.PeakVacuumDeltaKPa);
        yield return ("overpressure", (float)tube.PeakOverpressureDeltaKPa);
    }

    private static IReadOnlyList<LabSample> SampleTrace(IReadOnlyList<LabSample> samples, int count)
    {
        if (samples.Count <= count)
            return samples;
        var picked = new List<LabSample>(count);
        for (var i = 0; i < count; i++)
        {
            var index = (int)Math.Round(i * (samples.Count - 1) / (double)(count - 1));
            picked.Add(samples[index]);
        }

        return picked;
    }

    private static AirlockFinding ProveIsolation(TubeRun tube, string id, string closure, string title)
    {
        var last = tube.LastHold;
        var held = last.DoorOpen <= 0.02 && last.CabinPa > 90000.0 && last.CabinPa - last.AftPa > 50000.0;
        return Finding(
            id,
            closure,
            title,
            held,
            held
                ? $"Regulated 5 s hold. Inside {last.CabinPa / 1000.0:0.00} kPa against outside {last.AftPa / 1000.0:0.00} kPa. Makeup {last.MakeupKgS:0.000000} kg/s. This is pressure control, not an airtight-door result."
                : $"The {tube.Id} door did not isolate the inside chamber. Door open {last.DoorOpen:0.00}, inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa.",
            held ? "measured" : "fail");
    }

    private static AirlockFinding ProveLeak(TubeRun tube, string id, string closure)
    {
        var seconds = Math.Max(1e-6, tube.LastIsolatedHold.TimeS - tube.IsolatedHold.Samples[0].TimeS);
        var decay = (tube.IsolatedHold.Samples[0].CabinPa - tube.LastIsolatedHold.CabinPa) / seconds;
        var closed = tube.LastIsolatedHold.DoorOpen <= 0.02;
        var plant = tube.Plant;
        return Finding(
            id,
            closure,
            "Geometric leak and isolated hold",
            closed,
            closed
                ? $"Traced mesh seal path: max gap {plant.LeakGapM * 1e6:0.000} µm, open gap {plant.OpenGapM * 1e6:0.000} µm, path {plant.LeakPerimeterM:0.000} m, geometric area {plant.LeakAreaM2 * 1e6:0.000} mm². Isolated leak {tube.LastIsolatedHold.LeakKgS:0.000000} kg/s, decay {decay:0.000} Pa/s. Acceptance is not determined."
                : $"The {tube.Id} door stayed open, so the isolated hold is not a closed-door leak test. Door open {tube.LastIsolatedHold.DoorOpen:0.00}, inside {tube.LastIsolatedHold.CabinPa / 1000.0:0.00} kPa.",
            closed ? "measured" : "fail");
    }

    private static AirlockFinding ProveHinges(IReadOnlyList<CadTourSolid> solids, LabResult lab)
    {
        var missing = new List<string>();
        foreach (var station in SlamHinge.Stations)
        {
            foreach (var part in new[] { "pin", "race-inner", "race-outer", "barrel", "frame", "door" })
            {
                if (SealProbe.Find(solids, SlamHinge.Name(station, part)) is null)
                    missing.Add(SlamHinge.Name(station, part));
            }

            for (var i = 0; i < RigSpec.SlamHingeBalls; i++)
            {
                if (SealProbe.Find(solids, SlamHinge.Ball(station, i)) is null)
                    missing.Add(SlamHinge.Ball(station, i));
            }

            if (SealProbe.Find(solids, SlamHinge.SpringBead(station, 0)) is null)
                missing.Add(SlamHinge.SpringBead(station, 0));
        }

        var seated = lab.LastHingeClose.Slam.Open <= 0.02f && lab.LastHingeClose.Slam.Dogged;
        var measured = lab.Measurements.HingeBallDiameterM > 0.006
                       && lab.Measurements.HingeSpringWireM > 0.004
                       && lab.Measurements.HingeCloseTorqueNm > lab.Measurements.HingeFrictionNm;
        var ok = missing.Count == 0 && seated && measured;
        return Finding(
            "slam-hinges",
            "slam-shut",
            "Self-closing ball-bearing hinges",
            ok,
            ok
                ? $"Three ball-bearing hinges carry {lab.Measurements.HingeCount} torsion springs. Measured ball {lab.Measurements.HingeBallDiameterM * 1000.0:0.00} mm, spring wire {lab.Measurements.HingeSpringWireM * 1000.0:0.00} mm, mean diameter {lab.Measurements.HingeSpringMeanDiameterM * 1000.0:0.00} mm, close torque {lab.Measurements.HingeCloseTorqueNm:0.00} N·m, bearing friction {lab.Measurements.HingeFrictionNm:0.000} N·m, seated gasket crush {lab.Measurements.GasketCrushNm:0.00} N·m opposing the last squeeze. Released hinges seated the leaf in {lab.LastHingeClose.TimeS:0.00} s."
                : missing.Count > 0
                    ? "Missing hinge solids: " + string.Join(", ", missing.Take(8))
                    : $"Hinge measurement or close failed. Ball {lab.Measurements.HingeBallDiameterM * 1000.0:0.00} mm, wire {lab.Measurements.HingeSpringWireM * 1000.0:0.00} mm, torque {lab.Measurements.HingeCloseTorqueNm:0.00} N·m, friction {lab.Measurements.HingeFrictionNm:0.000} N·m, seated gasket crush {lab.Measurements.GasketCrushNm:0.00} N·m, leaf open {lab.LastHingeClose.Slam.Open:0.00}.");
    }

    private static AirlockFinding ProveIrisDrive(LabResult lab)
    {
        var last = lab.Iris.LastDecompression;
        var hardware = lab.Measurements.IrisHardware;
        var motor = IrisHardware.MotorTorqueNm(hardware);
        var seated = lab.Iris.Decompression.Samples.FirstOrDefault(sample => sample.DoorOpen <= 0.02);
        var closed = last.DoorOpen <= 0.02;
        var locked = closed && hardware.LockContact;
        var ok = closed && locked;
        var seatText = seated is null
            ? "The leaves did not seat."
            : $"The leaves seated at {seated.TimeS:0.00} s with inside {seated.CabinPa / 1000.0:0.00} kPa and outside {seated.AftPa / 1000.0:0.00} kPa.";
        return Finding(
            "iris-drive",
            "iris",
            "Iris motor close and lock under developing pressure",
            ok,
            ok
                ? $"Iris motors closed and locked the leaves. {seatText} Door open {last.DoorOpen:0.00}. Motor torque {motor:0.00} N·m from measured rotor size and the lab air-gap shear. That close is near-equal-pressure operation, not emergency close against a large developing differential."
                : $"Iris close or lock incomplete after the hatch window. {seatText} Door open {last.DoorOpen:0.00}, inside {last.CabinPa / 1000.0:0.00} kPa, outside {last.AftPa / 1000.0:0.00} kPa. Motor torque {motor:0.00} N·m from rotor Ø{hardware.MeanRotorDiameterM * 1000f:0.00} mm and length {hardware.MeanRotorLengthM * 1000f:0.00} mm with lab air-gap shear {LabAir.IrisMotorAirGapShearPa / 1000.0:0.0} kPa. Spindle friction uses μ={LabAir.IrisSpindleMu:0.00}. Lock contact {hardware.LockContact}. Pump-down starts when close is commanded, so pressure can develop before the iris is fully shut.",
            ok ? "measured" : "fail");
    }

    private static AirlockFinding ProveWitness()
    {
        var witness = LabRun.LastWitness ?? throw new InvalidOperationException("The laboratory witness is required.");
        var ok = witness.GaugesMatchReconstruction && witness.PumpCurveMatchesPlant && witness.HoldIsQuiet && witness.OverpressureMassConserved;
        return Finding(
            "lab-witness",
            "rig",
            "Gauge reconstruction and plant consistency",
            ok,
            witness.Detail);
    }

    private static AirlockFinding ProveLabPlant(LabResult lab)
    {
        var ok = lab.Tubes.All(tube =>
            tube.Plant.FaultVolumeM3 > 1.0
            && tube.Plant.ProtectedVolumeM3 > 1.0
            && tube.Plant.PumpDisplacementM3 > 1e-4
            && tube.Plant.ChargeBottleVolumeM3 > 0.05
            && tube.Plant.VacuumLineAreaM2 > 1e-4
            && tube.Plant.ChargeLineAreaM2 > 1e-5
            && tube.LastDecompression.AftPa < tube.Decompression.Samples[0].AftPa
            && (tube.LastHold.DoorOpen > 0.05 || tube.LastOverpressure.CabinPa > tube.Overpressure.Samples[0].CabinPa));
        var detail = string.Join(" ", lab.Tubes.Select(tube =>
            $"{tube.Id}: outside {tube.Plant.FaultVolumeM3:0.000} m³, inside {tube.Plant.ProtectedVolumeM3:0.000} m³, pump {tube.Plant.PumpDisplacementM3:0.0000} m³, bottle {tube.Plant.ChargeBottleVolumeM3:0.000} m³. Outside {tube.Decompression.Samples[0].AftPa / 1000.0:0.00}→{tube.LastDecompression.AftPa / 1000.0:0.00} kPa. Inside hold {tube.LastHold.CabinPa / 1000.0:0.00} kPa. Inside ramp {tube.Overpressure.Samples[0].CabinPa / 1000.0:0.00}→{tube.LastOverpressure.CabinPa / 1000.0:0.00} kPa."));
        return Finding(
            "lab-plant",
            "rig",
            "Measured plant volumes and pressures",
            ok,
            detail);
    }

    private static AirlockFinding Finding(string id, string closure, string title, bool ok, string detail, string verdict = "") =>
        new(id, closure, title, ok, detail, verdict);

    private static AirlockFinding Fail(string id, string closure, string title, string detail) =>
        new(id, closure, title, false, detail, "fail");
}
