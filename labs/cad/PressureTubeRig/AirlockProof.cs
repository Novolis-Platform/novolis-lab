using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class AirlockProof
{
    public static IReadOnlyList<AirlockFinding> Run(CadSession session)
    {
        var solids = CadTourSolids.Remaining(session.Document);
        var findings = new List<AirlockFinding>();
        findings.AddRange(ProveSlam(solids));
        findings.AddRange(ProveSliding(solids));
        findings.AddRange(ProveIris(session.Document, solids));
        findings.Add(ProveWalkwayLeak(solids));
        return findings;
    }

    private static IEnumerable<AirlockFinding> ProveSlam(IReadOnlyList<CadTourSolid> solids)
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

        foreach (var load in Loads())
            yield return PlateFinding("slam", "slam-shut", leaf, load.KPa, load.Name);

        var dogs = new[] { "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br" }
            .Count(name => SealProbe.Find(solids, name) is not null);
        yield return Finding(
            "slam-dogs",
            "slam-shut",
            "Slam dogs",
            dogs == 4,
            dogs == 4 ? "Four dogs are present on the closed leaf." : $"Only {dogs} of 4 slam dogs are present.");

        var bladder = SealProbe.Find(solids, "slam-bladder-upper");
        var lever = SealProbe.Find(solids, "slam-lever-upper");
        var cylinder = SealProbe.Find(solids, "slam-accelerator");
        var spring = SealProbe.Find(solids, "slam-spring");
        var magnet = SealProbe.Find(solids, "slam-magnet");
        var keeper = SealProbe.Find(solids, "slam-keeper");
        var pad = SealProbe.Find(solids, "slam-magnet-pad");
        var tripReady = bladder is not null
                        && lever is not null
                        && cylinder is not null
                        && spring is not null
                        && SealProbe.Bounds(cylinder).Max.X < RigSpec.SlamHingeX
                        && SealProbe.Bounds(spring).Max.X < RigSpec.SlamHingeX;
        yield return Finding(
            "slam-capsule",
            "slam-shut",
            "Bladder, levers, and spring cylinder",
            tripReady,
            tripReady
                ? "The bladder housings, release levers, and spring-wound cylinder sit on the wall where the open leaf is held."
                : "The bladder, lever, cylinder, or spring is missing or not at the open-leaf wall.");
        yield return Finding(
            "slam-magnet",
            "slam-shut",
            "Magnetic hold-open",
            magnet is not null && keeper is not null && pad is not null,
            magnet is not null && keeper is not null && pad is not null
                ? "The weak magnet and leaf keeper are present on the bulkhead pad for the parked-open leaf."
                : "The magnetic hold-open catch, pad, or leaf keeper is missing.");
    }

    private static IEnumerable<AirlockFinding> ProveSliding(IReadOnlyList<CadTourSolid> solids)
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

        foreach (var load in Loads())
        {
            yield return PlateFinding("slide-port", "double-sliding", port, load.KPa, load.Name);
            yield return PlateFinding("slide-starboard", "double-sliding", starboard, load.KPa, load.Name);
        }
    }

    private static IEnumerable<AirlockFinding> ProveIris(CadDocument document, IReadOnlyList<CadTourSolid> solids)
    {
        var leaves = solids.Where(IsIrisLeaf).ToArray();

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
            covered.Detail);

        var seals = document.Entities.Count(entity =>
            entity.Name is not null && entity.Name.Contains("seal", StringComparison.OrdinalIgnoreCase));
        yield return Finding(
            "iris-seals",
            "iris",
            "Iris seals",
            seals >= 3,
            seals >= 3 ? $"{seals} iris seal or seat parts are present." : $"Only {seals} iris seal parts are present.");

        var sample = leaves[0];
        foreach (var load in Loads())
            yield return PlateFinding("iris-leaf", "iris", sample, load.KPa, load.Name);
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
            if (Contains(bulkhead, new Vector3(0f, slotY, station))
                && Contains(bulkhead, new Vector3(0.20f, slotY, station)))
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
        var sealScale = health.MinEdgeM <= MathF.Max(thickness, 0.012f) * 1.5f;
        var plate = PlateStudy.Solve(spanA, spanB, thickness, deltaKPa * 1000f);
        var stressOk = plate.MaxStressMPa < RigSpec.SteelYieldMPa;
        var sealOk = plate.MaxDeflectionM < RigSpec.GasketSqueezeM;
        var ok = stressOk && sealOk && sealScale;
        var detail =
            $"{loadName}: measured {spanA:0.000}×{spanB:0.000}×{thickness * 1000f:0.0} mm, " +
            $"δ={plate.MaxDeflectionM * 1000f:0.00} mm, σ={plate.MaxStressMPa:0.0} MPa, " +
            $"min mesh edge {health.MinEdgeM * 1000f:0.00} mm. " +
            (ok
                ? "Leaf stays below yield and gasket squeeze."
                : "Leaf deflection, stress, or seal-scale mesh fails the airlock gate.");
        return Finding(id + "-" + loadName, closure, leaf.Name + " " + loadName, ok, detail);
    }

    private static (bool Ok, string Detail) BoreCovered(IReadOnlyList<CadTourSolid> leaves, float stationZ)
    {
        var samples = 0;
        var covered = 0;
        for (var ix = -4; ix <= 4; ix++)
        for (var iy = -4; iy <= 4; iy++)
        {
            var x = ix * 0.18f;
            var y = RigSpec.AxisY + iy * 0.18f;
            if (x * x + (y - RigSpec.AxisY) * (y - RigSpec.AxisY) > 0.85f * 0.85f)
                continue;
            samples++;
            var point = new Vector3(x, y, stationZ);
            if (leaves.Any(leaf => ContainsAabb(leaf, point, 0.04f)))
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

    private static IEnumerable<(string Name, float KPa)> Loads()
    {
        yield return ("vacuum", RigSpec.DesignDeltaKPa);
        yield return ("overpressure", RigSpec.OverpressureKPa);
    }

    private static AirlockFinding Finding(string id, string closure, string title, bool ok, string detail) =>
        new(id, closure, title, ok, detail);

    private static AirlockFinding Fail(string id, string closure, string title, string detail) =>
        new(id, closure, title, false, detail);
}
