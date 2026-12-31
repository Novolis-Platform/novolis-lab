using System.Numerics;
using CalypsoCad.Structure;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Review;

/// <summary>
/// Measures installed hatch solids. Generator tags are hints; the gasket,
/// sill, leaf, and swing path are the proof.
/// </summary>
internal static class CalypsoHatchGeometryChecks
{
    internal readonly record struct Result(string Name, bool Ok, string Detail);

    private readonly record struct Solid(string Name, Vector3 C, Vector3 H)
    {
        public Vector3 Min => C - H;
        public Vector3 Max => C + H;
        public bool Intersects(Solid other, float clearance)
        {
            var overlap = Vector3.Min(Max, other.Max) - Vector3.Max(Min, other.Min);
            return overlap.X > clearance && overlap.Y > clearance && overlap.Z > clearance;
        }
    }

    public static IEnumerable<Result> Evaluate(CadDocument doc)
    {
        var openings = doc.Entities.Where(e => e.Kind == "opening" && e.Name is not null).ToList();
        var slam = openings.Where(o => Mechanism(o) == "slam-shut").ToList();
        var sliding = openings.Where(o => Mechanism(o) is "opposed-sliding" or "stacked-aft-sliding").ToList();
        var solids = Solids(doc);
        var walls = Walls(doc);
        var meshes = Meshes(doc);

        yield return RatedCounts(slam, sliding, doc);
        yield return LeftoverOutfitFrames(doc);
        yield return SlamSizesAndSills(slam, solids);
        yield return SlamFramesAndGaskets(slam, solids);
        yield return SlamClosedSeats(slam, solids);
        yield return SlamParkedLeaves(slam, solids, walls, meshes);
        yield return SlamSwingArcs(slam, solids, walls, meshes);
        yield return SlamApertures(slam, walls, meshes);
        yield return SlidingLeavesAndRebates(sliding, solids);
        yield return SlidingApertures(sliding, walls, meshes);
        yield return SlidingTravel(sliding, solids, walls, meshes);
    }

    private static Result RatedCounts(
        IReadOnlyList<CadEntity> slam,
        IReadOnlyList<CadEntity> sliding,
        CadDocument doc)
    {
        var leaves = doc.Entities.Count(e => e.Name?.EndsWith("-swing-leaf", StringComparison.Ordinal) == true);
        var halves = doc.Entities.Count(e => e.Name?.Contains("-pressure-leaf-", StringComparison.Ordinal) == true);
        var ok = slam.Count == 32 && sliding.Count == 6 && leaves == 32 && halves == 12;
        return new Result(
            "32 slam doors and six sliding doors are installed",
            ok,
            $"slam={slam.Count} sliding={sliding.Count} swingLeaves={leaves} slidingHalves={halves}");
    }

    private static Result LeftoverOutfitFrames(CadDocument doc)
    {
        var leftover = doc.Entities
            .Where(e => e.Name?.StartsWith("outfit-hatch-", StringComparison.OrdinalIgnoreCase) == true)
            .Select(e => e.Name!)
            .ToList();
        return new Result(
            "legacy outfit hatch frames are gone",
            leftover.Count == 0,
            leftover.Count == 0 ? "0 leftover outfit-hatch solids" : string.Join(", ", leftover.Take(8)));
    }

    private static Result SlamSizesAndSills(IReadOnlyList<CadEntity> slam, IReadOnlyList<Solid> solids)
    {
        var failures = new List<string>();
        foreach (var door in slam)
        {
            var id = door.Name!;
            var size = HatchCatalog.SizeClass(id);
            if (size is null || !TryOpening(door, out var clear, out var alongX))
            {
                failures.Add($"{id}:opening");
                continue;
            }

            var (ew, eh) = HatchCatalog.Clear(size);
            var width = alongX ? clear.X1 - clear.X0 : clear.Z1 - clear.Z0;
            if (MathF.Abs(width - ew) > 0.002f || MathF.Abs(door.Height - eh) > 0.002f)
                failures.Add($"{id}:clear {width:0.###}x{door.Height:0.###}");

            var sill = solids.FirstOrDefault(s => s.Name == id + "-sill");
            if (sill.Name is null)
            {
                failures.Add($"{id}:sill-missing");
                continue;
            }

            var expect = HatchCatalog.Sill(id);
            var height = sill.H.Y * 2f;
            var deck = DeckOf(clear.Y0);
            if (MathF.Abs(height - expect) > 0.002f || MathF.Abs(sill.Min.Y - deck) > 0.003f)
                failures.Add($"{id}:sill {height:0.###} bottom {sill.Min.Y:0.###}");
        }

        return FailOrOk("slam clears and sill lips match S/M/L", failures, $"checked={slam.Count}");
    }

    private static Result SlamFramesAndGaskets(IReadOnlyList<CadEntity> slam, IReadOnlyList<Solid> solids)
    {
        var failures = new List<string>();
        foreach (var door in slam)
        {
            var id = door.Name!;
            foreach (var part in new[] { "sill", "lintel", "jamb-hinge", "jamb-latch", "gasket", "swing-leaf", "hinge-0-pin" })
            {
                if (solids.All(s => s.Name != id + "-" + part))
                    failures.Add($"{id}-{part}");
            }
        }

        return FailOrOk("slam module frames, gaskets, and leaves are present", failures, $"checked={slam.Count}");
    }

    private static Result SlamClosedSeats(IReadOnlyList<CadEntity> slam, IReadOnlyList<Solid> solids)
    {
        var failures = new List<string>();
        foreach (var door in slam)
        {
            var id = door.Name!;
            if (!TryPoint(door, "closedCenter", out var closed)
                || !TryOpening(door, out var clear, out var alongX))
            {
                failures.Add($"{id}:closedCenter");
                continue;
            }

            var gasket = solids.FirstOrDefault(s => s.Name == id + "-gasket");
            var leaf = solids.FirstOrDefault(s => s.Name == id + "-swing-leaf");
            var hinge = solids.FirstOrDefault(s => s.Name == id + "-hinge-0-pin");
            if (gasket.Name is null || leaf.Name is null || hinge.Name is null)
            {
                failures.Add($"{id}:seat-parts");
                continue;
            }

            var gap = Vector3.Distance(closed, gasket.C);
            var expectGap = HatchCatalog.LeafHalfT + HatchCatalog.GasketT * 0.5f;
            var openingCenter = new Vector3((clear.X0 + clear.X1) * 0.5f, closed.Y, (clear.Z0 + clear.Z1) * 0.5f);
            var seat = closed - openingCenter;
            seat.Y = 0;
            var gasketSeat = gasket.C - openingCenter;
            gasketSeat.Y = 0;
            if (MathF.Abs(gap - expectGap) > 0.004f
                || seat.Length() < 0.04f
                || Vector3.Dot(Vector3.Normalize(seat), Vector3.Normalize(gasketSeat)) < 0.95f)
            {
                failures.Add($"{id}:gap {gap:0.###}");
            }

            var closedBottom = closed.Y - leaf.H.Y;
            var expectBottom = DeckOf(clear.Y0) + HatchCatalog.Sill(id) - HatchCatalog.LeafLap;
            if (MathF.Abs(closedBottom - expectBottom) > 0.004f)
                failures.Add($"{id}:closedBottom {closedBottom:0.###}");

            if (MathF.Abs(hinge.C.Y - (closedBottom + 0.18f)) > 0.02f)
                failures.Add($"{id}:hinge");

            _ = alongX;
        }

        return FailOrOk("closed slam leaves seat on the gasket face", failures, $"checked={slam.Count}");
    }

    private static Result SlamParkedLeaves(
        IReadOnlyList<CadEntity> slam,
        IReadOnlyList<Solid> solids,
        IReadOnlyList<Solid> walls,
        IReadOnlyList<Mesh> meshes)
    {
        var failures = new List<string>();
        foreach (var door in slam)
        {
            var id = door.Name!;
            if (!TryPoint(door, "parkedCenter", out var parked) || !TryOpening(door, out var clear, out _))
            {
                failures.Add($"{id}:parkedCenter");
                continue;
            }

            var leaf = solids.FirstOrDefault(s => s.Name == id + "-swing-leaf");
            if (leaf.Name is null)
            {
                failures.Add($"{id}:leaf");
                continue;
            }

            if (Vector3.Distance(leaf.C, parked) > 0.003f)
                failures.Add($"{id}:parked-pose");

            var expectBottom = DeckOf(clear.Y0) + HatchCatalog.Sill(id) - HatchCatalog.LeafLap + HatchCatalog.HingeRise;
            if (MathF.Abs(leaf.Min.Y - expectBottom) > 0.004f)
                failures.Add($"{id}:parkBottom {leaf.Min.Y:0.###}");

            var hits = Hits(leaf, id, door, solids, walls, meshes, ignoreHost: true);
            if (hits.Count > 0)
                failures.Add($"{id}:parked←{string.Join("/", hits.Take(4))}");
        }

        return FailOrOk("parked slam leaves clear walls, decks, and furniture", failures, $"checked={slam.Count}");
    }

    private static Result SlamSwingArcs(
        IReadOnlyList<CadEntity> slam,
        IReadOnlyList<Solid> solids,
        IReadOnlyList<Solid> walls,
        IReadOnlyList<Mesh> meshes)
    {
        var failures = new List<string>();
        foreach (var door in slam)
        {
            var id = door.Name!;
            if (!TryPoint(door, "closedCenter", out var closed)
                || !TryPoint(door, "parkedCenter", out var parked)
                || !TryPoint(door, "pivot", out var pivot)
                || !TryOpening(door, out var clear, out var alongX))
            {
                failures.Add($"{id}:swing-tags");
                continue;
            }

            var leaf = solids.FirstOrDefault(s => s.Name == id + "-swing-leaf");
            if (leaf.Name is null)
            {
                failures.Add($"{id}:leaf");
                continue;
            }

            var size = HatchCatalog.SizeClass(id)!;
            var (w, h) = HatchCatalog.Clear(size);
            var leafW = w + 2f * HatchCatalog.LeafLap;
            var leafH = h + 2f * HatchCatalog.LeafLap;
            var closedHalf = alongX
                ? new Vector3(leafW * 0.5f, leafH * 0.5f, HatchCatalog.LeafHalfT)
                : new Vector3(HatchCatalog.LeafHalfT, leafH * 0.5f, leafW * 0.5f);
            var closedRel = closed - pivot;
            closedRel.Y = 0;
            var parkedRel = parked - pivot;
            parkedRel.Y = 0;
            var cross = closedRel.X * parkedRel.Z - closedRel.Z * parkedRel.X;
            var sweep = MathF.Atan2(parkedRel.Z, parkedRel.X) - MathF.Atan2(closedRel.Z, closedRel.X);
            while (sweep > MathF.PI) sweep -= MathF.Tau;
            while (sweep < -MathF.PI) sweep += MathF.Tau;
            if (MathF.Abs(sweep) < 0.2f)
                sweep = cross < 0 ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
            if (door.Properties is not null
                && door.Properties.TryGetValue("swingSign", out var swingValue)
                && swingValue.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                var swingSign = swingValue.GetSingle();
                if (MathF.Abs(swingSign) > 0.5f && MathF.Abs(MathF.Abs(sweep) - MathF.PI) < 0.2f)
                    sweep = MathF.Sign(swingSign) * MathF.PI;
            }

            var hits = new List<string>();
            for (var step = 1; step <= 8; step++)
            {
                var t = step / 8f;
                var ang = sweep * t;
                var cos = MathF.Cos(ang);
                var sin = MathF.Sin(ang);
                var swung = new Vector3(
                    pivot.X + closedRel.X * cos - closedRel.Z * sin,
                    closed.Y + HatchCatalog.HingeRise * t,
                    pivot.Z + closedRel.X * sin + closedRel.Z * cos);
                var half = RotatedAabbHalf(closedHalf, ang);
                var sample = new Solid(id + " swing", swung, half);
                hits.AddRange(Hits(sample, id, door, solids, walls, meshes, ignoreHost: true, closedHalf, ang)
                    .Select(n => n + "@" + step));
            }

            if (hits.Count > 0)
                failures.Add($"{id}:{string.Join("/", hits.Distinct().Take(5))}");
        }

        return FailOrOk("slam leaves swing clear of walls, decks, and furniture", failures, $"checked={slam.Count}");
    }

    private static Result SlamApertures(
        IReadOnlyList<CadEntity> slam,
        IReadOnlyList<Solid> walls,
        IReadOnlyList<Mesh> meshes)
    {
        var failures = new List<string>();
        foreach (var door in slam)
        {
            if (!TryOpening(door, out var clear, out var alongX))
            {
                failures.Add($"{door.Name}:opening");
                continue;
            }

            var clearSolid = ApertureSolid(door.Name!, clear, alongX);
            var blocked = walls.Where(w => !HostWall(w, door, clearSolid) && w.Intersects(clearSolid, 0.01f)).Select(w => w.Name)
                .Concat(MeshHits(clearSolid, meshes).Where(n => !(n.StartsWith("bh-", StringComparison.Ordinal) && HostMesh(n, door, meshes))))
                .Distinct()
                .ToList();
            if (blocked.Count > 0)
                failures.Add($"{door.Name}←{string.Join("/", blocked.Take(4))}");
        }

        return FailOrOk("slam apertures clear walls and mesh", failures, $"checked={slam.Count}");
    }

    private static Result SlidingLeavesAndRebates(IReadOnlyList<CadEntity> sliding, IReadOnlyList<Solid> solids)
    {
        var failures = new List<string>();
        foreach (var door in sliding)
        {
            var id = door.Name!;
            if (!TryOpening(door, out var clear, out _))
            {
                failures.Add($"{id}:opening");
                continue;
            }

            foreach (var sign in new[] { "-1", "1" })
            {
                var leaf = solids.FirstOrDefault(s => s.Name == $"{id}-pressure-leaf-{sign}");
                if (leaf.Name is null)
                {
                    failures.Add($"{id}:leaf{sign}");
                    continue;
                }

                if (MathF.Abs(leaf.Min.Y - (DeckOf(clear.Y0) - HatchCatalog.SlideRebate)) > 0.003f)
                    failures.Add($"{id}:rebate {leaf.Min.Y:0.###}");
            }

            if (solids.All(s => s.Name != id + "-sill-rebate") || solids.All(s => s.Name != id + "-gasket"))
                failures.Add($"{id}:rebate-or-gasket");
        }

        return FailOrOk("sliding leaves drop into the 10 mm deck rebate", failures, $"checked={sliding.Count}");
    }

    private static Result SlidingApertures(
        IReadOnlyList<CadEntity> sliding,
        IReadOnlyList<Solid> walls,
        IReadOnlyList<Mesh> meshes)
    {
        var failures = new List<string>();
        foreach (var door in sliding)
        {
            if (!TryOpening(door, out var clear, out var alongX))
            {
                failures.Add($"{door.Name}:opening");
                continue;
            }

            var clearSolid = ApertureSolid(door.Name!, clear, alongX);
            var blocked = walls.Where(w => !HostWall(w, door, clearSolid) && w.H.Y > 0.05f && w.Intersects(clearSolid, 0.01f)).Select(w => w.Name)
                .Concat(MeshHits(clearSolid, meshes).Where(n => !(n.StartsWith("bh-", StringComparison.Ordinal) && HostMesh(n, door, meshes))))
                .Distinct()
                .ToList();
            if (blocked.Count > 0)
                failures.Add($"{door.Name}←{string.Join("/", blocked.Take(4))}");
        }

        return FailOrOk("sliding apertures clear walls and mesh", failures, $"checked={sliding.Count}");
    }

    private static Result SlidingTravel(
        IReadOnlyList<CadEntity> sliding,
        IReadOnlyList<Solid> solids,
        IReadOnlyList<Solid> walls,
        IReadOnlyList<Mesh> meshes)
    {
        var failures = new List<string>();
        foreach (var door in sliding)
        {
            var id = door.Name!;
            var dressing = id.StartsWith("D1-", StringComparison.Ordinal);
            foreach (var sign in new[] { "-1", "1" })
            {
                var leaf = solids.FirstOrDefault(s => s.Name == $"{id}-pressure-leaf-{sign}");
                if (leaf.Name is null)
                {
                    failures.Add($"{id}:leaf{sign}");
                    continue;
                }

                var along = id.StartsWith("D2-", StringComparison.Ordinal) ? Vector3.UnitX : -Vector3.UnitZ;
                var dir = dressing ? -Vector3.UnitZ : (sign == "-1" ? -along : along);
                var moved = leaf.C + dir * 0.31f;
                var min = Vector3.Min(leaf.Min, moved - leaf.H);
                var max = Vector3.Max(leaf.Max, moved + leaf.H);
                var swept = new Solid(leaf.Name + " slide", (min + max) * 0.5f, (max - min) * 0.5f);
                var hits = Hits(swept, id, door, solids, walls, meshes, ignoreHost: true)
                    .Where(n => !n.Contains("-pressure-leaf-", StringComparison.Ordinal))
                    .ToList();
                if (hits.Count > 0)
                    failures.Add($"{leaf.Name}←{string.Join("/", hits.Take(4))}");
            }
        }

        return FailOrOk("sliding leaves retract clear of walls and furniture", failures, $"checked={sliding.Count}");
    }

    private static List<string> Hits(
        Solid volume,
        string id,
        CadEntity door,
        IReadOnlyList<Solid> solids,
        IReadOnlyList<Solid> walls,
        IReadOnlyList<Mesh> meshes,
        bool ignoreHost,
        Vector3? closedHalf = null,
        float ang = 0f)
    {
        var hits = new List<string>();
        foreach (var solid in solids)
        {
            if (OwnPart(solid.Name, id))
                continue;
            var hit = closedHalf is { } leafHalf
                ? ObbIntersectsAabb(volume.C, leafHalf, ang, solid, 0.012f)
                : volume.Intersects(solid, 0.012f);
            if (hit)
                hits.Add(solid.Name);
        }

        foreach (var wall in walls)
        {
            if (wall.H.Y <= 0.05f)
                continue;
            if (ignoreHost && HostWall(wall, door, volume))
                continue;
            var wallHit = closedHalf is { } leafHalf
                ? ObbIntersectsAabb(volume.C, leafHalf, ang, wall, 0.012f)
                : volume.Intersects(wall, 0.012f);
            if (wallHit)
                hits.Add(wall.Name);
        }

        foreach (var mesh in closedHalf is { } leafHalf
                     ? MeshHitsObb(volume.C, leafHalf, ang, meshes)
                     : MeshHits(volume, meshes))
        {
            if (ignoreHost && mesh.StartsWith("bh-", StringComparison.Ordinal) && HostMesh(mesh, door, meshes))
                continue;
            hits.Add(mesh);
        }

        return hits.Distinct().ToList();
    }

    private static bool HostWall(Solid wall, CadEntity door, Solid volume)
    {
        if (!TryOpening(door, out var clear, out _))
            return false;
        var opening = new Solid(door.Name ?? "opening",
            new Vector3((clear.X0 + clear.X1) * 0.5f, (clear.Y0 + clear.Y1) * 0.5f, (clear.Z0 + clear.Z1) * 0.5f),
            new Vector3((clear.X1 - clear.X0) * 0.5f + 0.12f, (clear.Y1 - clear.Y0) * 0.5f + 0.12f, (clear.Z1 - clear.Z0) * 0.5f + 0.12f));
        return wall.Intersects(opening, 0.01f);
    }

    private static bool HostMesh(string name, CadEntity door, IReadOnlyList<Mesh> meshes)
    {
        if (!TryOpening(door, out var clear, out _))
            return false;
        var mesh = meshes.FirstOrDefault(m => m.Name == name);
        if (mesh.Vertices is null)
            return false;
        var cx = (clear.X0 + clear.X1) * 0.5f;
        var cz = (clear.Z0 + clear.Z1) * 0.5f;
        return mesh.Vertices.Any(v => MathF.Abs(v.X - cx) < 0.40f && MathF.Abs(v.Z - cz) < 0.40f);
    }

    private static bool OwnPart(string name, string id) =>
        name.StartsWith(id + "-", StringComparison.Ordinal)
        || name.StartsWith("outfit-hatch-", StringComparison.Ordinal) && name.Contains(id, StringComparison.Ordinal);

    private static Solid ApertureSolid(string name, Bounds clear, bool alongX)
    {
        var c = new Vector3((clear.X0 + clear.X1) * 0.5f, (clear.Y0 + clear.Y1) * 0.5f + 0.02f, (clear.Z0 + clear.Z1) * 0.5f);
        var h = alongX
            ? new Vector3((clear.X1 - clear.X0) * 0.5f - 0.03f, (clear.Y1 - clear.Y0) * 0.5f - 0.04f, 0.05f)
            : new Vector3(0.05f, (clear.Y1 - clear.Y0) * 0.5f - 0.04f, (clear.Z1 - clear.Z0) * 0.5f - 0.03f);
        return new Solid(name, c, h);
    }

    private static bool ObbIntersectsAabb(Vector3 center, Vector3 closedHalf, float ang, Solid box, float clearance)
    {
        var cos = MathF.Cos(ang);
        var sin = MathF.Sin(ang);
        var axisX = new Vector3(cos, 0f, sin);
        var axisZ = new Vector3(-sin, 0f, cos);
        var axes = new[] { axisX, Vector3.UnitY, axisZ, Vector3.UnitX, Vector3.UnitZ };
        var aHalf = closedHalf;
        var bC = box.C;
        var bH = box.H - new Vector3(clearance);
        foreach (var axis in axes)
        {
            if (axis.LengthSquared() < 1e-8f)
                continue;
            var aR = MathF.Abs(Vector3.Dot(axisX, axis)) * aHalf.X
                + MathF.Abs(Vector3.Dot(Vector3.UnitY, axis)) * aHalf.Y
                + MathF.Abs(Vector3.Dot(axisZ, axis)) * aHalf.Z;
            var bR = MathF.Abs(axis.X) * bH.X + MathF.Abs(axis.Y) * bH.Y + MathF.Abs(axis.Z) * bH.Z;
            if (MathF.Abs(Vector3.Dot(bC - center, axis)) > aR + bR)
                return false;
        }

        foreach (var a in new[] { axisX, Vector3.UnitY, axisZ })
        foreach (var b in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            var axis = Vector3.Cross(a, b);
            if (axis.LengthSquared() < 1e-8f)
                continue;
            var aR = MathF.Abs(Vector3.Dot(axisX, axis)) * aHalf.X
                + MathF.Abs(Vector3.Dot(Vector3.UnitY, axis)) * aHalf.Y
                + MathF.Abs(Vector3.Dot(axisZ, axis)) * aHalf.Z;
            var bR = MathF.Abs(axis.X) * bH.X + MathF.Abs(axis.Y) * bH.Y + MathF.Abs(axis.Z) * bH.Z;
            if (MathF.Abs(Vector3.Dot(bC - center, axis)) > aR + bR)
                return false;
        }

        return true;
    }

    private static Vector3 RotatedAabbHalf(Vector3 closedHalf, float ang)
    {
        var cos = MathF.Abs(MathF.Cos(ang));
        var sin = MathF.Abs(MathF.Sin(ang));
        return new Vector3(
            closedHalf.X * cos + closedHalf.Z * sin,
            closedHalf.Y,
            closedHalf.X * sin + closedHalf.Z * cos);
    }

    private static Result FailOrOk(string name, List<string> failures, string okDetail) =>
        new(name, failures.Count == 0, failures.Count == 0 ? okDetail : string.Join(", ", failures.Take(10)));

    private static string? Mechanism(CadEntity opening) =>
        opening.Properties is not null
        && opening.Properties.TryGetValue("mechanism", out var value)
        && value.ValueKind == System.Text.Json.JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool TryPoint(CadEntity entity, string key, out Vector3 point)
    {
        point = default;
        if (entity.Properties is null
            || !entity.Properties.TryGetValue(key, out var value)
            || value.ValueKind != System.Text.Json.JsonValueKind.Array
            || value.GetArrayLength() < 3)
            return false;
        point = new Vector3(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle());
        return true;
    }

    private readonly record struct Bounds(float X0, float X1, float Y0, float Y1, float Z0, float Z1);

    private static float DeckOf(float y) =>
        new[] { 0.5f, 4.4f, 8.0f }.OrderBy(d => MathF.Abs(d - y)).First();

    private static bool TryOpening(CadEntity opening, out Bounds bounds, out bool alongX)
    {
        bounds = default;
        alongX = true;
        if (opening.Footprint is not { Count: >= 3 } points)
            return false;
        var xs = points.Select(p => p[0]).ToArray();
        var ys = points.Select(p => p[1]).ToArray();
        var zs = points.Select(p => p[2]).ToArray();
        bounds = new Bounds(xs.Min(), xs.Max(), ys.Min(), ys.Min() + MathF.Max(0.5f, opening.Height), zs.Min(), zs.Max());
        alongX = bounds.X1 - bounds.X0 >= bounds.Z1 - bounds.Z0;
        return true;
    }

    private static List<Solid> Solids(CadDocument doc)
    {
        var list = new List<Solid>();
        foreach (var entity in doc.Entities)
        {
            if (entity.Name is null)
                continue;
            if (entity.Kind != "box" && !HasMotion(entity))
                continue;
            if (!CadBoxGeometry.TryGetBox(entity, out var c, out var h))
                continue;
            list.Add(new Solid(entity.Name, c, new Vector3(MathF.Abs(h.X), MathF.Abs(h.Y), MathF.Abs(h.Z))));
        }

        return list;
    }

    private static List<Solid> Walls(CadDocument doc)
    {
        var list = new List<Solid>();
        foreach (var wall in doc.Entities.Where(e => e.Kind == "wall" && e.Name is not null && e.A is { Length: >= 3 } && e.B is { Length: >= 3 }))
        {
            var a = new Vector3(wall.A![0], wall.A[1], wall.A[2]);
            var b = new Vector3(wall.B![0], wall.B[1], wall.B[2]);
            var height = wall.Height > 0.001f ? wall.Height : 2f;
            var thickness = wall.Thickness > 0.01f ? wall.Thickness : 0.08f;
            var normal = Vector3.Normalize(Vector3.Cross(b - a, Vector3.UnitY));
            if (normal.LengthSquared() < 0.5f)
                continue;
            var c = (a + b + height * Vector3.UnitY) * 0.5f;
            var h = (Vector3.Abs(a - b) + height * Vector3.UnitY + thickness * Vector3.Abs(normal)) * 0.5f;
            list.Add(new Solid(wall.Name!, c, h));
        }

        return list;
    }

    private readonly record struct Mesh(string Name, Vector3[] Vertices, int[] Indices);

    private static List<Mesh> Meshes(CadDocument doc) =>
        doc.Entities
            .Where(e => e.Kind == "mesh" && e.Name is not null && e.MeshVertices is { Count: > 0 } && e.MeshIndices is { Count: > 0 } && !HasMotion(e))
            .Select(e => new Mesh(
                e.Name!,
                e.MeshVertices!.Select(v => new Vector3(v[0], v[1], v[2])).ToArray(),
                e.MeshIndices!.ToArray()))
            .ToList();

    private static IEnumerable<string> MeshHits(Solid volume, IReadOnlyList<Mesh> meshes)
    {
        foreach (var mesh in meshes)
        {
            for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                if (!IntersectsTriangle(volume, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                    continue;
                yield return mesh.Name;
                break;
            }
        }
    }

    private static IEnumerable<string> MeshHitsObb(Vector3 center, Vector3 closedHalf, float ang, IReadOnlyList<Mesh> meshes)
    {
        var cos = MathF.Cos(ang);
        var sin = MathF.Sin(ang);
        Vector3 ToLocal(Vector3 p)
        {
            var d = p - center;
            return new Vector3(d.X * cos + d.Z * sin, d.Y, -d.X * sin + d.Z * cos);
        }

        var local = new Solid("obb", Vector3.Zero, closedHalf);
        foreach (var mesh in meshes)
        {
            for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                if (!IntersectsTriangle(local,
                        ToLocal(mesh.Vertices[mesh.Indices[i]]),
                        ToLocal(mesh.Vertices[mesh.Indices[i + 1]]),
                        ToLocal(mesh.Vertices[mesh.Indices[i + 2]])))
                    continue;
                yield return mesh.Name;
                break;
            }
        }
    }

    private static bool IntersectsTriangle(Solid box, Vector3 a, Vector3 b, Vector3 c)
    {
        a -= box.C;
        b -= box.C;
        c -= box.C;
        var extent = box.H - new Vector3(0.008f);
        bool Separate(Vector3 axis)
        {
            if (axis.LengthSquared() < 1e-10f)
                return false;
            var radius = Vector3.Dot(extent, Vector3.Abs(axis));
            var x = Vector3.Dot(a, axis);
            var y = Vector3.Dot(b, axis);
            var z = Vector3.Dot(c, axis);
            return MathF.Min(x, MathF.Min(y, z)) > radius || MathF.Max(x, MathF.Max(y, z)) < -radius;
        }

        if (Separate(Vector3.UnitX) || Separate(Vector3.UnitY) || Separate(Vector3.UnitZ) || Separate(Vector3.Cross(b - a, c - a)))
            return false;
        foreach (var edge in new[] { b - a, c - b, a - c })
        {
            if (Separate(Vector3.Cross(edge, Vector3.UnitX))
                || Separate(Vector3.Cross(edge, Vector3.UnitY))
                || Separate(Vector3.Cross(edge, Vector3.UnitZ)))
                return false;
        }

        return true;
    }

    private static bool HasMotion(CadEntity entity) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue("motionEnvelope", out var value)
        && value.ValueKind == System.Text.Json.JsonValueKind.True;
}
