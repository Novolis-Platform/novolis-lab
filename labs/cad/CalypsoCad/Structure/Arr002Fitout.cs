using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    private sealed record ArrangementFitout(
        float LadderWidth, float LadderOpening, float LadderLanding,
        float PalletLiftWidth, float PalletLiftDepth,
        float[] ArmoryCenters, float LockerWidth, float LockerDepth,
        float WcFore, float WcInboard, float WcWidth, float WcLength,
        float UtilityFore, float UtilityAft, float UtilityInner);

    private static void AddMezzanines(List<CadEntity> entities, CalypsoLockDocument doc, float loa,
        float fore, float available)
    {
        var spec = doc.Arrangement ?? throw new InvalidDataException("Missing ARR-002 fitout.");
        var hold = RequiredCompartment(doc, "HOLD");
        var half = (float)hold.Y1 - WallThickness * 0.5f - 0.05f;
        var depth = (float)doc.Hold!.CatwalkD;
        var aft = fore + depth;
        var lift = -half + spec.PalletLiftWidth;
        var liftFore = aft - spec.PalletLiftDepth;
        var edge = half - spec.LadderWidth - 0.25f;
        var start = fore + spec.LadderLanding;
        var end = start + spec.LadderOpening;
        if (depth > available + 0.001f || end >= liftFore || lift >= 0 || spec.LadderWidth <= 0)
            throw new InvalidDataException("Mezzanine openings overlap or extend into cargo.");
        var decks = DeckStructureElevations(doc);
        foreach (var deck in new[] { 0, 1 })
        {
            var up = decks[deck + 1];
            var id = deck == 0 ? "cargo-catwalk-d0" : "cargo-catwalk-dp1";
            void Plate(string suffix, float x0, float x1, float z0, float z1)
            {
                var plate = MakeSolid(id + suffix, LayerCargo, ShapeCargo,
                    LockToWorld((x0 + x1) / 2, up - 0.06f, (z0 + z1) / 2, loa),
                    new((x1 - x0) / 2, 0.06f, (z1 - z0) / 2), [0.42f, 0.46f, 0.50f],
                    "cargo-catwalk", "P-" + SanitizePartId(id + suffix));
                plate.Deck = deck;
                plate.Properties!["cargoCatwalk"] = JsonSerializer.SerializeToElement(true);
                plate.Properties["catwalkLevel"] = JsonSerializer.SerializeToElement(deck);
                plate.Properties["catwalkDepthM"] = JsonSerializer.SerializeToElement(depth);
                entities.Add(plate);
            }

            // Split the floor around all three shafts. No solid runs through a landing.
            Plate("-landing", -half, half, fore, start);
            Plate("-between-ladders", -edge, edge, start, end);
            Plate("", -half, half, end, liftFore);
            Plate("-aft", lift, half, liftFore, aft);
            void Guard(string name, float x, float z, float hx, float hz) =>
                AddCargoCatwalkBox(entities, id + "-" + name, deck, LockToWorld(x, up + 1.05f, z, loa),
                    new(hx, 0.035f, hz), [0.65f, 0.53f, 0.21f], name);

            Guard("rail-aft", (half + lift) / 2, aft, (half - lift) / 2, 0.035f);
            Guard("lift-gate", (lift - half) / 2, liftFore, spec.PalletLiftWidth / 2, 0.035f);
            Guard("lift-rail", lift, (liftFore + aft) / 2, 0.035f, spec.PalletLiftDepth / 2);
            foreach (var side in new[] { -1, 1 })
            {
                var label = side < 0 ? "port" : "stbd";
                var x = side * (half + edge) / 2;
                Guard("rail-" + label, side * half, (fore + aft) / 2, 0.035f, depth / 2);
                Guard("handhold-" + label, side * edge, (start + end) / 2, 0.035f, (end - start) / 2);
                Guard("ladder-gate-" + label, x, end, (half - edge) / 2, 0.035f);
                AddCargoCatwalkLadder(entities, id + "-ladder-" + label, deck, deck - 1, label,
                    x, end - 0.25f, decks[deck] + 0.08f, up + 0.02f, spec.LadderWidth, loa);
            }
        }

        var platform = MakeSolid("pallet-lift-platform", LayerCargo, ShapeCargo,
            LockToWorld((lift - half) / 2, decks[0] + 0.05f, (liftFore + aft) / 2, loa),
            new(spec.PalletLiftWidth / 2 - 0.06f, 0.05f, spec.PalletLiftDepth / 2 - 0.06f),
            [0.2f, 0.58f, 0.34f], "goods-only", "P-PALLET-LIFT");
        platform.Deck = -1;
        platform.Properties!["stops"] = JsonSerializer.SerializeToElement(decks);
        entities.Add(platform);
        foreach (var side in new[] { -1, 1 })
        {
            var x = (lift - half + side * (spec.PalletLiftWidth - 0.05f)) / 2;
            var high = decks[2] + 1.1f;
            entities.Add(MakeSolid($"pallet-guide-{side}", LayerCargo, ShapeCargo,
                LockToWorld(x, (decks[0] + high) / 2, aft - 0.12f, loa),
                new(0.024f, (high - decks[0]) / 2, 0.06f), [0.38f, 0.48f, 0.56f],
                "pallet-lift-guide", $"P-PALLET-GUIDE-{side}"));
        }
        AddArrangementFixtures(entities, doc, spec, loa, decks);
    }

    private static void AddArrangementFixtures(List<CadEntity> entities, CalypsoLockDocument doc,
        ArrangementFitout spec, float loa, IReadOnlyList<float> decks)
    {
        void Part(string id, int deck, float x, float up, float z, float width, float height, float depth)
        {
            var part = MakeSolid(id, LayerUtil, ShapeUtil, LockToWorld(x, up, z, loa),
                new(width / 2, height / 2, depth / 2), [0.40f, 0.58f, 0.62f],
                "arrangement-fitout", "P-" + SanitizePartId(id));
            part.Deck = deck;
            entities.Add(part);
        }

        var face = (float)RequiredCompartment(doc, "CROSSING").Z0 - WallThickness / 2;
        var names = new[] { "P2", "P1", "S1", "S2" };
        for (var i = 0; i < names.Length; i++)
        {
            var x = spec.ArmoryCenters[i];
            var id = "armory-" + names[i];
            Part(id + "-case", 0, x, decks[1] + 1.05f, face - spec.LockerDepth / 2 - 0.04f,
                spec.LockerWidth, 2.1f, spec.LockerDepth);
            foreach (var (name, offset, height) in new[] { ("armor", 0.65f, 1.28f), ("stunners", 1.7f, 0.78f) })
            {
                Part(id + "-" + name + "-door", 0, x, decks[1] + offset, face - 0.02f, spec.LockerWidth - 0.04f, height, 0.04f);
                Part(id + "-" + name + "-hinge", 0, x - spec.LockerWidth / 2 + 0.01f, decks[1] + offset, face - 0.02f, 0.02f, height, 0.04f);
            }
        }

        foreach (var door in doc.Hatches!.Where(h => h.Id?.StartsWith("D3-", StringComparison.Ordinal) == true))
        {
            var x = (float)door.Y;
            var up = decks[1] + (float)door.ClearH / 2;
            var z = (float)door.Z;
            var w = (float)door.ClearW;
            var h = (float)door.ClearH;
            var inner = x - Math.Sign(x) * 0.11f;
            foreach (var sign in new[] { -1, 1 })
            {
                Part($"{door.Id}-jamb-{sign}", 0, inner, up, z + sign * (w + 0.10f) / 2, 0.204f, h, 0.10f);
                Part($"{door.Id}-rim-{sign}", 0, inner, up + sign * (h + 0.10f) / 2, z, 0.204f, 0.10f, w + 0.20f);
            }
            Part($"{door.Id}-pressure-leaf", 0, x - Math.Sign(x) * 0.05f, up, z, 0.08f, h, w);
            entities[^1].Properties!["closureFor"] = JsonSerializer.SerializeToElement(door.Id);
        }

        var floor = decks[0];
        var room = RequiredCompartment(doc, "UTILITY_M1");
        var outer = (float)room.Y1;
        var span = outer - spec.UtilityInner;
        var mid = (spec.UtilityFore + spec.UtilityAft) / 2;
        foreach (var side in new[] { -1, 1 })
        {
            var id = side < 0 ? "laundry" : "workshop";
            var x = side * (outer - span / 2);
            Part(id + "-fore", -1, x, floor + 1.35f, spec.UtilityFore, span, 2.7f, 0.08f);
            Part(id + "-aft", -1, x, floor + 1.35f, spec.UtilityAft, span, 2.7f, 0.08f);
            Part(id + "-partition", -1, side * spec.UtilityInner, floor + 1.35f, mid, 0.08f, 2.7f, spec.UtilityAft - spec.UtilityFore);
            Part(id + (side < 0 ? "-washer" : "-bench"), -1, x, floor + 0.45f, spec.UtilityFore + 0.55f, 1.6f, 0.90f, 0.88f);
        }

        var wc = spec.WcInboard + spec.WcWidth / 2;
        var station = spec.WcFore + spec.WcLength / 2;
        Part("wc-fore", -1, wc, floor + 1.05f, spec.WcFore - 0.02f, spec.WcWidth, 2.1f, 0.04f);
        Part("wc-aft", -1, wc, floor + 1.05f, spec.WcFore + spec.WcLength + 0.02f, spec.WcWidth, 2.1f, 0.04f);
        Part("wc-sliding-leaf", -1, spec.WcInboard - 0.02f, floor + 1.05f, station - 0.4f, 0.04f, 2.1f, 0.8f);
        Part("wc-pocket", -1, spec.WcInboard - 0.02f, floor + 1.05f, station + 0.4f, 0.04f, 2.1f, 0.8f);
        Part("wc-pan", -1, wc, floor + 0.22f, station + 0.4f, 0.42f, 0.44f, 0.64f);
        Part("wc-vent", -1, wc, floor + 2.16f, station, 0.12f, 0.12f, spec.WcLength);
        Part("brown-water-tank", -1, wc - 0.18f, floor - 0.32f, station, 0.42f, 0.24f, spec.WcLength);
        Part("wc-drain", -1, wc, floor - 0.10f, station + 0.4f, 0.06f, 0.20f, 0.06f);
    }

    private static void RecessArrangementWalls(List<CadEntity> entities, CalypsoLockDocument doc, float loa)
    {
        var spec = doc.Arrangement!;
        var collar = doc.Systems!.Docking!.Collar!;
        var aft = loa / 2 - (float)RequiredCompartment(doc, "BRIDGE").Z0;
        var wall = entities.Single(e => e.Kind == "wall" && e.Name!.StartsWith("w-BRIDGE-", StringComparison.Ordinal)
            && e.A![0] < -1 && e.B![0] > 1 && MathF.Abs(e.A[2] - aft) < 0.15f);
        var radius = (float)doc.Systems.Docking.CollarClearDiameter / 2;
        var x = (float)collar.Y;
        var sill = (float)collar.Up - radius;
        var head = (float)collar.Up + radius;
        var floor = wall.A![1];
        var axis = wall.A[2];
        entities.Remove(wall);
        void Liner(string name, float x0, float x1, float y, float height)
        {
            var piece = CloneEntity(wall);
            piece.Id = Guid.NewGuid();
            piece.Name = wall.Name + "-" + name;
            piece.A = [x0, y, axis];
            piece.B = [x1, y, axis];
            piece.Height = height;
            entities.Add(piece);
        }
        Liner("port", wall.A[0], x - radius, floor, wall.Height);
        Liner("stbd", x + radius, wall.B![0], floor, wall.Height);
        Liner("sill", x - radius, x + radius, floor, sill - floor);
        Liner("head", x - radius, x + radius, head, floor + wall.Height - head);

        // Move the liner outboard locally. Split at the recess ends rather than
        // narrowing the room or displacing the full wall into the aft taper.
        var z0 = loa / 2 - spec.WcFore + 0.12f;
        var z1 = z0 - spec.WcLength - 0.24f;
        var back = spec.WcInboard + spec.WcWidth + WallThickness / 2;
        foreach (var segment in entities.Where(e => e.Kind == "wall" && e.Name!.StartsWith("w-HOLD-", StringComparison.Ordinal)
                     && e.A![0] > 0 && e.B![0] > 0 && e.A[2] > z1 && e.B[2] < z0 && e.A[2] > e.B[2]).ToList())
        {
            var a = segment.A!;
            var b = segment.B!;
            var points = new List<float[]> { a };
            foreach (var z in new[] { z0 + 0.2f, z0, z1, z1 - 0.2f })
                if (z < a[2] && z > b[2])
                    points.Add([a[0], a[1], z]);
            points.Add(b);
            entities.Remove(segment);
            foreach (var p in points)
                if (p[2] <= z0 && p[2] >= z1)
                    p[0] = back;
            for (var i = 1; i < points.Count; i++)
            {
                var piece = CloneEntity(segment);
                piece.Id = Guid.NewGuid();
                piece.Name = segment.Name + "-recess-" + i;
                piece.A = points[i - 1];
                piece.B = points[i];
                entities.Add(piece);
            }
        }
    }

    // Generic wall projection snaps a hatch to the midpoint of a single segment.
    // These openings cross multiple liner segments or multiple deck elevations.
    private static void CutArrangementDoors(List<CadEntity> entities, CalypsoLockDocument doc,
        float loa, IReadOnlyList<float> floors)
    {
        var doors = entities.Where(e => e.Kind == "opening").ToDictionary(e => e.Name!);
        foreach (var hatch in doc.Hatches!.Where(h => h.Id is not null &&
            (h.Id.StartsWith("STAIR-ACCESS-") || h.Id.StartsWith("D1-") ||
             h.Id.StartsWith("D2-") || h.Id.StartsWith("D3-"))))
        {
            var door = doors[hatch.Id!];
            var center = LockToWorld((float)hatch.Y, floors[door.Deck + 1] + (float)hatch.ClearH / 2, (float)hatch.Z, loa);
            door.Footprint = BuildHatchFootprint(center, (float)hatch.ClearW, (float)hatch.ClearH, hatch.Normal);
        }

        void Cut(string prefix, bool transverse, float plane, CadEntity[] openings)
        {
            var along = transverse ? 0 : 2;
            var normal = 2 - along;
            var walls = entities.Where(e => e.Kind == "wall" && e.Name!.StartsWith(prefix, StringComparison.Ordinal)
                && Math.Abs(e.A![normal] - plane) < .21f && Math.Abs(e.B![normal] - plane) < .21f
                && Math.Abs(e.A[normal] - e.B[normal]) < .001f).ToArray();
            if (walls.Length == 0 || openings.Length == 0)
                throw new InvalidDataException($"Missing liner or door schedule for {prefix}");
            var ends = walls.SelectMany(w => new[] { w.A![along], w.B![along] }).ToArray();
            var bottom = walls.Min(w => w.A![1]);
            var top = walls.Max(w => w.A![1] + w.Height);
            var axis = walls[0].A![normal];
            foreach (var wall in walls) entities.Remove(wall);
            var index = 0;
            float[] Point(float u, float y) => transverse ? [u, y, axis] : [axis, y, u];
            CadEntity? Piece(float a, float b, float low, float high)
            {
                if (b - a < .001f || high - low < .001f) return null;
                var piece = CloneEntity(walls[0]);
                piece.Id = Guid.NewGuid();
                piece.Name = walls[0].Name + "-cut-" + index++;
                piece.A = Point(a, low);
                piece.B = Point(b, low);
                piece.Height = high - low;
                entities.Add(piece);
                return piece;
            }
            var widthStart = openings[0].Footprint!.Min(p => p[along]);
            var widthEnd = openings[0].Footprint!.Max(p => p[along]);
            var left = Piece(ends.Min(), widthStart, bottom, top);
            var right = Piece(widthEnd, ends.Max(), bottom, top);
            foreach (var door in openings.OrderBy(d => d.Deck))
            {
                var fp = door.Footprint!;
                var low = fp.Min(p => p[1]);
                var a = fp.Min(p => p[along]);
                var b = fp.Max(p => p[along]);
                var high = low + door.Height;
                if (a < ends.Min() - .001f || b > ends.Max() + .001f || low < bottom - .001f || high > top + .001f)
                    throw new InvalidDataException($"Door {door.Name} outside {prefix}");
                Piece(a, b, bottom, low);
                if (Math.Abs(a - widthStart) > .001f || Math.Abs(b - widthEnd) > .001f)
                    throw new InvalidDataException($"Misaligned openings in {prefix}");
                door.HostWallId = (left ?? right ?? throw new InvalidDataException(prefix)).Id;
                bottom = high;
            }
            Piece(widthStart, widthEnd, bottom, top);
        }

        foreach (var (id, schedule) in new[] { ("STAIRS_P", "STAIR-ACCESS-"), ("ELEV_S", "ELEV-S-DOOR-") })
        {
            var core = RequiredCompartment(doc, id);
            Cut("w-" + id + "-", false, (float)(id == "STAIRS_P" ? core.Y1 : core.Y0),
                doors.Values.Where(e => e.Name!.StartsWith(schedule)).ToArray());
        }
        foreach (var (side, suffix) in new[] { ("P", "port"), ("S", "stbd") })
        {
            var a = "AIRLOCK_A_" + suffix;
            var b = "AIRLOCK_B_" + suffix;
            var inner = doors["D1-" + side];
            var transfer = doors["D2-" + side];
            var outer = doors["D3-" + side];
            Cut("w-" + a + "-", false, OpeningFootprintCenter(inner).X, [inner]);
            Cut("w-" + a + "-", true, OpeningFootprintCenter(transfer).Z, [transfer]);
            Cut("w-" + b + "-", true, OpeningFootprintCenter(transfer).Z, [transfer]);
            Cut("shared-compartment-wall-d0-" + a + "-" + b, true, OpeningFootprintCenter(transfer).Z, [transfer]);
            Cut("w-" + b + "-", false, OpeningFootprintCenter(outer).X, [outer]);
        }
    }
}
