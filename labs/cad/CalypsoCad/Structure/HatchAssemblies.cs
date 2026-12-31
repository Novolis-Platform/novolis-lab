using System.Numerics;
using System.Text.Json;
using CalypsoCad.Session;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    private static readonly HashSet<string> WrittenHatchModules = new(StringComparer.OrdinalIgnoreCase);

    private static void StandardizeHatches(CalypsoLockDocument doc)
    {
        foreach (var hatch in doc.Hatches ?? [])
        {
            var id = hatch.Id ?? "";
            var size = HatchCatalog.SizeClass(id);
            if (size is null)
                continue;
            var (w, h) = HatchCatalog.Clear(size);
            var sill = hatch.Up - hatch.ClearH / 2.0;
            hatch.ClearW = w;
            hatch.ClearH = h;
            hatch.Up = sill + h / 2.0;
        }
    }

    private static void WriteHatchModules()
    {
        if (WrittenHatchModules.Count > 0)
            return;
        foreach (var size in new[] { "S", "M", "L" })
        {
            WriteModule(HatchCatalog.ModuleName(size, leftHand: false), BuildSlamModule(size, leftHand: false));
            WriteModule(HatchCatalog.ModuleName(size, leftHand: true), BuildSlamModule(size, leftHand: true));
        }
        WriteModule("slam-accelerator", BuildAcceleratorModule());
        WriteModule("sliding-cycle", BuildSlidingModule(dressing: false));
        WriteModule("sliding-d1", BuildSlidingModule(dressing: true));
        WrittenHatchModules.Add("done");
    }

    private static void WriteModule(string name, CadDocument doc)
    {
        var output = Path.Combine(CalypsoInputs.Output, "modules", name, name + ".cadjson");
        CadDocumentFile.Save(doc, output);
        var books = Environment.GetEnvironmentVariable("CALYPSO_BOOKS_ROOT");
        if (string.IsNullOrWhiteSpace(books) && Directory.Exists(@"D:\repos\books\assets\modules"))
            books = @"D:\repos\books";
        if (string.IsNullOrWhiteSpace(books))
            return;
        var dest = Path.Combine(books, "assets", "modules", name, name + ".cadjson");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(output, dest, overwrite: true);
    }

    private static CadDocument NewModule(string name)
    {
        return new CadDocument
        {
            Name = name,
            Layers = [new CadLayer { Id = LayerDoor, Name = "A-DOOR", Color = [0.7f, 0.55f, 0.3f] }],
            Entities = [],
        };
    }

    private static CadDocument BuildSlamModule(string size, bool leftHand)
    {
        var (w, h) = HatchCatalog.Clear(size);
        var sill = size == "S" ? HatchCatalog.SillS : HatchCatalog.SillPallet;
        var doc = NewModule(HatchCatalog.ModuleName(size, leftHand));
        var hand = leftHand ? -1f : 1f;
        var steelHalf = size == "S" ? 0.105f : size == "L" ? 0.285f : 0.075f;
        AddSlamParts(doc.Entities, prefix: "", w, h, sill, size,
            origin: Vector3.Zero, along: Vector3.UnitX, up: Vector3.UnitY, seat: Vector3.UnitZ,
            hand, parkHalfTurn: false, parkFlat: false, parkAwayFromSeat: false, deck: 0, level: 0, steelHalf);
        return doc;
    }

    private static CadDocument BuildAcceleratorModule()
    {
        var doc = NewModule("slam-accelerator");
        AddAcceleratorParts(doc.Entities, "", Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, 1f, 0);
        return doc;
    }

    private static CadDocument BuildSlidingModule(bool dressing)
    {
        var doc = NewModule(dressing ? "sliding-d1" : "sliding-cycle");
        AddSlidingParts(doc.Entities, "", 1.20f, 1.985f, dressing,
            origin: new Vector3(0f, 0f, 0f), along: Vector3.UnitZ, up: Vector3.UnitY, outward: Vector3.UnitX,
            deck: 0f, openingUp: 1.0075f, level: 0);
        return doc;
    }

    private static void AddPressureBoundaries(List<CadEntity> entities)
    {
        WriteHatchModules();
        foreach (var door in entities.Where(e => e.Kind == "opening" && e.Footprint?.Count >= 3).ToArray())
        {
            var id = door.Name!;
            if (HatchCatalog.IsSliding(id))
            {
                TagSliding(door);
                PlaceSliding(entities, door);
                continue;
            }
            if (!HatchCatalog.IsSlam(id))
                continue;
            PlaceSlam(entities, door);
        }
    }

    private static void TagSliding(CadEntity door)
    {
        var id = door.Name!;
        var dressing = id.StartsWith("D1-", StringComparison.Ordinal);
        var outer = id.StartsWith("D3-", StringComparison.Ordinal);
        var props = door.Properties!;
        props["sillHeight"] = JsonSerializer.SerializeToElement(0.015f);
        props["rebateM"] = JsonSerializer.SerializeToElement(HatchCatalog.SlideRebate);
        props["mechanism"] = JsonSerializer.SerializeToElement(dressing ? "stacked-aft-sliding" : "opposed-sliding");
        props["trip"] = JsonSerializer.SerializeToElement("mechanical pressure capsule and stored spring");
        props["retention"] = JsonSerializer.SerializeToElement("positive dogs in both directions");
        props["manual"] = JsonSerializer.SerializeToElement("equalize, inspect, open and recock");
        props["seatToward"] = JsonSerializer.SerializeToElement(outer ? "SPACE" :
            (dressing ? "AIRLOCK_A_" : "AIRLOCK_B_") + (id.EndsWith("-P") ? "port" : "stbd"));
        props["securityLock"] = JsonSerializer.SerializeToElement(dressing);
        props["joint"] = JsonSerializer.SerializeToElement("rebated sill, overlapping head and sealed center joint");
        props["module"] = JsonSerializer.SerializeToElement(dressing ? "sliding-d1" : "sliding-cycle");
    }

    private static void PlaceSlam(List<CadEntity> entities, CadEntity door)
    {
        var id = door.Name!;
        var size = HatchCatalog.SizeClass(id)!;
        var fp = door.Footprint!;
        var deck = fp.Min(p => p[1]);
        var sill = HatchCatalog.Sill(id);
        var alongX = fp.Max(p => p[0]) - fp.Min(p => p[0]) >= fp.Max(p => p[2]) - fp.Min(p => p[2]);
        var along = alongX ? Vector3.UnitX : Vector3.UnitZ;
        var width = alongX ? fp.Max(p => p[0]) - fp.Min(p => p[0]) : fp.Max(p => p[2]) - fp.Min(p => p[2]);
        var height = door.Height > 0.5f ? door.Height : HatchCatalog.Clear(size).H;
        var origin = OpeningFootprintCenter(door);
        origin.Y = deck;

        var cabin = id.StartsWith("CREW", StringComparison.Ordinal) || id.StartsWith("PAX", StringComparison.Ordinal);
        var hold = id.StartsWith("HOLD-", StringComparison.Ordinal);
        var stair = id.StartsWith("STAIR-ACCESS-", StringComparison.Ordinal);
        var hatch = LoadLock().Hatches!.Single(h => h.Id == id);
        Vector3 seat;
        float hand;
        string seatToward;
        if (cabin)
        {
            seat = -Vector3.UnitZ;
            hand = 1f;
            seatToward = "CROSSING";
        }
        else if (hold)
        {
            seat = Vector3.UnitZ;
            hand = -Math.Sign(origin.X == 0f ? 1f : origin.X);
            seatToward = "HOLD";
        }
        else if (stair)
        {
            seat = Vector3.UnitX;
            hand = 1f;
            seatToward = "STAIRS_P";
        }
        else if (id.StartsWith("ENG-", StringComparison.Ordinal))
        {
            // Park 180° aft on the ENG face so the leaf stays out of the corridor.
            seat = origin.X >= 0f ? -Vector3.UnitX : Vector3.UnitX;
            hand = -1f;
            seatToward = "ENG";
        }
        else if (alongX)
        {
            seat = origin.Z >= 0f ? Vector3.UnitZ : -Vector3.UnitZ;
            hand = 1f;
            seatToward = ServedSpace(hatch);
        }
        else
        {
            seat = origin.X >= 0f ? -Vector3.UnitX : Vector3.UnitX;
            hand = origin.X >= 0f ? -1f : 1f;
            seatToward = ServedSpace(hatch);
        }

        var leftHand = hand < 0f;
        var props = door.Properties!;
        props["sillHeight"] = JsonSerializer.SerializeToElement(sill);
        props["mechanism"] = JsonSerializer.SerializeToElement("slam-shut");
        props["trip"] = JsonSerializer.SerializeToElement("mechanical pressure capsule and stored spring");
        props["retention"] = JsonSerializer.SerializeToElement("positive dogs in both directions");
        props["manual"] = JsonSerializer.SerializeToElement("equalize, inspect, open and recock");
        props["seatToward"] = JsonSerializer.SerializeToElement(seatToward);
        props["sizeClass"] = JsonSerializer.SerializeToElement(size);
        props["module"] = JsonSerializer.SerializeToElement(HatchCatalog.ModuleName(size, leftHand));
        props["accelerator"] = JsonSerializer.SerializeToElement("slam-accelerator");
        props["swingClearM"] = JsonSerializer.SerializeToElement(HatchCatalog.SwingClear);
        props["gasketM"] = JsonSerializer.SerializeToElement(HatchCatalog.GasketT);

        // ENG parks 180° aft on the ENG face so the leaf stays out of the corridor.
        // Lounge parks 90° toward ACCESS so the swing misses lounge storage.
        var parkFlat = id.StartsWith("ENG-", StringComparison.Ordinal);
        var parkAwayFromSeat = id.StartsWith("LOUNGE-ACCESS-", StringComparison.Ordinal);
        var steelHalf = SteelHalfTowardSeat(entities, door, origin, seat);
        var seatOff = HatchCatalog.SeatOff(steelHalf);
        props["steelHalfM"] = JsonSerializer.SerializeToElement(steelHalf);
        props["seatOffM"] = JsonSerializer.SerializeToElement(seatOff);
        AddSlamParts(entities, id, width, height, sill, size, origin, along, Vector3.UnitY, seat,
            hand, stair, parkFlat, parkAwayFromSeat, deck, door.Level, steelHalf);

        var leafW = width + 2f * HatchCatalog.LeafLap;
        var leafH = height + 2f * HatchCatalog.LeafLap;
        var closedBottom = deck + sill - HatchCatalog.LeafLap;
        var closed = origin + Vector3.UnitY * (closedBottom - deck + leafH * 0.5f) + seat * seatOff;
        var pivot = closed + along * (hand * (width * 0.5f));
        var parkSeat = parkAwayFromSeat ? -seat : seat;
        var parked = parkFlat
            ? pivot + along * (hand * (leafW * 0.5f + HatchCatalog.LeafHalfT))
            : stair
                ? pivot + along * (hand * HatchCatalog.LeafHalfT) - parkSeat * (leafW * 0.5f + HatchCatalog.ParkClear)
                : pivot + along * (hand * HatchCatalog.LeafHalfT) + parkSeat * (leafW * 0.5f + HatchCatalog.ParkClear);
        parked.Y += HatchCatalog.HingeRise;
        props["pivot"] = JsonSerializer.SerializeToElement(new[] { pivot.X, pivot.Y, pivot.Z });
        props["closedCenter"] = JsonSerializer.SerializeToElement(new[] { closed.X, closed.Y, closed.Z });
        props["parkedCenter"] = JsonSerializer.SerializeToElement(new[] { parked.X, parked.Y, parked.Z });
        // 180° park is ambiguous: pick the arc that stays on the seat side.
        var swingSign = 0f;
        if (parkFlat)
            swingSign = origin.X >= 0f ? 1f : -1f;
        props["swingSign"] = JsonSerializer.SerializeToElement(swingSign);
    }

    private static void PlaceSliding(List<CadEntity> entities, CadEntity door)
    {
        var id = door.Name!;
        var dressing = id.StartsWith("D1-", StringComparison.Ordinal);
        var atShell = dressing || id.StartsWith("D3-", StringComparison.Ordinal);
        var hatch = LoadLock().Hatches!.Single(h => h.Id == id);
        var loa = (float)LoadLock().Envelope!.Loa;
        var sign = Math.Sign(hatch.Y);
        var w = (float)hatch.ClearW;
        var h = (float)hatch.ClearH;
        var deck = door.Properties!.TryGetValue("deckSillUp", out var ds) ? ds.GetSingle() : 4.4f;
        var plane = dressing ? -0.22f : atShell ? 0.40f : 0.22f;
        var along = atShell ? -Vector3.UnitZ : Vector3.UnitX;
        var outward = atShell ? sign * Vector3.UnitX : -Vector3.UnitZ;
        Vector3 SlideAt(float alongOff, float up, float normal)
        {
            var x = (float)hatch.Y + (atShell ? -sign * normal : alongOff);
            var z = (float)hatch.Z + (atShell ? alongOff : normal);
            return LockToWorld(x, up, z, loa);
        }
        var origin = SlideAt(0f, deck, plane);
        AddSlidingParts(entities, id, w, h, dressing, origin, along, Vector3.UnitY, outward, deck,
            (float)hatch.Up, door.Level);
    }

    private static void AddSlamParts(
        List<CadEntity> entities, string prefix, float w, float h, float sill, string size,
        Vector3 origin, Vector3 along, Vector3 up, Vector3 seat, float hand, bool parkHalfTurn,
        bool parkFlat, bool parkAwayFromSeat, float deck, int level, float steelHalf)
    {
        string Name(string part) => string.IsNullOrEmpty(prefix) ? part : prefix + "-" + part;
        var steel = new[] { 0.48f, 0.55f, 0.59f };
        var gasket = new[] { 0.85f, 0.36f, 0.10f };
        var leafColor = new[] { 0.42f, 0.56f, 0.61f };
        var jambT = 0.070f;
        var frameD = MathF.Max(0.080f, steelHalf * 2f);
        var clearH = h;
        var leafW = w + 2f * HatchCatalog.LeafLap;
        var leafH = clearH + 2f * HatchCatalog.LeafLap;
        var rise = HatchCatalog.HingeRise;
        var closedBottom = deck + sill - HatchCatalog.LeafLap;

        void Box(string part, Vector3 center, Vector3 half, float[] color, string role)
        {
            var solid = MakeSolid(Name(part), LayerDoor, ShapeUtil, center, half, color, role,
                "P-" + SanitizePartId(Name(part)));
            solid.Level = level;
            solid.Properties!["hatchModule"] = JsonSerializer.SerializeToElement(true);
            entities.Add(solid);
        }

        Vector3 At(float x, float y, float z) => origin + along * x + up * y + seat * z;

        Box("sill", At(0f, sill * 0.5f, 0f), AbsHalf(along, w * 0.5f + jambT, up, sill * 0.5f, seat, frameD * 0.5f), steel, "hatch-sill");
        Box("lintel", At(0f, sill + clearH + 0.040f, 0f), AbsHalf(along, w * 0.5f + jambT, up, 0.040f, seat, frameD * 0.5f), steel, "hatch-lintel");
        Box("jamb-hinge", At(hand * (w * 0.5f + jambT * 0.5f), sill + clearH * 0.5f, 0f),
            AbsHalf(along, jambT * 0.5f, up, clearH * 0.5f, seat, frameD * 0.5f), steel, "hatch-jamb");
        Box("jamb-latch", At(-hand * (w * 0.5f + jambT * 0.5f), sill + clearH * 0.5f, 0f),
            AbsHalf(along, jambT * 0.5f, up, clearH * 0.5f, seat, frameD * 0.5f), steel, "hatch-jamb");
        Box("gasket", At(0f, sill + clearH * 0.5f, steelHalf + HatchCatalog.GasketT * 0.5f),
            AbsHalf(along, w * 0.5f + HatchCatalog.GasketW, up, clearH * 0.5f + HatchCatalog.GasketW, seat, HatchCatalog.GasketT * 0.5f),
            gasket, "hatch-gasket");

        var seatOff = HatchCatalog.SeatOff(steelHalf);
        var closed = origin + along * 0f + up * (closedBottom - deck + leafH * 0.5f)
            + seat * seatOff;
        var pivot = closed + along * (hand * (w * 0.5f));
        var parkSeat = parkAwayFromSeat ? -seat : seat;
        var parked = parkFlat
            ? pivot + along * (hand * (leafW * 0.5f + HatchCatalog.LeafHalfT))
            : parkHalfTurn
                ? pivot + along * (hand * HatchCatalog.LeafHalfT) - parkSeat * (leafW * 0.5f + HatchCatalog.ParkClear)
                : pivot + along * (hand * HatchCatalog.LeafHalfT) + parkSeat * (leafW * 0.5f + HatchCatalog.ParkClear);
        parked += up * rise;

        var leafHalf = parkFlat
            ? AbsHalf(along, leafW * 0.5f, up, leafH * 0.5f, seat, HatchCatalog.LeafHalfT)
            : AbsHalf(along, HatchCatalog.LeafHalfT, up, leafH * 0.5f, seat, leafW * 0.5f);
        var leaf = MakeSolid(Name("swing-leaf"), LayerDoor, ShapeUtil, parked, leafHalf, leafColor,
            "arrangement-fitout", "P-SWING-" + (string.IsNullOrEmpty(prefix) ? size : prefix));
        leaf.Level = level;
        leaf.Properties!["closureFor"] = JsonSerializer.SerializeToElement(string.IsNullOrEmpty(prefix) ? size : prefix);
        leaf.Properties["deckClearanceM"] = JsonSerializer.SerializeToElement(sill - HatchCatalog.LeafLap + rise);
        leaf.Properties["hingeRiseM"] = JsonSerializer.SerializeToElement(rise);
        leaf.Properties["sizeClass"] = JsonSerializer.SerializeToElement(size);
        entities.Add(leaf);
        ProfilePressureLeaf(leaf);

        for (var i = 0; i < 3; i++)
        {
            var y = closedBottom + 0.18f + i * (clearH - 0.36f) * 0.5f;
            var hingeAt = pivot + up * (y - (closedBottom + leafH * 0.5f));
            Box($"hinge-{i}-pin", hingeAt, AbsHalf(along, 0.008f, up, 0.028f, seat, 0.008f), steel, "hatch-hinge");
            Box($"hinge-{i}-knuckle", hingeAt + seat * 0.012f,
                AbsHalf(along, 0.014f, up, 0.022f, seat, 0.014f), steel, "hatch-hinge");
        }

        Box("handle", parked + along * (-hand * leafW * 0.28f) + seat * 0.030f,
            parkFlat
                ? AbsHalf(along, 0.055f, up, 0.018f, seat, 0.012f)
                : AbsHalf(along, 0.012f, up, 0.018f, seat, 0.055f), steel, "hatch-handle");
        Box("dog-upper", closed + along * (-hand * w * 0.42f) + up * (clearH * 0.28f) + seat * 0.020f,
            AbsHalf(along, 0.018f, up, 0.012f, seat, 0.030f), steel, "hatch-dog");
        Box("dog-lower", closed + along * (-hand * w * 0.42f) - up * (clearH * 0.28f) + seat * 0.020f,
            AbsHalf(along, 0.018f, up, 0.012f, seat, 0.030f), steel, "hatch-dog");
        Box("magnet", parked + seat * 0.040f + along * (hand * 0.02f),
            parkFlat
                ? AbsHalf(along, 0.026f, up, 0.043f, seat, 0.043f)
                : AbsHalf(along, 0.043f, up, 0.043f, seat, 0.026f), [0.22f, 0.23f, 0.25f], "hatch-magnet");

        AddAcceleratorParts(entities, prefix, origin, along, up, seat, hand, level);
        _ = deck;
        _ = size;
    }

    private static float SteelHalfTowardSeat(List<CadEntity> entities, CadEntity door, Vector3 origin, Vector3 seat)
    {
        var half = 0.040f;
        if (door.HostWallId is Guid hostId)
        {
            var wall = entities.FirstOrDefault(e => e.Id == hostId);
            if (wall is { Thickness: > 0.01f })
                half = MathF.Max(half, wall.Thickness * 0.5f);
        }

        foreach (var plate in entities)
        {
            if (plate.Name is not string name || !name.StartsWith("bh-", StringComparison.Ordinal)
                || !name.EndsWith("-plate", StringComparison.Ordinal) || plate.Points is not { Count: >= 2 })
                continue;
            var c = new Vector3(plate.Points[0][0], plate.Points[0][1], plate.Points[0][2]);
            var h = new Vector3(plate.Points[1][0], plate.Points[1][1], plate.Points[1][2]);
            var min = c - h;
            var max = c + h;
            if (origin.X < min.X - 0.02f || origin.X > max.X + 0.02f
                || origin.Z < min.Z - 0.02f || origin.Z > max.Z + 0.02f
                || origin.Y + 1.0f < min.Y || origin.Y > max.Y)
                continue;
            var face = Vector3.Dot(c, seat) + MathF.Abs(seat.X) * h.X + MathF.Abs(seat.Z) * h.Z;
            half = MathF.Max(half, face - Vector3.Dot(origin, seat));
        }

        return half;
    }

    private static void AddAcceleratorParts(
        List<CadEntity> entities, string prefix, Vector3 origin, Vector3 along, Vector3 up, Vector3 seat,
        float hand, int level)
    {
        string Name(string part) => string.IsNullOrEmpty(prefix) ? part : prefix + "-" + part;
        var steel = new[] { 0.36f, 0.38f, 0.40f };
        var bronze = new[] { 0.72f, 0.48f, 0.22f };
        var latch = origin + along * (-hand * 0.62f) + up * 1.15f - seat * 0.06f;

        void Box(string part, Vector3 center, Vector3 half, float[] color)
        {
            var solid = MakeSolid(Name(part), LayerDoor, ShapeUtil, center, half, color, "hatch-accelerator",
                "P-" + SanitizePartId(Name(part)));
            solid.Level = level;
            solid.Properties!["hatchModule"] = JsonSerializer.SerializeToElement(true);
            solid.Properties["accelerator"] = JsonSerializer.SerializeToElement(true);
            entities.Add(solid);
        }

        Box("accelerator-housing", latch, AbsHalf(along, 0.043f, up, 0.043f, seat, 0.026f), steel);
        Box("accelerator-capsule", latch + up * 0.028f - seat * 0.010f, AbsHalf(along, 0.008f, up, 0.012f, seat, 0.008f), bronze);
        Box("accelerator-spring", latch - up * 0.010f - seat * 0.018f, AbsHalf(along, 0.010f, up, 0.028f, seat, 0.010f), steel);
        Box("accelerator-plunger", latch - seat * 0.040f, AbsHalf(along, 0.008f, up, 0.008f, seat, 0.030f), steel);
        Box("accelerator-sear", latch + along * (hand * 0.020f) - seat * 0.012f, AbsHalf(along, 0.012f, up, 0.006f, seat, 0.008f), steel);
    }

    private static void AddSlidingParts(
        List<CadEntity> entities, string prefix, float w, float h, bool dressing,
        Vector3 origin, Vector3 along, Vector3 up, Vector3 outward, float deck, float openingUp, int level)
    {
        string Name(string part) => string.IsNullOrEmpty(prefix) ? part : prefix + "-" + part;
        var steel = new[] { 0.42f, 0.50f, 0.56f };
        var gasket = new[] { 0.85f, 0.36f, 0.10f };
        var leafT = dressing ? 0.040f : HatchCatalog.SlideLeafT;
        var rebate = HatchCatalog.SlideRebate;
        var leafTop = openingUp + (h + 0.020f) * 0.5f;
        var leafBottom = deck - rebate;
        var leafH = leafTop - leafBottom;
        var leafCenterY = (leafTop + leafBottom) * 0.5f;
        var travel = dressing ? -1f : 1f;

        void Box(string part, Vector3 center, Vector3 half, float[] color, string role)
        {
            var solid = MakeSolid(Name(part), LayerDoor, ShapeUtil, center, half, color, role,
                "P-" + SanitizePartId(Name(part)));
            solid.Level = level;
            solid.Properties!["closureFor"] = JsonSerializer.SerializeToElement(string.IsNullOrEmpty(prefix) ? "slide" : prefix);
            solid.Properties["hatchModule"] = JsonSerializer.SerializeToElement(true);
            entities.Add(solid);
        }

        Vector3 At(float a, float y, float n) => new Vector3(origin.X, y, origin.Z) + along * a + outward * n;

        Box("sill-rebate", At(0f, deck - rebate * 0.5f, 0f),
            AbsHalf(along, w * 0.5f + 0.04f, up, rebate * 0.5f, outward, 0.040f), steel, "hatch-rebate");
        Box("guide", At(0f, openingUp + h * 0.5f + 0.075f, travel * 0.030f),
            AbsHalf(along, w + 0.03f, up, 0.035f, outward, 0.050f), steel, "hatch-guide");
        Box("gasket", At(0f, openingUp, 0.004f),
            AbsHalf(along, w * 0.5f + HatchCatalog.GasketW, up, h * 0.5f, outward, HatchCatalog.GasketT * 0.5f),
            gasket, "hatch-gasket");

        foreach (var s in new[] { -1f, 1f })
        {
            var leaf = MakeSolid(Name("pressure-leaf-" + (s < 0 ? "-1" : "1")), LayerDoor, ShapeUtil,
                At(s * w / 4f, leafCenterY, 0f),
                AbsHalf(along, w / 4f, up, leafH * 0.5f, outward, leafT * 0.5f),
                steel, "arrangement-fitout", "P-SLIDE-" + SanitizePartId(Name("pressure-leaf")));
            leaf.Level = level;
            leaf.Properties!["closureFor"] = JsonSerializer.SerializeToElement(string.IsNullOrEmpty(prefix) ? "slide" : prefix);
            leaf.Properties["rebateM"] = JsonSerializer.SerializeToElement(rebate);
            entities.Add(leaf);
            ProfilePressureLeaf(leaf);
            var pocket = dressing
                ? w * 0.5f + 0.025f + (s < 0 ? w * 0.5f : 0f)
                : s * (w * 0.5f + 0.025f);
            Box("seat-" + (s < 0 ? "-1" : "1"), At(pocket, openingUp, -travel * (dressing ? 0.035f : 0.060f)),
                AbsHalf(along, 0.025f, up, h * 0.5f, outward, 0.030f), steel, "hatch-seat");
            Box("dog-" + (s < 0 ? "-1" : "1"), At(dressing ? pocket + 0.025f : s * (w * 0.5f + 0.050f), openingUp + h * 0.5f + 0.035f, travel * 0.040f),
                AbsHalf(along, 0.050f, up, 0.020f, outward, 0.050f), steel, "hatch-dog");
        }
    }

    private static Vector3 AbsHalf(Vector3 a, float ha, Vector3 b, float hb, Vector3 c, float hc) =>
        Vector3.Abs(a) * ha + Vector3.Abs(b) * hb + Vector3.Abs(c) * hc;

    private static string ServedSpace(LockHatch hatch)
    {
        static bool Corridor(string? name) =>
            name is "ACCESS" or "CROSSING" or "CORR_P" or "CORR_S" ||
            (name?.StartsWith("CORR", StringComparison.Ordinal) ?? false);
        if (!Corridor(hatch.From))
            return hatch.From ?? hatch.Id ?? "ROOM";
        return hatch.To ?? hatch.Id ?? "ROOM";
    }
}
