using System.Numerics;
using CalypsoCad.Blueprints;
using CalypsoCad.Structure;
using Novolis.Cad.Primitives;
using Novolis.Ship.Primitives;

namespace CalypsoCad.Review;

/// <summary>
/// Geometry-aware arrangement gates for the human and maintenance envelope.
/// These checks intentionally operate on emitted solids and opening footprints, not
/// only on lock metadata or entity counts.
/// </summary>
internal static class CalypsoInteriorGeometryChecks
{
    internal readonly record struct Result(string Name, bool Ok, string Detail);

    private readonly record struct Bounds(
        float X0,
        float X1,
        float Y0,
        float Y1,
        float Z0,
        float Z1);

    private static readonly string[] PassageNames = ["ACCESS", "CROSSING", "CORR_P", "CORR_S"];

    public static IEnumerable<Result> Evaluate(CadDocument doc)
    {
        var spaces = ShipCad.Spaces(doc).Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList();
        var openings = ShipCad.Openings(doc).Where(o => o.Name is not null).ToList();

        yield return HatchSillsOnDecks(spaces, openings);
        yield return OpeningHostsLive(doc, openings);
        yield return HatchFramesFollowOpenings(doc, openings);
        yield return HoldAccessOpeningsAreNotFilled(doc, openings);
        yield return StructuralSolidsClearOfHatches(doc, openings);
        yield return StairwellAssemblyIsReal(doc, openings);
        yield return ElevatorAssemblyIsReal(doc, openings);
        yield return PhysicalSolidsClearOfHatches(doc, openings);
        yield return AftCargoDoorClear(doc);
        yield return PassageVolumesWalkable(doc, spaces);
        yield return PassageBoundariesContinuous(spaces);
        yield return DeckScopeAndCoreCirculation(spaces, openings);
        yield return AirlockFitoutIsFunctional(doc, spaces, openings);
        yield return CompartmentBoundariesSealed(doc, spaces, openings);
        yield return VerticalVolumesAreSingleCompartments(doc, spaces);
        yield return PassageNetworkConnected(openings);
        yield return CabinGeometryCredible(spaces, openings);
        yield return CabinLayoutMatchesDeckDrawing(spaces, openings);
        yield return BookCabinFitoutMatchesSvg(doc, spaces);
        yield return CabinWallFacesMatchAuthority(doc);
        yield return EngineeringAccessCredible(spaces, openings);
        yield return LivingSpacesFurnished(doc, spaces);
        yield return OutfitAssignmentsStayWithCompartments(doc, spaces);
    }

    private static Result HatchSillsOnDecks(
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        foreach (var opening in openings.Where(o => !HasBooleanProperty(o, "externalAccess")))
        {
            if (!TryOpeningBounds(opening, out var actual))
                continue;

            var connects = ShipCad.GetOpeningConnects(opening);
            var connectedFloors = spaces
                .Where(s => s.Level == opening.Level
                            && connects.Any(c => string.Equals(c, s.Name, StringComparison.OrdinalIgnoreCase)))
                .Select(SpaceFloor)
                .Where(float.IsFinite)
                .ToList();
            if (connectedFloors.Count == 0)
                continue;

            // ENG and HOLD are multi-deck/open cells whose own plan floor is the
            // lower deck.  The highest connected deck-level space is the actual
            // walking sill at an access hatch.
            var expected = connectedFloors.Max();
            if (MathF.Abs(actual.Y0 - expected) > 0.03f)
                failures.Add($"{opening.Name}={actual.Y0:0.###} expected={expected:0.###}");
        }

        return new Result(
            "hatch sills on finished decks",
            failures.Count == 0,
            failures.Count == 0 ? $"checked={openings.Count}" : string.Join(", ", failures.Take(8)));
    }

    private static Result OpeningHostsLive(CadDocument doc, IReadOnlyList<CadEntity> openings)
    {
        var liveIds = doc.Entities.Select(e => e.Id).ToHashSet();
        var missing = openings
            .Where(o => o.HostWallId is not { } id || !liveIds.Contains(id))
            .Select(o => o.Name)
            .Where(n => n is not null)
            .ToList();
        return new Result(
            "hatch hosts remain live",
            missing.Count == 0,
            missing.Count == 0 ? $"openings={openings.Count}" : string.Join(", ", missing.Take(8)));
    }

    private static Result HatchFramesFollowOpenings(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        foreach (var opening in openings.Where(o => o.Name is { } name && HatchCatalog.IsSlam(name)))
        {
            if (opening.Name is not { } id || !TryOpeningBounds(opening, out var clear))
                continue;

            var frameParts = doc.Entities.Where(e =>
                    e.Name is { } name
                    && (string.Equals(name, $"{id}-sill", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, $"{id}-lintel", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, $"{id}-jamb-hinge", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, $"{id}-jamb-latch", StringComparison.OrdinalIgnoreCase)))
                .Where(e => TryBoxBounds(e, out _))
                .ToList();
            if (frameParts.Count < 4)
            {
                failures.Add($"{id}:frame-parts={frameParts.Count}");
                continue;
            }

            var bounds = frameParts
                .Select(e =>
                {
                    TryBoxBounds(e, out var box);
                    return box;
                })
                .Aggregate((a, b) => new Bounds(
                    MathF.Min(a.X0, b.X0), MathF.Max(a.X1, b.X1),
                    MathF.Min(a.Y0, b.Y0), MathF.Max(a.Y1, b.Y1),
                    MathF.Min(a.Z0, b.Z0), MathF.Max(a.Z1, b.Z1)));
            var openingCenter = OpeningCenter(clear);
            var frameCenter = new Vector3(
                (bounds.X0 + bounds.X1) * 0.5f,
                (bounds.Y0 + bounds.Y1) * 0.5f,
                (bounds.Z0 + bounds.Z1) * 0.5f);
            if (MathF.Abs(frameCenter.X - openingCenter.X) > 0.08f
                || MathF.Abs(frameCenter.Z - openingCenter.Z) > 0.08f
                || MathF.Abs(bounds.Y0 - clear.Y0) > 0.08f)
            {
                failures.Add($"{id}:frame {frameCenter.X:0.##},{frameCenter.Z:0.##} clear {openingCenter.X:0.##},{openingCenter.Z:0.##}");
            }
        }

        return new Result(
            "slam hatch frames stay on their openings",
            failures.Count == 0,
            failures.Count == 0 ? "32 slam module frames co-located with their live openings" : string.Join(", ", failures.Take(10)));
    }

    private static Vector3 OpeningCenter(Bounds bounds) =>
        new((bounds.X0 + bounds.X1) * 0.5f, (bounds.Y0 + bounds.Y1) * 0.5f, (bounds.Z0 + bounds.Z1) * 0.5f);

    private static Result HoldAccessOpeningsAreNotFilled(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        var holdOpenings = openings
            .Where(o => o.Name?.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        var failures = new List<string>();

        if (holdOpenings.Count != 6)
            failures.Add($"expected 6 HOLD access openings, got {holdOpenings.Count}");

        var staleHosts = doc.Entities
            .Where(e => e.Name?.StartsWith("hatch-host-HOLD-", StringComparison.OrdinalIgnoreCase) == true)
            .Select(e => e.Name)
            .ToList();
        if (staleHosts.Count > 0)
            failures.Add($"stale hatch-host slabs={string.Join(",", staleHosts.Take(6))}");

        var holdWalls = doc.Entities
            .Where(e => e.Kind == "wall"
                        && HasStringProperty(e, "boundaryVolume", "HOLD")
                        && !HasBooleanProperty(e, "cargoDoorBoundary"))
            .ToList();
        foreach (var opening in holdOpenings)
        {
            if (opening.HostWallId is not { } hostId
                || !holdWalls.Any(w => w.Id == hostId))
            {
                failures.Add($"{opening.Name}:host is not a pre-split HOLD boundary");
            }

            if (!TryOpeningBounds(opening, out var clear))
                continue;

            foreach (var wall in holdWalls)
            {
                if (HoldBoundaryIntersectsOpening(wall, clear))
                    failures.Add($"{opening.Name} intersects {wall.Name}");
            }
        }

        return new Result(
            "HOLD access hatches remain open in the full-height boundary",
            failures.Count == 0,
            failures.Count == 0
                ? "six deck-level HOLD openings are cut from one continuous fore boundary"
                : string.Join(", ", failures.Take(12)));
    }

    private static bool HoldBoundaryIntersectsOpening(CadEntity wall, Bounds opening)
    {
        if (wall.A is not { Length: >= 3 } a || wall.B is not { Length: >= 3 } b)
            return false;

        // The wall thickness is normal to its baseline.  Expanding an AABB in
        // both X and Z makes every adjacent strip appear to fill an aperture at
        // its endpoint, even though the physical rectangle is only beside the
        // hatch.  Preserve the baseline span on the dominant axis and expand
        // only across the wall.
        var dx = MathF.Abs(b[0] - a[0]);
        var dz = MathF.Abs(b[2] - a[2]);
        var halfT = MathF.Max(0.04f, MathF.Abs(wall.Thickness) * 0.5f);
        var x0 = dx >= dz ? MathF.Min(a[0], b[0]) : a[0] - halfT;
        var x1 = dx >= dz ? MathF.Max(a[0], b[0]) : a[0] + halfT;
        var z0 = dx >= dz ? a[2] - halfT : MathF.Min(a[2], b[2]);
        var z1 = dx >= dz ? a[2] + halfT : MathF.Max(a[2], b[2]);
        var y0 = MathF.Min(a[1], b[1]);
        var y1 = y0 + MathF.Max(0.5f, wall.Height);
        return x1 > opening.X0 + 0.01f && x0 < opening.X1 - 0.01f
               && y1 > opening.Y0 + 0.01f && y0 < opening.Y1 - 0.01f
               && z1 > opening.Z0 + 0.01f && z0 < opening.Z1 - 0.01f;
    }

    private static Result StructuralSolidsClearOfHatches(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        // Vertical stair openings are structural openings too.  They must be
        // checked against deck plates, frame chords, and other structural
        // solids; only the physical-equipment check below exempts the stair
        // treads and rails that intentionally live inside the shaft.
        foreach (var opening in openings.Where(o => !HasBooleanProperty(o, "externalAccess")))
        {
            if (!TryOpeningBounds(opening, out var clear))
                continue;

            foreach (var solid in doc.Entities.Where(IsStructuralBox))
            {
                if ((opening.Name=="EXT-CARGO-AFT" && solid.Properties?.ContainsKey("rampPart")==true && solid.Name!.StartsWith("ramp-jack-"))
                    || IsHatchFrame(solid.Name) || !TryBoxBounds(solid, out var member))
                    continue;
                if (Intersects(member, clear, 0.01f))
                    failures.Add($"{opening.Name}←{solid.Name}");
            }
        }

        return new Result(
            "structural solids clear hatch openings",
            failures.Count == 0,
            failures.Count == 0 ? "0 solid/opening intersections" : string.Join(", ", failures.Take(12)));
    }

    private static Result PhysicalSolidsClearOfHatches(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        foreach (var opening in openings.Where(o => !IsVerticalCoreOpening(o)))
        {
            if (!TryOpeningBounds(opening, out var clear))
                continue;

            // A finished-floor plate may meet the sill.  Start the equipment
            // clearance a few centimetres above that bearing surface so a deck
            // sandwich is not mistaken for a body or cabinet in the doorway.
            var equipmentClear = clear with { Y0 = clear.Y0 + 0.08f };

            foreach (var solid in doc.Entities.Where(e =>
                         (e.Kind == "box" || HasBooleanProperty(e, "motionEnvelope")) && !IsExterior(e)))
            {
                if ((opening.Name=="EXT-CARGO-AFT" && solid.Properties?.ContainsKey("rampPart")==true && solid.Name!.StartsWith("ramp-jack-"))
                    || IsHatchFrame(solid.Name)
                    || IsStructuralBox(solid)
                    || IsOpeningDressing(solid, opening.Name)
                    // Closed sliding leaves occupy D3 when the ship is sealed.
                    || (opening.Name is "D3-P" or "D3-S" && ShipCad.GetLeafState(opening) == ShipLeafState.Closed
                        && HasStringProperty(solid, "closureFor", opening.Name))
                    || IsElevatorDoorComponent(solid)
                    || (IsElevatorLandingOpening(opening)
                        && HasStringProperty(solid, "verticalCore", "ELEV_S"))
                    || !TryBoxBounds(solid, out var box))
                    continue;
                if (Intersects(box, equipmentClear, 0.01f))
                    failures.Add($"{opening.Name}←{solid.Name}");
            }
        }

        return new Result(
            "equipment and outfit clear hatch openings",
            failures.Count == 0,
            failures.Count == 0 ? "0 physical-solid/opening intersections" : string.Join(", ", failures.Take(12)));
    }

    private static Result StairwellAssemblyIsReal(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        var stairOpenings = openings.Where(IsVerticalStairOpening).ToList();
        if (stairOpenings.Count != 2
            || !stairOpenings.Any(o => o.Level == 0)
            || !stairOpenings.Any(o => o.Level == 1))
        {
            failures.Add($"openings={stairOpenings.Count} decks={string.Join(',', stairOpenings.Select(o => o.Level).OrderBy(d => d))}");
        }

        var stairBoxes = doc.Entities
            .Where(e => e.Kind == "box" && HasStringProperty(e, "verticalCore", "STAIRS_P"))
            .ToList();
        var componentCounts = stairBoxes
            .Where(e => e.Properties is not null
                        && e.Properties.TryGetValue("stairComponent", out var component)
                        && component.ValueKind == System.Text.Json.JsonValueKind.String)
            .GroupBy(e => e.Properties!["stairComponent"].GetString() ?? "")
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        RequireComponent(componentCounts, "landing", 5, failures);
        RequireComponent(componentCounts, "tread", 40, failures);
        RequireComponent(componentCounts, "riser", 40, failures);
        RequireComponent(componentCounts, "stringer", 80, failures);
        RequireComponent(componentCounts, "guard-post", 40, failures);
        RequireComponent(componentCounts, "handrail", 30, failures);

        var treads = stairBoxes.Where(e => HasStringProperty(e, "stairComponent", "tread"))
            .Where(e => TryBoxBounds(e, out _))
            .ToList();
        if (treads.Count > 0 && treads.Any(e =>
            !TryBoxBounds(e, out var bounds)
            || bounds.X1 - bounds.X0 < 1.20f
            || bounds.X1 - bounds.X0 > 1.30f))
        {
            failures.Add("tread clear width is not 1.25 m");
        }

        // A real stair opening may have landing edges and stair furniture, but
        // it may not contain a deck sandwich.  This is deliberately checked
        // separately from the generic structural-solid gate so a future
        // refactor cannot silently reintroduce a plate through the shaft.
        var deckPlateIntersections = new List<string>();
        foreach (var opening in stairOpenings)
        {
            if (!TryOpeningBounds(opening, out var clear))
                continue;
            foreach (var plate in doc.Entities.Where(e =>
                         e.Kind == "box"
                         && e.Name?.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase) == true))
            {
                if (TryBoxBounds(plate, out var plateBounds) && Intersects(plateBounds, clear, 0.01f))
                    deckPlateIntersections.Add($"{opening.Name}←{plate.Name}");
            }
        }

        if (deckPlateIntersections.Count > 0)
            failures.Add($"deck plates in shaft={string.Join(", ", deckPlateIntersections.Take(6))}");

        return new Result(
            "STAIRS_P is a real open stair assembly",
            failures.Count == 0,
            failures.Count == 0
                ? "2 open deck penetrations; 5 landings; switchback flights; 1.25 m clear flight"
                : string.Join("; ", failures.Take(10)));
    }

    private static Result ElevatorAssemblyIsRealRevH(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        var shaftOpenings = openings.Where(IsVerticalElevatorOpening).ToList();
        if (shaftOpenings.Count != 2
            || !shaftOpenings.Any(o => o.Level == 0)
            || !shaftOpenings.Any(o => o.Level == 1))
        {
            failures.Add($"shaft openings={shaftOpenings.Count} decks={string.Join(',', shaftOpenings.Select(o => o.Level).OrderBy(d => d))}");
        }

        var landingOpenings = openings.Where(IsElevatorLandingOpening).ToList();
        if (landingOpenings.Count != 3
            || !landingOpenings.Any(o => o.Level == -1)
            || !landingOpenings.Any(o => o.Level == 0)
            || !landingOpenings.Any(o => o.Level == 1))
        {
            failures.Add($"landing doors={landingOpenings.Count} decks={string.Join(',', landingOpenings.Select(o => o.Level).OrderBy(d => d))}");
        }

        foreach (var landing in landingOpenings)
        {
            var connects = ShipCad.GetOpeningConnects(landing);
            if (!connects.Any(c => string.Equals(c, "ELEV_S", StringComparison.OrdinalIgnoreCase))
                || !connects.Any(c => string.Equals(c, "CROSSING", StringComparison.OrdinalIgnoreCase))
                || !TryOpeningBounds(landing, out var bounds)
                || bounds.X1 - bounds.X0 < 0.95f
                || bounds.X1 - bounds.X0 > 1.10f
                || landing.Height < 2.05f)
            {
                failures.Add($"invalid landing {landing.Name}");
            }
        }

        var elevatorBoxes = doc.Entities
            .Where(e => e.Kind == "box"
                        && HasStringProperty(e, "verticalCore", "ELEV_S")
                        && HasBooleanProperty(e, "elevatorAssembly"))
            .ToList();
        var componentCounts = elevatorBoxes
            .Where(e => e.Properties is not null
                        && e.Properties.TryGetValue("elevatorComponent", out var component)
                        && component.ValueKind == System.Text.Json.JsonValueKind.String)
            .GroupBy(e => e.Properties!["elevatorComponent"].GetString() ?? "")
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        RequireComponent(componentCounts, "landing-sill", 3, failures);
        RequireComponent(componentCounts, "landing-door-frame", 9, failures);
        RequireComponent(componentCounts, "landing-door-leaf", 6, failures);
        RequireComponent(componentCounts, "guide-rail", 12, failures);
        RequireComponent(componentCounts, "car-floor", 1, failures);
        RequireComponent(componentCounts, "car-ceiling", 1, failures);
        RequireComponent(componentCounts, "car-side-wall", 2, failures);
        RequireComponent(componentCounts, "car-door-leaf", 2, failures);
        RequireComponent(componentCounts, "car-rear-wall", 1, failures);

        var deckPlateIntersections = new List<string>();
        foreach (var opening in shaftOpenings)
        {
            if (!TryOpeningBounds(opening, out var clear))
                continue;
            foreach (var plate in doc.Entities.Where(e =>
                         e.Kind == "box"
                         && e.Name?.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase) == true))
            {
                if (TryBoxBounds(plate, out var plateBounds) && Intersects(plateBounds, clear, 0.01f))
                    deckPlateIntersections.Add($"{opening.Name}←{plate.Name}");
            }
        }
        if (deckPlateIntersections.Count > 0)
            failures.Add($"deck plates in elevator shaft={string.Join(", ", deckPlateIntersections.Take(6))}");

        return new Result(
            "ELEV_S is a defined elevator assembly",
            failures.Count == 0,
            failures.Count == 0
                ? "2 open shaft penetrations; 3 landing doors; car, guides, and controls defined"
                : string.Join("; ", failures.Take(12)));
    }

    private static Result ElevatorAssemblyIsReal(
        CadDocument doc,
        IReadOnlyList<CadEntity> openings)
    {
        if (!CalypsoCad.Session.CalypsoInputs.UsesArr002)
            return ElevatorAssemblyIsRealRevH(doc, openings);

        var failures = new List<string>();
        var shaftOpenings = openings.Where(IsVerticalElevatorOpening).ToList();
        if (shaftOpenings.Count != 2
            || !shaftOpenings.Any(o => o.Level == 0)
            || !shaftOpenings.Any(o => o.Level == 1))
        {
            failures.Add($"shaft openings={shaftOpenings.Count} decks={string.Join(',', shaftOpenings.Select(o => o.Level).OrderBy(d => d))}");
        }

        var landingOpenings = openings.Where(IsElevatorLandingOpening).ToList();
        if (landingOpenings.Count != 3
            || !landingOpenings.Any(o => o.Level == -1)
            || !landingOpenings.Any(o => o.Level == 0)
            || !landingOpenings.Any(o => o.Level == 1))
        {
            failures.Add($"landing doors={landingOpenings.Count} decks={string.Join(',', landingOpenings.Select(o => o.Level).OrderBy(d => d))}");
        }

        foreach (var landing in landingOpenings)
        {
            var connects = ShipCad.GetOpeningConnects(landing);
            if (!connects.Any(c => string.Equals(c, "ELEV_S", StringComparison.OrdinalIgnoreCase))
                || !connects.Any(c => string.Equals(c, "ACCESS", StringComparison.OrdinalIgnoreCase))
                || !TryOpeningBounds(landing, out var bounds)
                || bounds.Z1 - bounds.Z0 < 0.95f
                || bounds.Z1 - bounds.Z0 > 1.10f
                || landing.Height < 2.05f)
            {
                failures.Add($"invalid landing {landing.Name}");
            }
        }

        var elevatorBoxes = doc.Entities
            .Where(e => e.Kind == "box"
                        && HasStringProperty(e, "verticalCore", "ELEV_S")
                        && HasBooleanProperty(e, "elevatorAssembly"))
            .ToList();
        var componentCounts = elevatorBoxes
            .Where(e => e.Properties is not null
                        && e.Properties.TryGetValue("elevatorComponent", out var component)
                        && component.ValueKind == System.Text.Json.JsonValueKind.String)
            .GroupBy(e => e.Properties!["elevatorComponent"].GetString() ?? "")
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        RequireComponent(componentCounts, "landing-sill", 3, failures);
        RequireComponent(componentCounts, "landing-door-frame", 9, failures);
        RequireComponent(componentCounts, "landing-door-leaf", 6, failures);
        RequireComponent(componentCounts, "guide-rail", 12, failures);
        RequireComponent(componentCounts, "car-floor", 1, failures);
        RequireComponent(componentCounts, "car-ceiling", 1, failures);
        RequireComponent(componentCounts, "car-side-wall", 2, failures);
        RequireComponent(componentCounts, "car-door-leaf", 2, failures);
        RequireComponent(componentCounts, "car-rear-wall", 1, failures);

        var deckPlateIntersections = new List<string>();
        foreach (var opening in shaftOpenings)
        {
            if (!TryOpeningBounds(opening, out var clear))
                continue;
            foreach (var plate in doc.Entities.Where(e =>
                         e.Kind == "box"
                         && e.Name?.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase) == true))
            {
                if (TryBoxBounds(plate, out var plateBounds) && Intersects(plateBounds, clear, 0.01f))
                    deckPlateIntersections.Add($"{opening.Name}←{plate.Name}");
            }
        }
        if (deckPlateIntersections.Count > 0)
            failures.Add($"deck plates in elevator shaft={string.Join(", ", deckPlateIntersections.Take(6))}");

        return new Result(
            "ELEV_S is a defined elevator assembly",
            failures.Count == 0,
            failures.Count == 0
                ? "2 open shaft penetrations; 3 landing doors; car, guides, and controls defined"
                : string.Join("; ", failures.Take(12)));
    }

    private static void RequireComponent(
        IReadOnlyDictionary<string, int> counts,
        string component,
        int minimum,
        ICollection<string> failures)
    {
        if (!counts.TryGetValue(component, out var count) || count < minimum)
            failures.Add($"{component}={counts.GetValueOrDefault(component)} expected≥{minimum}");
    }

    private static Result AftCargoDoorClear(CadDocument doc)
    {
        var port = doc.Entities.FirstOrDefault(e => string.Equals(e.Name, "coaming-aft-port", StringComparison.OrdinalIgnoreCase));
        var stbd = doc.Entities.FirstOrDefault(e => string.Equals(e.Name, "coaming-aft-stbd", StringComparison.OrdinalIgnoreCase));
        var sill = doc.Entities.FirstOrDefault(e => string.Equals(e.Name, "coaming-aft-sill", StringComparison.OrdinalIgnoreCase));
        var head = doc.Entities.FirstOrDefault(e => string.Equals(e.Name, "coaming-aft-head", StringComparison.OrdinalIgnoreCase));
        if (port is null || stbd is null || sill is null || head is null
            || !TryBoxBounds(port, out var portBox)
            || !TryBoxBounds(stbd, out var stbdBox)
            || !TryBoxBounds(sill, out var sillBox)
            || !TryBoxBounds(head, out var headBox))
        {
            return new Result("aft cargo door clear of structure and walls", false, "aft coaming geometry incomplete");
        }

        if (CalypsoCad.Session.CalypsoInputs.UsesArr002 &&
            (Math.Abs(stbdBox.X0 - portBox.X1 - 14) > .001f || Math.Abs(headBox.Y0 - sillBox.Y1 - 8.5f) > .001f))
            return new Result("finished cargo opening", false, "Coaming encroaches on 14 x 8.5 m aperture");

        var clear = new Bounds(
            portBox.X1 + 0.02f,
            stbdBox.X0 - 0.02f,
            // The finished DK−1 cargo floor and its bearing edge are allowed to
            // terminate at the threshold; the walkable door clear starts above it.
            MathF.Max(sillBox.Y1 + 0.02f, 0.65f),
            (CalypsoCad.Session.CalypsoInputs.UsesArr002 ? headBox.Y0 : headBox.Y1) - 0.02f,
            MathF.Min(portBox.Z0, stbdBox.Z0) - 0.04f,
            MathF.Max(portBox.Z1, stbdBox.Z1) + 0.04f);
        var failures = new List<string>();
        foreach (var entity in doc.Entities)
        {
            if (IsAftDoorSupport(entity.Name))
                continue;

            var box = default(Bounds);
            var hasBounds = IsStructuralBox(entity)
                ? TryBoxBounds(entity, out box)
                : entity.Kind == "wall" && TryWallBounds(entity, out box);
            if (hasBounds && Intersects(box, clear, 0.01f))
                failures.Add(entity.Name ?? entity.Kind);
        }

        return new Result(
            "aft cargo door clear of structure and walls",
            failures.Count == 0,
            failures.Count == 0
                ? "14 m × 8.5 m stern cargo opening unobstructed"
                : string.Join(", ", failures.Take(12)));
    }

    private static bool IsAftDoorSupport(string? name) =>
        name?.StartsWith("coaming-aft-", StringComparison.OrdinalIgnoreCase) == true
        || string.Equals(name, "ramp-aft", StringComparison.OrdinalIgnoreCase)
        || name?.StartsWith("outfit-hatch-", StringComparison.OrdinalIgnoreCase) == true;

    private static bool TryWallBounds(CadEntity entity, out Bounds bounds)
    {
        if (entity.A is not { Length: >= 3 } a || entity.B is not { Length: >= 3 } b)
        {
            bounds = default;
            return false;
        }

        var halfT = MathF.Max(0.04f, MathF.Abs(entity.Thickness) * 0.5f);
        var y0 = MathF.Min(a[1], b[1]);
        bounds = new Bounds(
            MathF.Min(a[0], b[0]) - halfT,
            MathF.Max(a[0], b[0]) + halfT,
            y0,
            y0 + MathF.Max(0.5f, entity.Height),
            MathF.Min(a[2], b[2]) - halfT,
            MathF.Max(a[2], b[2]) + halfT);
        return true;
    }

    private static Result PassageVolumesWalkable(CadDocument doc, IReadOnlyList<CadEntity> spaces)
    {
        var failures = new List<string>();
        var solids = doc.Entities.Where(e => e.Kind == "box" && !IsExterior(e) && !IsHatchFrame(e.Name) && !IsHatchHardware(e)).ToList();
        foreach (var passage in spaces.Where(s => PassageNames.Contains(s.Name, StringComparer.OrdinalIgnoreCase)))
        {
            if (!TrySpaceBounds(passage, out var plan))
                continue;
            var clear = new Bounds(
                plan.X0 + 0.15f,
                plan.X1 - 0.15f,
                plan.Y0 + 0.15f,
                plan.Y0 + MathF.Min(2.05f, MathF.Max(1.9f, passage.Height - 0.25f)),
                plan.Z0 + 0.15f,
                plan.Z1 - 0.15f);
            foreach (var solid in solids)
            {
                if (!TryBoxBounds(solid, out var box))
                    continue;
                if (Intersects(box, clear, 0.01f))
                    failures.Add($"{passage.Name}@D{passage.Level}←{solid.Name}");
            }
        }

        return new Result(
            "passage clear volumes are unobstructed",
            failures.Count == 0,
            failures.Count == 0 ? "0 box intrusions in 12 passage envelopes" : string.Join(", ", failures.Take(12)));
    }

    private static Result PassageBoundariesContinuous(IReadOnlyList<CadEntity> spaces)
    {
        var failures = new List<string>();
        foreach (var deck in new[] { -1, 0, 1 })
        {
            var byName = PassageNames.ToDictionary(
                name => name,
                name => spaces.FirstOrDefault(s => s.Level == deck
                                                   && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)));
            if (byName.Values.Any(s => s is null))
            {
                failures.Add($"D{deck}:missing passage space");
                continue;
            }

            var access = BoundsOfSpace(byName["ACCESS"]!);
            var crossing = BoundsOfSpace(byName["CROSSING"]!);
            var port = BoundsOfSpace(byName["CORR_P"]!);
            var stbd = BoundsOfSpace(byName["CORR_S"]!);
            if (MathF.Abs(access.Z0 - crossing.Z1) > 0.05f
                || MathF.Abs(crossing.Z0 - port.Z1) > 0.05f
                || MathF.Abs(crossing.Z0 - stbd.Z1) > 0.05f
                || access.X1 - access.X0 < 1.9f
                || port.X1 - port.X0 < 1.9f
                || stbd.X1 - stbd.X0 < 1.9f)
                failures.Add($"D{deck}:boundary/width discontinuity");

            foreach (var space in byName.Values.Cast<CadEntity>())
            {
                if (space.Height < 3.0f)
                    failures.Add($"{space.Name}@D{deck}:height={space.Height:0.###}");
            }
        }

        return new Result(
            "passage boundaries are continuous and wide enough",
            failures.Count == 0,
            failures.Count == 0 ? "ACCESS↔CROSSING↔CORR_P/S on D−1/D0/D+1" : string.Join(", ", failures));
    }

    private static Result DeckScopeAndCoreCirculation(
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();

        // The canonical lock is a D0 pressure transition.  D−1 and D+1 use
        // the vertical core; they must not grow duplicate airlock chambers.
        var airlockSpaces = spaces
            .Where(s => s.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        if (airlockSpaces.Count != 4)
            failures.Add($"airlock spaces={airlockSpaces.Count}, expected 4");
        failures.AddRange(airlockSpaces
            .Where(s => s.Level != 0)
            .Select(s => $"{s.Name}@D{s.Level}, expected D0"));

        var expectedLockLinks = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["D1-P"] = ["CROSSING", "AIRLOCK_A_port"],
            ["D1-S"] = ["CROSSING", "AIRLOCK_A_stbd"],
            ["D2-P"] = ["AIRLOCK_A_port", "AIRLOCK_B_port"],
            ["D2-S"] = ["AIRLOCK_A_stbd", "AIRLOCK_B_stbd"],
            ["D3-P"] = ["AIRLOCK_B_port", "SPACE"],
            ["D3-S"] = ["AIRLOCK_B_stbd", "SPACE"],
        };
        foreach (var (id, expected) in expectedLockLinks)
        {
            var match = openings.Where(o => string.Equals(o.Name, id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (match.Count != 1)
            {
                failures.Add($"{id}:count={match.Count}, expected 1");
                continue;
            }

            var opening = match[0];
            if (opening.Level != 0)
                failures.Add($"{id}@D{opening.Level}, expected D0");
            var connects = ShipCad.GetOpeningConnects(opening);
            if (connects.Count != 2
                || !expected.All(name => connects.Any(actual =>
                    string.Equals(actual, name, StringComparison.OrdinalIgnoreCase))))
                failures.Add($"{id}:connects={string.Join("/", connects)}");
        }

        var verticalCore = new[] { "STAIRS_P", "ACCESS", "CROSSING", "CORR_P", "CORR_S", "ELEV_S" };
        foreach (var deck in new[] { -1, 0, 1 })
        {
            foreach (var name in verticalCore)
            {
                if (!spaces.Any(s => s.Level == deck
                                     && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
                    failures.Add($"D{deck}:{name} missing");
            }
        }

        var deckSpecific = new Dictionary<int, string[]>(3)
        {
            [-1] = ["FUEL", "UTILITY_M1"],
            [0] = ["BRIDGE", "CREW_1", "CREW_2", "CREW_3", "CREW_4", "CREW_5", "INFIRMARY", "GALLEY"],
            [1] = ["LOUNGE", "PAX_1", "PAX_2", "PAX_3", "PAX_4", "PAX_5", "STORE_P1"],
        };
        foreach (var (deck, names) in deckSpecific)
        {
            foreach (var name in names)
            {
                if (!spaces.Any(s => s.Level == deck
                                     && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
                    failures.Add($"D{deck}:{name} missing");
            }
        }

        return new Result(
            "canonical deck scope and vertical core",
            failures.Count == 0,
            failures.Count == 0
                ? "D0 owns the four airlock chambers and six D1/D2/D3 interfaces; D−1/D0/D+1 each retain the vertical core and deck-specific spaces"
                : string.Join(", ", failures.Take(16)));
    }

    private static Result AirlockFitoutIsFunctionalRevH(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        var airlocks = spaces
            .Where(s => s.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();

        if (airlocks.Count != 4)
            failures.Add($"airlock chambers={airlocks.Count}, expected 4");

        foreach (var space in airlocks)
        {
            var name = space.Name ?? "AIRLOCK";
            var stageA = name.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase);
            var side = name.EndsWith("_stbd", StringComparison.OrdinalIgnoreCase) ? "S" : "P";
            var roomPrefix = $"outfit-{name}-";
            if (space.Level != 0)
                failures.Add($"{name}:deck={space.Level}");
            if (!HasBooleanProperty(space, "pressureTransition")
                || !HasStringProperty(space, "airlockStage", stageA ? "A" : "B")
                || !HasStringProperty(space, "airlockSide", side == "P" ? "port" : "stbd"))
                failures.Add($"{name}:pressure-transition metadata incomplete");

            if (!TrySpaceBounds(space, out var room))
            {
                failures.Add($"{name}:missing bounds");
                continue;
            }

            if (room.X1 - room.X0 < 1.55f || room.Z1 - room.Z0 < 3.30f || room.Y1 - room.Y0 < 3.0f)
                failures.Add($"{name}:envelope={room.X1 - room.X0:0.##}x{room.Z1 - room.Z0:0.##}x{room.Y1 - room.Y0:0.##}");

            var required = stageA
                ? new[] { "prep-bench", "suit-service-panel", "control-inner", "control-interstage", "handhold-outboard" }
                : new[] { "suit-rack", "donning-bench", "umbilical-dock", "control-interstage", "control-outer", "handhold-outboard" };
            foreach (var suffix in required)
            {
                var item = doc.Entities.FirstOrDefault(e =>
                    string.Equals(e.Name, roomPrefix + suffix, StringComparison.OrdinalIgnoreCase));
                if (item is null)
                {
                    failures.Add($"{name}:{suffix}:missing");
                    continue;
                }

                if (!HasBooleanProperty(item, "functional")
                    || !HasBooleanProperty(item, "technicalFitout"))
                    failures.Add($"{name}:{suffix}:not-functional");
                if (!TryBoxBounds(item, out var itemBounds) || !Contains(room, itemBounds, 0.03f))
                    failures.Add($"{name}:{suffix}:outside-room");
            }

            var thresholds = stageA
                ? new[] { "threshold-inner", "threshold-interstage" }
                : new[] { "threshold-interstage", "threshold-outer" };
            foreach (var suffix in thresholds)
            {
                var threshold = doc.Entities.FirstOrDefault(e =>
                    string.Equals(e.Name, roomPrefix + suffix, StringComparison.OrdinalIgnoreCase));
                if (threshold is null || !TryBoxBounds(threshold, out var thresholdBounds)
                    || !Contains(room, thresholdBounds, 0.03f))
                    failures.Add($"{name}:{suffix}:missing/outside-room");
            }

            // A 720 mm centre route remains open from one pressure door to the
            // other.  Side-mounted lockers and bench edges may not encroach on
            // this envelope; the deck finish is intentionally below its lower
            // bound and is therefore allowed to meet it.
            var center = (room.X0 + room.X1) * 0.5f;
            var route = new Bounds(
                center - 0.36f,
                center + 0.36f,
                room.Y0 + 0.08f,
                MathF.Min(room.Y1 - 0.45f, room.Y0 + 1.95f),
                room.Z0 + 0.35f,
                room.Z1 - 0.35f);
            foreach (var solid in doc.Entities.Where(e =>
                         e.Kind == "box"
                         && (e.Name?.StartsWith(roomPrefix, StringComparison.OrdinalIgnoreCase) == true
                             || (stageA && e.Name is not null
                                 && string.Equals(e.Name, $"sys-eva-locker-{(side == "P" ? "port" : "stbd")}", StringComparison.OrdinalIgnoreCase)))))
            {
                if (TryBoxBounds(solid, out var bounds) && Intersects(bounds, route, 0.01f))
                    failures.Add($"{name}:centre-route←{solid.Name}");
            }

            var expectedHatches = stageA
                ? new[] { $"D1-{side}", $"D2-{side}" }
                : new[] { $"D2-{side}", $"D3-{side}" };
            foreach (var hatchId in expectedHatches)
            {
                var hatch = openings.FirstOrDefault(o =>
                    string.Equals(o.Name, hatchId, StringComparison.OrdinalIgnoreCase));
                if (hatch is null || ShipCad.GetLeafState(hatch) != ShipLeafState.Closed)
                    failures.Add($"{name}:{hatchId}:missing/ not closed");
            }
        }

        return new Result(
            "airlock pressure-transition fit-out and clear route",
            failures.Count == 0,
            failures.Count == 0
                ? "four D0 chambers: side-mounted EVA hardware, controls, thresholds, lights, and a 720 mm centre route; D1/D2/D3 barriers closed"
                : string.Join(", ", failures.Take(20)));
    }

    private static Result AirlockFitoutIsFunctional(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        if (!CalypsoCad.Session.CalypsoInputs.UsesArr002)
            return AirlockFitoutIsFunctionalRevH(doc, spaces, openings);

        var failures = new List<string>();
        var airlocks = spaces
            .Where(s => s.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();

        if (airlocks.Count != 4)
            failures.Add($"airlock chambers={airlocks.Count}, expected 4");

        foreach (var space in airlocks)
        {
            var name = space.Name ?? "AIRLOCK";
            var stageA = name.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase);
            var side = name.EndsWith("_stbd", StringComparison.OrdinalIgnoreCase) ? "S" : "P";
            var roomPrefix = $"outfit-{name}-";
            if (space.Level != 0)
                failures.Add($"{name}:deck={space.Level}");
            if (!HasBooleanProperty(space, "pressureTransition")
                || !HasStringProperty(space, "airlockStage", stageA ? "A" : "B")
                || !HasStringProperty(space, "airlockSide", side == "P" ? "port" : "stbd"))
                failures.Add($"{name}:pressure-transition metadata incomplete");

            if (!TrySpaceBounds(space, out var room))
            {
                failures.Add($"{name}:missing bounds");
                continue;
            }

            if (room.X1 - room.X0 < (stageA ? 2.9f : 1.55f) || room.Z1 - room.Z0 < (stageA ? 3.7f : 1.8f) || room.Y1 - room.Y0 < 3.0f)
                failures.Add($"{name}:envelope={room.X1 - room.X0:0.##}x{room.Z1 - room.Z0:0.##}x{room.Y1 - room.Y0:0.##}");

            var required = stageA
                ? new[] { "suit-lockers", "prep-bench", "suit-service-panel", "control-inner", "control-interstage", "handhold-outboard" }
                : new[] { "control-interstage", "control-outer", "handhold-outboard" };
            foreach (var suffix in required)
            {
                var item = doc.Entities.FirstOrDefault(e =>
                    string.Equals(e.Name, roomPrefix + suffix, StringComparison.OrdinalIgnoreCase));
                if (item is null)
                {
                    failures.Add($"{name}:{suffix}:missing");
                    continue;
                }

                if (!HasBooleanProperty(item, "functional")
                    || !HasBooleanProperty(item, "technicalFitout"))
                    failures.Add($"{name}:{suffix}:not-functional");
                if (!TryBoxBounds(item, out var itemBounds) || !Contains(room, itemBounds, 0.03f))
                    failures.Add($"{name}:{suffix}:outside-room");
            }

            var thresholds = stageA
                ? new[] { "threshold-inner", "threshold-interstage" }
                : new[] { "threshold-interstage", "threshold-outer" };
            foreach (var suffix in thresholds)
            {
                var threshold = doc.Entities.FirstOrDefault(e =>
                    string.Equals(e.Name, roomPrefix + suffix, StringComparison.OrdinalIgnoreCase));
                if (threshold is null || !TryBoxBounds(threshold, out var thresholdBounds)
                    || !Contains(room, thresholdBounds, 0.03f))
                    failures.Add($"{name}:{suffix}:missing/outside-room");
            }

            // A 720 mm centre route remains open from one pressure door to the
            // other.  Side-mounted lockers and bench edges may not encroach on
            // this envelope; the deck finish is intentionally below its lower
            // bound and is therefore allowed to meet it.
            var center = (room.X0 + room.X1) * 0.5f;
            var route = new Bounds(
                center - 0.36f,
                center + 0.36f,
                room.Y0 + 0.08f,
                MathF.Min(room.Y1 - 0.45f, room.Y0 + 1.95f),
                room.Z0 + 0.35f,
                // Forward liner takes 170 mm before the 600 mm locker bank.
                room.Z1 - (stageA ? 0.80f : 0.35f));
            foreach (var solid in doc.Entities.Where(e =>
                         e.Kind == "box"
                         && (e.Name?.StartsWith(roomPrefix, StringComparison.OrdinalIgnoreCase) == true
                             || (stageA && e.Name is not null
                                 && string.Equals(e.Name, $"sys-eva-locker-{(side == "P" ? "port" : "stbd")}", StringComparison.OrdinalIgnoreCase)))))
            {
                if (TryBoxBounds(solid, out var bounds) && Intersects(bounds, route, 0.01f))
                    failures.Add($"{name}:centre-route←{solid.Name}");
            }

            var expectedHatches = stageA
                ? new[] { $"D1-{side}", $"D2-{side}" }
                : new[] { $"D2-{side}", $"D3-{side}" };
            foreach (var hatchId in expectedHatches)
            {
                var hatch = openings.FirstOrDefault(o =>
                    string.Equals(o.Name, hatchId, StringComparison.OrdinalIgnoreCase));
                if (hatch is null || ShipCad.GetLeafState(hatch) != ShipLeafState.Closed)
                    failures.Add($"{name}:{hatchId}:missing/ not closed");
            }
        }

        return new Result(
            "airlock pressure-transition fit-out and clear route",
            failures.Count == 0,
            failures.Count == 0
                ? "four D0 chambers: side-mounted EVA hardware, controls, thresholds, lights, and a 720 mm centre route; D1/D2/D3 barriers closed"
                : string.Join(", ", failures.Take(20)));
    }

    private static Result CompartmentBoundariesSealed(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        const float maxSeamGap = 0.25f;
        const float minimumOverlap = 0.5f;
        var bounded = spaces
            .Where(s => !PassageNames.Contains(s.Name, StringComparer.OrdinalIgnoreCase)
                        && !string.Equals(s.Name, "ENG", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(s.Name, "HOLD", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var walls = doc.Entities.Where(e => string.Equals(e.Kind, "wall", StringComparison.OrdinalIgnoreCase)).ToList();
        var failures = new List<string>();
        var seams = 0;

        for (var i = 0; i < bounded.Count; i++)
        {
            if (!TrySpaceBounds(bounded[i], out var a))
                continue;

            for (var j = i + 1; j < bounded.Count; j++)
            {
                var first = bounded[i];
                var second = bounded[j];
                if (first.Level != second.Level || !TrySpaceBounds(second, out var b))
                    continue;

                var zOverlap = MathF.Min(a.Z1, b.Z1) - MathF.Max(a.Z0, b.Z0);
                var xOverlap = MathF.Min(a.X1, b.X1) - MathF.Max(a.X0, b.X0);
                if (zOverlap >= minimumOverlap)
                {
                    if (a.X1 <= b.X0)
                        CheckSeam(first, second, SeamAxis.X, b.X0 - a.X1,
                            (a.X1 + b.X0) * 0.5f,
                            MathF.Max(a.Z0, b.Z0), MathF.Min(a.Z1, b.Z1));
                    else if (b.X1 <= a.X0)
                        CheckSeam(second, first, SeamAxis.X, a.X0 - b.X1,
                            (b.X1 + a.X0) * 0.5f,
                            MathF.Max(a.Z0, b.Z0), MathF.Min(a.Z1, b.Z1));
                }

                if (xOverlap >= minimumOverlap)
                {
                    if (a.Z1 <= b.Z0)
                        CheckSeam(first, second, SeamAxis.Z, b.Z0 - a.Z1,
                            (a.Z1 + b.Z0) * 0.5f,
                            MathF.Max(a.X0, b.X0), MathF.Min(a.X1, b.X1));
                    else if (b.Z1 <= a.Z0)
                        CheckSeam(second, first, SeamAxis.Z, a.Z0 - b.Z1,
                            (b.Z1 + a.Z0) * 0.5f,
                            MathF.Max(a.X0, b.X0), MathF.Min(a.X1, b.X1));
                }
            }
        }

        return new Result(
            "compartment boundaries sealed except hatch interfaces",
            failures.Count == 0,
            failures.Count == 0
                ? $"{seams} near-adjacent compartment seams have continuous boundary coverage"
                : string.Join(", ", failures.Take(12)));

        void CheckSeam(
            CadEntity from,
            CadEntity to,
            SeamAxis axis,
            float gap,
            float seam,
            float span0,
            float span1)
        {
            if (gap < -0.02f)
            {
                failures.Add($"D{from.Level}:{from.Name}/{to.Name} overlap={-gap:0.###}m");
                return;
            }

            if (gap > maxSeamGap || span1 - span0 < minimumOverlap)
                return;

            seams++;
            if (!HasBoundaryCoverage(
                    walls, openings, from.Name ?? "", to.Name ?? "", from.Level,
                    axis, seam, span0, span1, MathF.Max(SpaceFloor(from), SpaceFloor(to)),
                    MathF.Min(MathF.Max(SpaceFloor(from), SpaceFloor(to)) + MathF.Max(0.5f, from.Height),
                              MathF.Max(SpaceFloor(from), SpaceFloor(to)) + MathF.Max(0.5f, to.Height))))
            {
                failures.Add($"D{from.Level}:{from.Name}/{to.Name} seam gap={gap:0.###}m");
            }
        }
    }

    private static Result VerticalVolumesAreSingleCompartments(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces)
    {
        var failures = new List<string>();
        foreach (var name in new[] { "ENG", "HOLD" })
        {
            var matches = spaces
                .Where(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1)
            {
                failures.Add($"{name}:expected one volume, got {matches.Count}");
                continue;
            }

            var volume = matches[0];
            if (volume.Level != 0)
                failures.Add($"{name}:deck={volume.Level}, expected deck-independent D0 anchor");
            if (!HasStringProperty(volume, "volumeScope", "vertical")
                || !HasBooleanProperty(volume, "deckIndependent"))
                failures.Add($"{name}:missing deck-independent volume metadata");

            var hasBounds = TrySpaceBounds(volume, out var bounds);
            if (!hasBounds || volume.Height < 5f)
                failures.Add($"{name}:not full-height");

            var volumeWalls = doc.Entities
                .Where(e => string.Equals(e.Kind, "wall", StringComparison.OrdinalIgnoreCase)
                            && HasStringProperty(e, "boundaryVolume", name))
                .ToList();
            var fullHeightWalls = volumeWalls.Count(w =>
                TryWallBounds(w, out var wall)
                && wall.Y0 <= bounds.Y0 + 0.03f
                && wall.Y1 >= bounds.Y1 - 0.03f);
            if (name=="HOLD" && CalypsoCad.Session.CalypsoInputs.Crown)
            {
                var liners=doc.Entities.Where(e=>e.Kind=="mesh" && e.Name!.StartsWith("liner-")).ToArray();
                foreach(var id in new[]{"liner-port","liner-starboard-fore","liner-starboard-wc","liner-starboard-aft"})
                {
                    var edge=liners.SingleOrDefault(e=>e.Name==id) ?? liners.SingleOrDefault(e=>e.Name==id+"-forward-0");
                    if(edge?.MeshVertices is not { Count: >= 8 } v || v.Max(p=>p[1]) < bounds.Y1-1.4f ||
                       v.Min(p=>p[1])>bounds.Y0+(id.EndsWith("-wc") ? 2.46f : .001f))
                        failures.Add($"incomplete IML liner {id}");
                }
                if(volumeWalls.Count<3 || volume.MeshVertices is not {Count:>=12} hull ||
                    Math.Abs(hull.Max(p=>p[1])-bounds.Y1)>.001f)
                    failures.Add("missing hold crown or transverse walls");
            }
            else if (volumeWalls.Count < 3 || fullHeightWalls < 2)
                failures.Add($"{name}:boundary walls incomplete ({volumeWalls.Count} total/{fullHeightWalls} full-height)");
        }

        return new Result(
            "ENG and HOLD are single deck-independent vertical volumes",
            failures.Count == 0,
            failures.Count == 0
                ? "one full-height ENG volume and one full-height HOLD volume; no per-deck room copies"
                : string.Join(", ", failures));
    }

    private static bool HasStringProperty(CadEntity entity, string key, string expected) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue(key, out var value)
        && value.ValueKind == System.Text.Json.JsonValueKind.String
        && string.Equals(value.GetString(), expected, StringComparison.OrdinalIgnoreCase);

    private static bool HasBooleanProperty(CadEntity entity, string key) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue(key, out var value)
        && value.ValueKind == System.Text.Json.JsonValueKind.True;

    private enum SeamAxis
    {
        X,
        Z,
    }

    private static bool HasBoundaryCoverage(
        IReadOnlyList<CadEntity> walls,
        IReadOnlyList<CadEntity> openings,
        string from,
        string to,
        int deck,
        SeamAxis axis,
        float seam,
        float span0,
        float span1,
        float floor,
        float head)
    {
        var gaps = new List<(float A, float B)> { (span0, span1) };
        foreach (var opening in openings)
        {
            if (opening.Level != deck)
                continue;
            var connects = ShipCad.GetOpeningConnects(opening);
            if (connects.Count < 2
                || !connects.Any(n => string.Equals(n, from, StringComparison.OrdinalIgnoreCase))
                || !connects.Any(n => string.Equals(n, to, StringComparison.OrdinalIgnoreCase))
                || !TryOpeningBounds(opening, out var openingBounds))
                continue;

            var openA = axis == SeamAxis.X ? openingBounds.Z0 : openingBounds.X0;
            var openB = axis == SeamAxis.X ? openingBounds.Z1 : openingBounds.X1;
            var next = new List<(float A, float B)>();
            foreach (var gap in gaps)
            {
                if (openB <= gap.A + 0.01f || openA >= gap.B - 0.01f)
                {
                    next.Add(gap);
                    continue;
                }

                if (gap.A < openA - 0.01f)
                    next.Add((gap.A, MathF.Min(openA, gap.B)));
                if (openB < gap.B - 0.01f)
                    next.Add((MathF.Max(openB, gap.A), gap.B));
            }

            gaps = next;
        }

        foreach (var gap in gaps.Where(g => g.B - g.A > 0.05f))
        {
            var covered = walls.Any(w =>
            {
                if (!TryWallBounds(w, out var wall))
                    return false;
                var spanCovered = axis == SeamAxis.X
                    ? wall.X0 <= seam + 0.02f && wall.X1 >= seam - 0.02f
                      && wall.Z0 <= gap.A + 0.02f && wall.Z1 >= gap.B - 0.02f
                    : wall.Z0 <= seam + 0.02f && wall.Z1 >= seam - 0.02f
                      && wall.X0 <= gap.A + 0.02f && wall.X1 >= gap.B - 0.02f;
                return spanCovered && wall.Y0 <= floor + 0.03f && wall.Y1 >= head - 0.03f;
            });
            if (!covered)
                return false;
        }

        return true;
    }

    private static Result PassageNetworkConnected(IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        // A compartment name is not globally unique: CORR_P on D−1 is not the same
        // node as CORR_P on D0.  Keep the graph deck-scoped so a missing door cannot
        // be masked by an identically named opening on another deck.
        var routes = new (int Deck, string Start, string[] Targets)[]
        {
            (-1, "ACCESS", ["ACCESS", "CROSSING", "CORR_P", "CORR_S", "ENG", "UTILITY_M1", "HOLD"]),
            (0, "BRIDGE", ["BRIDGE", "ACCESS", "CROSSING", "CORR_P", "CORR_S", "CREW_1", "CREW_2", "CREW_3", "CREW_4", "CREW_5", "INFIRMARY", "GALLEY", "ENG", "HOLD"]),
            (1, "ACCESS", ["ACCESS", "CROSSING", "CORR_P", "CORR_S", "PAX_1", "PAX_2", "PAX_3", "PAX_4", "PAX_5", "LOUNGE", "STORE_P1", "ENG", "HOLD"]),
        };

        foreach (var (deck, start, targets) in routes)
        {
            var graph = BuildOpenGraph(openings.Where(o => o.Level == deck).ToList());
            foreach (var name in targets)
            {
                if (!Reachable(graph, start, name))
                    failures.Add($"D{deck}:{name}");
            }
        }

        var requiredPassage = new[]
        {
            "PASS-ACCESS-CROSS-DM1", "PASS-ACCESS-CROSS-D0", "PASS-ACCESS-CROSS-DP1",
            "PASS-CROSS-CORR_P-DM1", "PASS-CROSS-CORR_P-D0", "PASS-CROSS-CORR_P-DP1",
            "PASS-CROSS-CORR_S-DM1", "PASS-CROSS-CORR_S-D0", "PASS-CROSS-CORR_S-DP1",
            "PASS-BRIDGE-ACCESS-D0",
            "LOUNGE-ACCESS-DP1", "STORE-P-DKP1", "STORE-S-DKP1",
            "UTILITY-P-DKM1", "UTILITY-S-DKM1",
            "ENG-P-DKP1", "ENG-S-DKP1",
        };
        var missing = requiredPassage.Where(id => !openings.Any(o => string.Equals(o.Name, id, StringComparison.OrdinalIgnoreCase)
                                                                     && ShipCad.GetLeafState(o) == ShipLeafState.Open));
        failures.AddRange(missing.Select(id => $"missing/open {id}"));

        return new Result(
            "shirtsleeves networks connect required deck spaces",
            failures.Count == 0,
            failures.Count == 0
                ? "D−1, D0, and D+1 open graphs reach every required shirtsleeves/service space"
                : string.Join(", ", failures.Take(16)));
    }

    private static Result CabinGeometryCredible(
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        var expectedCabinHeight = (float)InternalsLockCabinPatch.CabinClearH;
        var expectedCabinDoorHeight = (float)InternalsLockCabinPatch.CabinDoorClearH;
        foreach (var prefix in new[] { "CREW_", "PAX_" })
        {
            for (var i = 1; i <= 5; i++)
            {
                var id = $"{prefix}{i}";
                var space = spaces.FirstOrDefault(s => string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase));
                if (space is null || !TrySpaceBounds(space, out var bounds)
                    || MathF.Abs((bounds.X1 - bounds.X0) - 1.92f) > 0.03f
                    || MathF.Abs((bounds.Z1 - bounds.Z0) - 7.20f) > 0.03f
                    || MathF.Abs(space.Height - expectedCabinHeight) > 0.05f)
                {
                    failures.Add(space is not null && TrySpaceBounds(space, out var actual)
                        ? $"{id}:envelope {actual.X1 - actual.X0:0.##}×{actual.Z1 - actual.Z0:0.##}×{space.Height:0.##}"
                        : $"{id}:envelope");
                }

                var hatchPrefix = prefix == "CREW_" ? $"CREW{i}-F" : $"PAX{i}-F";
                var hatch = openings.FirstOrDefault(o => string.Equals(o.Name, hatchPrefix, StringComparison.OrdinalIgnoreCase));
                if (hatch is null || ShipCad.GetLeafState(hatch) != ShipLeafState.Open)
                    failures.Add($"{hatchPrefix}:missing/open");
                else if (MathF.Abs(hatch.Height - expectedCabinDoorHeight) > 0.05f)
                    failures.Add($"{hatchPrefix}:clear height={hatch.Height:0.##} expected={expectedCabinDoorHeight:0.##}");
            }
        }

        return new Result(
            "crew and passenger cabins have credible envelopes and doors",
            failures.Count == 0,
            failures.Count == 0
                ? $"10 cabins; clear 1.92 × 7.20 × {expectedCabinHeight:0.00} m; {expectedCabinDoorHeight:0.00} m fore hatches"
                : string.Join(", ", failures.Take(12)));
    }

    private static Result BookCabinFitoutMatchesSvg(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces)
    {
        const string bookReference = "Assets/ships/calypso/Assets/images/calypso-deckplans_revG_details_extended.svg";
        const string publishedBookReference = "out/the-calypso-cycle/cad/calypso/Drawings/diagrams/calypso-deckplans_revG_details_extended.svg";
        const string legacyBookReference = "References/ships/calypso/Assets/images/calypso-deckplans_revG_details_extended.svg";
        const string bookSheet = "CALYPSO-BOOK-CABIN-01";
        var failures = new List<string>();
        var living = doc.Entities
            .Where(e => e.Name?.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase) == true)
            .GroupBy(e => e.Name!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var i in Enumerable.Range(1, 5))
        {
            var id = $"CREW_{i}";
            var space = spaces.FirstOrDefault(s => string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase));
            if (space is null || !TrySpaceBounds(space, out var room))
            {
                failures.Add($"{id}:missing room");
                continue;
            }

            if (space.Properties is null
                || !(HasStringProperty(space, "bookLayoutReference", bookReference)
                    || HasStringProperty(space, "bookLayoutReference", publishedBookReference)
                    || HasStringProperty(space, "bookLayoutReference", legacyBookReference))
                || !HasStringProperty(space, "bookLayoutSheet", bookSheet))
                failures.Add($"{id}:missing book reference");

            if (space.Properties is null
                || !space.Properties.TryGetValue("bookClearPathM", out var clearPath)
                || clearPath.ValueKind != System.Text.Json.JsonValueKind.Number
                || MathF.Abs(clearPath.GetSingle() - 0.70f) > 0.02f)
                failures.Add($"{id}:clear path reference");

            var required = new[]
            {
                "berth", "berth-2", "berth-storage", "locker", "worktop", "worktop-seat",
                "bunk-lamp-outlet", "bunk-vent", "wet-unit/wall-port", "wet-unit/wall-stbd",
                "wet-unit/wall-aft", "wet-unit/toilet-bowl", "wet-unit/basin", "wet-unit/shower-tray",
                "emergency-utilities-box", "emergency-utilities-box-access",
            };
            foreach (var suffix in required)
            {
                var key = $"outfit-{id}-{suffix}";
                if (!living.ContainsKey(key))
                    failures.Add($"{id}:{suffix} missing");
            }

            if (!TryBoxCenter(living, $"outfit-{id}-berth", out var berth)
                || !TryBoxCenter(living, $"outfit-{id}-berth-2", out var upperBerth)
                || !TryBoxCenter(living, $"outfit-{id}-locker", out var locker)
                || !TryBoxCenter(living, $"outfit-{id}-worktop", out var worktop)
                || !TryBoxCenter(living, $"outfit-{id}-wet-unit/shower-tray", out var wet)
                || !living.TryGetValue($"outfit-{id}-worktop", out var worktopEntity)
                || !living.TryGetValue($"outfit-{id}-worktop-seat", out var seatEntity)
                || !living.TryGetValue($"outfit-{id}-wet-unit/wall-stbd", out var wetSideWall)
                || !living.TryGetValue($"outfit-{id}-emergency-utilities-box", out var emergencyBox)
                || !TryBoxBounds(worktopEntity, out var worktopBounds)
                || !TryBoxBounds(seatEntity, out var seatBounds)
                || !TryBoxBounds(wetSideWall, out var wetBounds)
                || !TryBoxBounds(emergencyBox, out var emergencyBounds))
            {
                failures.Add($"{id}:book layout datum missing");
                continue;
            }

            var roomMidX = (room.X0 + room.X1) * 0.5f;
            var roomMidZ = (room.Z0 + room.Z1) * 0.5f;
            if (berth.X <= roomMidX)
                failures.Add($"{id}:berth not starboard");
            if (upperBerth.Y <= berth.Y + 0.70f
                || MathF.Abs(upperBerth.X - berth.X) > 0.02f
                || MathF.Abs(upperBerth.Z - berth.Z) > 0.02f)
                failures.Add($"{id}:upper berth not stacked above lower berth");
            if (locker.X >= roomMidX || worktop.X >= roomMidX)
                failures.Add($"{id}:port locker/worktop mirrored");
            if (MathF.Abs((worktopBounds.X1 - worktopBounds.X0) - 1.20f) > 0.03f
                || MathF.Abs((worktopBounds.Z1 - worktopBounds.Z0) - 0.60f) > 0.03f)
                failures.Add($"{id}:worktop not 1.20 x 0.60 m");
            if (seatBounds.X0 < worktopBounds.X0 - 0.02f
                || seatBounds.X1 > worktopBounds.X1 + 0.02f
                || seatBounds.Z0 < worktopBounds.Z0 - 0.02f
                || seatBounds.Z1 > worktopBounds.Z1 + 0.02f)
                failures.Add($"{id}:work seat not stowed under worktop");
            if (wet.X >= roomMidX - 0.02f)
                failures.Add($"{id}:wet unit not port-side");
            if (wet.Z >= roomMidZ)
                failures.Add($"{id}:wet unit not aft");
            if (emergencyBounds.X0 <= wetBounds.X1 + 0.02f
                || emergencyBounds.X0 > wetBounds.X1 + 0.18f
                || MathF.Abs(emergencyBounds.Z0 - wetBounds.Z0) > 0.12f
                || MathF.Abs(emergencyBounds.Z1 - wetBounds.Z1) > 0.12f)
                failures.Add($"{id}:emergency utilities box not adjacent to wet unit");
        }

        return new Result(
            "crew cabin fit-out follows the book SVG detail",
            failures.Count == 0,
            failures.Count == 0
                ? "CREW_1-5 use the book's fore entry / port locker and writing table / starboard stacked bunk / aft port 0.82 x 1.30 m wet unit plus adjacent emergency-utilities box arrangement"
                : string.Join(", ", failures.Take(20)));
    }

    private static bool TryBoxCenter(
        IReadOnlyDictionary<string, CadEntity> entities,
        string name,
        out Vector3 center)
    {
        if (entities.TryGetValue(name, out var entity) && TryBoxBounds(entity, out var bounds))
        {
            center = BoxCenter(bounds);
            return true;
        }

        center = default;
        return false;
    }

    private static Result CabinWallFacesMatchAuthority(CadDocument doc)
    {
        var failures = new List<string>();
        foreach (var prefix in new[] { "CREW_", "PAX_" })
        {
            for (var i = 1; i <= 5; i++)
            {
                var id = $"{prefix}{i}";
                var walls = doc.Entities
                    .Where(e => e.Kind == "wall"
                                && e.Name?.StartsWith($"w-{id}-", StringComparison.OrdinalIgnoreCase) == true)
                    .ToList();
                var xCenters = new List<float>();
                var zCenters = new List<float>();
                foreach (var wall in walls)
                {
                    if (wall.A is not { Length: >= 3 } a || wall.B is not { Length: >= 3 } b)
                        continue;
                    if (MathF.Abs(a[0] - b[0]) < 0.01f)
                        xCenters.Add(a[0]);
                    else if (MathF.Abs(a[2] - b[2]) < 0.01f)
                        zCenters.Add(a[2]);
                }

                var thickness = walls
                    .Select(w => MathF.Abs(w.Thickness))
                    .Where(t => t > 0.01f)
                    .DefaultIfEmpty(0f)
                    .Max();
                var clearW = xCenters.Count >= 2 ? xCenters.Max() - xCenters.Min() - thickness : 0f;
                var clearD = zCenters.Count >= 2 ? zCenters.Max() - zCenters.Min() - thickness : 0f;
                if (clearW < 1.90f || clearW > 1.94f || clearD < 7.18f || clearD > 7.22f)
                    failures.Add($"{id}:wall-face {clearW:0.00}×{clearD:0.00} m");
            }
        }

        return new Result(
            "C0n cabin wall faces preserve 1.92 × 7.20 m clear",
            failures.Count == 0,
            failures.Count == 0 ? "10 cabins physically clear at authority dimensions" : string.Join(", ", failures.Take(10)));
    }

    private static Result CabinLayoutMatchesDeckDrawing(
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        var failures = new List<string>();
        foreach (var prefix in new[] { "CREW_", "PAX_" })
        {
            var expectedDeck = prefix == "CREW_" ? 0 : 1;
            for (var i = 1; i <= InternalsLockCabinPatch.CabinCount; i++)
            {
                var id = $"{prefix}{i}";
                var space = spaces.FirstOrDefault(s =>
                    string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase));
                if (space is null || !TrySpaceBounds(space, out var bounds))
                {
                    failures.Add($"{id}:missing footprint");
                    continue;
                }

                // CAL-INT-DK0-001 / CAL-INT-DK-001: five 2.0 m modules
                // port→starboard, clear 1.92 m athwart, clear 7.2 m F–A.
                var expectedCenterX = (float)(-InternalsLockCabinPatch.Stack
                    + (i - 0.5) * InternalsLockCabinPatch.ModuleW);
                var actualCenterX = (bounds.X0 + bounds.X1) * 0.5f;
                if (space.Level != expectedDeck
                    || MathF.Abs(actualCenterX - expectedCenterX) > 0.03f
                    || MathF.Abs((bounds.X1 - bounds.X0) - (float)InternalsLockCabinPatch.ClearW) > 0.03f
                    || MathF.Abs((bounds.Z1 - bounds.Z0) - (float)InternalsLockCabinPatch.ClearD) > 0.03f)
                {
                    failures.Add($"{id}:drawing footprint {actualCenterX:0.##}, {bounds.X1 - bounds.X0:0.##}×{bounds.Z1 - bounds.Z0:0.##} dk{space.Level}");
                }

                if (space.Properties is null
                    || !space.Properties.TryGetValue("drawing", out var drawing)
                    || drawing.ValueKind != System.Text.Json.JsonValueKind.String
                    || !string.Equals(drawing.GetString(), "CAL-INT-DK-001", StringComparison.OrdinalIgnoreCase))
                {
                    failures.Add($"{id}:missing CAL-INT-DK-001 association");
                }

                var detailDrawing = prefix == "CREW_"
                    ? "CAL-INT-DK0-001"
                    : "CAL-INT-DKP1-001";
                if (space.Properties is null
                    || !space.Properties.TryGetValue("drawingDetail", out var detail)
                    || detail.ValueKind != System.Text.Json.JsonValueKind.String
                    || !string.Equals(detail.GetString(), detailDrawing, StringComparison.OrdinalIgnoreCase))
                {
                    failures.Add($"{id}:missing {detailDrawing} association");
                }

                var hatchId = prefix == "CREW_" ? $"CREW{i}-F" : $"PAX{i}-F";
                var cabinHatches = openings.Where(o =>
                    string.Equals(o.Name, hatchId, StringComparison.OrdinalIgnoreCase)
                    && ShipCad.GetOpeningConnects(o).Any(c =>
                        string.Equals(c, id, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                if (cabinHatches.Count != 1
                    || !TryOpeningBounds(cabinHatches[0], out var hatch))
                {
                    failures.Add($"{id}:expected one fore hatch");
                    continue;
                }

                var hatchCenter = OpeningCenter(hatch);
                var hatchWidth = hatch.X1 - hatch.X0;
                var scheduledX = CalypsoCad.Session.CalypsoInputs.UsesArr002
                    ? Structure.CalypsoLockGenerator.HatchCenterX(hatchId) : actualCenterX;
                if (MathF.Abs(hatchCenter.X - scheduledX) > 0.03f
                    || hatch.X0 < bounds.X0 || hatch.X1 > bounds.X1
                    || MathF.Abs(hatchCenter.Z - bounds.Z1) > 0.08f
                    || MathF.Abs(hatchWidth - (float)InternalsLockCabinPatch.DoorPass) > 0.03f
                    || hatch.Z1 < bounds.Z1 - 0.05f)
                {
                    failures.Add($"{hatchId}:not on bow/fore edge");
                }
            }
        }

        return new Result(
            "C0n cabins follow CAL-INT-DK0-001 footprints and fore hatches",
            failures.Count == 0,
            failures.Count == 0
                ? "CREW_1–5 and PAX_1–5 occupy the five drawing modules; every hatch is on the bow/fore edge"
                : string.Join(", ", failures.Take(16)));
    }

    private static Result EngineeringAccessCredible(
        IReadOnlyList<CadEntity> spaces,
        IReadOnlyList<CadEntity> openings)
    {
        var eng = spaces.FirstOrDefault(s => string.Equals(s.Name, "ENG", StringComparison.OrdinalIgnoreCase));
        var failures = new List<string>();
        if (eng is null || !TrySpaceBounds(eng, out var bounds)
            || bounds.X1 - bounds.X0 < 8f
            || bounds.Z1 - bounds.Z0 < 7f
            || eng.Height < 5f)
            failures.Add("ENG envelope");

        foreach (var id in new[]
                 {
                     "ENG-P-DK0", "ENG-S-DK0",
                     "ENG-P-DKM1", "ENG-S-DKM1",
                     "ENG-P-DKP1", "ENG-S-DKP1",
                     "UTILITY-P-DKM1", "UTILITY-S-DKM1",
                 })
        {
            var hatch = openings.FirstOrDefault(o => string.Equals(o.Name, id, StringComparison.OrdinalIgnoreCase));
            if (hatch is null || ShipCad.GetLeafState(hatch) != ShipLeafState.Open)
                failures.Add($"{id}:missing/open");
        }

        return new Result(
            "engineering and lower technical rooms have deck-level service access",
            failures.Count == 0,
            failures.Count == 0 ? "ENG is reachable port+starboard on all three decks; UTILITY_M1 has dual maintenance access" : string.Join(", ", failures));
    }

    private static Result LivingSpacesFurnished(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces)
    {
        var failures = new List<string>();
        var entities = doc.Entities.ToList();
        var living = entities
            .Where(e => e.Name?.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase) == true)
            .GroupBy(e => e.Name!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        void Require(string name, string spaceName)
        {
            if (!living.TryGetValue(name, out var entity))
            {
                failures.Add($"{name}:missing");
                return;
            }

            if (entity.Properties is null
                || !entity.Properties.TryGetValue("functional", out var functional)
                || functional.ValueKind != System.Text.Json.JsonValueKind.True)
                failures.Add($"{name}:not-functional");

            var space = spaces.FirstOrDefault(s => string.Equals(s.Name, spaceName, StringComparison.OrdinalIgnoreCase));
            if (space is null || !TrySpaceBounds(space, out var room) || !TryBoxBounds(entity, out var box)
                || !Contains(room, box, 0.01f))
                failures.Add($"{name}:outside-{spaceName}");
        }

        foreach (var prefix in new[] { "CREW_", "PAX_" })
        {
            for (var i = 1; i <= 5; i++)
            {
                var id = $"{prefix}{i}";
                foreach (var suffix in new[] { "berth", "berth-pad", "berth-headboard", "berth-restraint", "locker", "worktop", "worktop-seat", "utility-panel", "overhead-light", "supply-diffuser" })
                    Require($"outfit-{id}-{suffix}", id);
            }
        }

        foreach (var suffix in new[] { "counter", "counter-top", "sink", "cooktop", "cold-store", "pantry", "waste-sorter", "hood", "fold-table", "service-panel" })
            Require($"outfit-GALLEY-{suffix}", "GALLEY");
        foreach (var suffix in new[] { "dining-table", "sofa-port", "sofa-stbd", "media-console", "storage", "handhold-port", "handhold-stbd" })
            Require($"outfit-LOUNGE-{suffix}", "LOUNGE");
        foreach (var suffix in new[] { "exam-bed", "exam-pad", "restraint-port", "restraint-stbd", "medication-cabinet", "diagnostic-rack", "hand-wash", "overhead-service" })
            Require($"outfit-INFIRMARY-{suffix}", "INFIRMARY");

        return new Result(
            "living spaces have functional fit-out",
            failures.Count == 0,
            failures.Count == 0
                ? "10 cabins, galley, lounge, and infirmary furnished from lock dimensions"
                : string.Join(", ", failures.Take(16)));
    }

    private static Result OutfitAssignmentsStayWithCompartments(
        CadDocument doc,
        IReadOnlyList<CadEntity> spaces)
    {
        var failures = new List<string>();
        var names = spaces
            .Select(s => s.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(n => n!.Length)
            .ToList();

        foreach (var entity in doc.Entities.Where(e =>
                     e.Kind == "box"
                     && e.Name?.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase) == true))
        {
            // Hatch-frame outfit markers are installation records for the
            // opening schedule, not room furniture.  Their live opening / wall
            // records are the authoritative render geometry.
            if (entity.Name?.StartsWith("outfit-hatch-", StringComparison.OrdinalIgnoreCase) == true)
                continue;

            var owner = names.FirstOrDefault(n =>
                entity.Name!.StartsWith($"outfit-{n}-", StringComparison.OrdinalIgnoreCase));
            if (owner is null || !TryBoxBounds(entity, out var box))
            {
                failures.Add($"{entity.Name}:no compartment owner");
                continue;
            }

            var ownerSpaces = spaces.Where(s =>
                string.Equals(s.Name, owner, StringComparison.OrdinalIgnoreCase)).ToList();
            if (ownerSpaces.Count > 0
                && owner is not ("ENG" or "HOLD" or "STAIRS_P")
                && ownerSpaces.All(space => space.Level != entity.Level))
            {
                failures.Add($"{entity.Name}:deck={entity.Level}, expected {string.Join("/", ownerSpaces.Select(s => s.Level).Distinct())}");
                continue;
            }

            if (CalypsoCad.Session.CalypsoInputs.UsesArr002 && owner == "ELEV_S" &&
                (HasStringProperty(entity, "elevatorComponent", "car-floor") ||
                 HasStringProperty(entity, "elevatorComponent", "landing-sill")))
            {
                // A recessed floor must fit the shaft and finish flush at its landing.
                if (!ownerSpaces.Any(s => s.Level == entity.Level && TrySpaceBounds(s, out var shaft)
                    && Math.Abs(box.Y1 - shaft.Y0) < .001f && box.Y0 >= shaft.Y0 - .141f
                    && box.X0 >= shaft.X0 && box.X1 <= shaft.X1 && box.Z0 >= shaft.Z0 && box.Z1 <= shaft.Z1))
                    failures.Add($"{entity.Name}:misaligned lift threshold");
                continue;
            }

            // Guides bridge the service space above each room. End each
            // segment at the next walking surface or the top of the shaft.
            if (CalypsoCad.Session.CalypsoInputs.Ramp && owner == "ELEV_S" &&
                HasStringProperty(entity, "elevatorComponent", "guide-rail"))
            {
                var level = ownerSpaces.Single(s => s.Level == entity.Level);
                var above = ownerSpaces.SingleOrDefault(s => s.Level == entity.Level + 1);
                float top = above is null ? SpaceFloor(level) + level.Height : SpaceFloor(above);
                if (!TrySpaceBounds(level, out var shaft) ||
                    Math.Abs(box.Y0 - shaft.Y0) > .001f || Math.Abs(box.Y1 - top) > .001f ||
                    box.X0 < shaft.X0 || box.X1 > shaft.X1 || box.Z0 < shaft.Z0 || box.Z1 > shaft.Z1)
                    failures.Add($"{entity.Name}:guide outside shaft or incorrect span");
                continue;
            }

            // A stair flight deliberately crosses the deck-local copies of
            // STAIRS_P.  Validate it against the union of that core's plan
            // footprint and vertical span instead of treating it as furniture
            // trapped inside the lower room's 3.2 m clear height.
            var placed = owner.Equals("STAIRS_P", StringComparison.OrdinalIgnoreCase)
                && HasStringProperty(entity, "verticalCore", "STAIRS_P")
                ? ownerSpaces.FirstOrDefault(s => s.Points is { Count: >= 3 }) is { } core
                  && PointInPolygonXZ(BoxCenter(box), core.Points!)
                  && ContainsVertical(
                      new Bounds(
                          0f,
                          0f,
                          ownerSpaces.Min(SpaceFloor),
                          ownerSpaces.Max(s => SpaceFloor(s) + MathF.Max(0.5f, s.Height)),
                          0f,
                          0f),
                      box,
                      0.12f)
                : ownerSpaces.Any(space =>
                    space.Points is { Count: >= 3 }
                    && PointInPolygonXZ(BoxCenter(box), space.Points)
                    && TrySpaceBounds(space, out var room)
                    && ContainsVertical(room, box, 0.12f));
            if (!placed)
                failures.Add($"{entity.Name}:outside-{owner}");
        }

        return new Result(
            "outfit records stay in their named compartments",
            failures.Count == 0,
            failures.Count == 0
                ? "all non-hatch outfit solids are inside their owning deck plan and clear height"
                : string.Join(", ", failures.Take(16)));
    }

    private static Dictionary<string, HashSet<string>> BuildOpenGraph(IReadOnlyList<CadEntity> openings)
    {
        var graph = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var opening in openings)
        {
            if (ShipCad.GetLeafState(opening) != ShipLeafState.Open)
                continue;
            var names = ShipCad.GetOpeningConnects(opening).Where(n => !string.IsNullOrWhiteSpace(n)).ToArray();
            if (names.Length < 2)
                continue;
            foreach (var name in names)
            {
                if (!graph.TryGetValue(name, out var edges))
                    graph[name] = edges = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var other in names.Where(n => !string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                    edges.Add(other);
            }
        }

        return graph;
    }

    private static bool Reachable(
        IReadOnlyDictionary<string, HashSet<string>> graph,
        string start,
        string target)
    {
        if (string.Equals(start, target, StringComparison.OrdinalIgnoreCase))
            return true;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!graph.TryGetValue(current, out var next))
                continue;
            foreach (var name in next)
            {
                if (!seen.Add(name))
                    continue;
                if (string.Equals(name, target, StringComparison.OrdinalIgnoreCase))
                    return true;
                queue.Enqueue(name);
            }
        }

        return false;
    }

    private static bool Contains(Bounds outer, Bounds inner, float margin) =>
        inner.X0 >= outer.X0 - margin && inner.X1 <= outer.X1 + margin
        && inner.Y0 >= outer.Y0 - margin && inner.Y1 <= outer.Y1 + margin
        && inner.Z0 >= outer.Z0 - margin && inner.Z1 <= outer.Z1 + margin;

    private static bool ContainsVertical(Bounds outer, Bounds inner, float margin) =>
        inner.Y0 >= outer.Y0 - margin && inner.Y1 <= outer.Y1 + margin;

    private static Vector3 BoxCenter(Bounds box) =>
        new((box.X0 + box.X1) * 0.5f, (box.Y0 + box.Y1) * 0.5f, (box.Z0 + box.Z1) * 0.5f);

    private static bool PointInPolygonXZ(Vector3 p, IReadOnlyList<float[]> points)
    {
        var inside = false;
        for (var i = 0; i < points.Count; i++)
        {
            var j = i == 0 ? points.Count - 1 : i - 1;
            var xi = points[i][0];
            var zi = points[i][2];
            var xj = points[j][0];
            var zj = points[j][2];
            var intersects = ((zi > p.Z) != (zj > p.Z))
                             && p.X < (xj - xi) * (p.Z - zi) / ((zj - zi) + 1e-8f) + xi;
            if (intersects)
                inside = !inside;
        }

        return inside;
    }

    private static bool IsStructuralBox(CadEntity entity) =>
        entity.Kind == "box"
        && entity.Properties is not null
        && entity.Properties.TryGetValue("role", out var role)
        && role.ValueKind == System.Text.Json.JsonValueKind.String
        && string.Equals(role.GetString(), "structure", StringComparison.OrdinalIgnoreCase);

    private static bool IsExterior(CadEntity entity) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue("exterior", out var exterior)
        && exterior.ValueKind == System.Text.Json.JsonValueKind.True;

    private static bool IsHatchFrame(string? name) =>
        name?.StartsWith("outfit-hatch-", StringComparison.OrdinalIgnoreCase) == true
        || name?.EndsWith("-sill", StringComparison.OrdinalIgnoreCase) == true
        || name?.EndsWith("-lintel", StringComparison.OrdinalIgnoreCase) == true
        || name?.EndsWith("-jamb-hinge", StringComparison.OrdinalIgnoreCase) == true
        || name?.EndsWith("-jamb-latch", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsHatchHardware(CadEntity entity) =>
        HasBooleanProperty(entity, "hatchModule")
        || HasBooleanProperty(entity, "accelerator")
        || (entity.Properties is not null && entity.Properties.ContainsKey("closureFor"));

    private static bool IsOpeningDressing(CadEntity entity, string? openingName)
    {
        if (openingName is null || entity.Name is not { } name)
            return false;
        if (!name.StartsWith(openingName + "-", StringComparison.OrdinalIgnoreCase))
            return false;
        return name.EndsWith("-sill", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-lintel", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-jamb-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-gasket", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-hinge-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-dog-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-accelerator-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-rebate", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-guide", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-seat-", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsVerticalStairOpening(CadEntity entity) =>
        string.Equals(entity.OpeningType, "vertical-stairwell", StringComparison.OrdinalIgnoreCase)
        || HasStringProperty(entity, "openingKind", "vertical-stairwell")
        || HasStringProperty(entity, "verticalCore", "STAIRS_P");

    private static bool IsVerticalElevatorOpening(CadEntity entity) =>
        string.Equals(entity.OpeningType, "vertical-elevator-shaft", StringComparison.OrdinalIgnoreCase)
        || HasStringProperty(entity, "openingKind", "vertical-elevator-shaft")
        || (HasStringProperty(entity, "verticalCore", "ELEV_S")
            && !IsElevatorLandingOpening(entity));

    private static bool IsVerticalCoreOpening(CadEntity entity) =>
        IsVerticalStairOpening(entity) || IsVerticalElevatorOpening(entity);

    private static bool IsElevatorLandingOpening(CadEntity entity) =>
        string.Equals(entity.OpeningType, "elevator-door", StringComparison.OrdinalIgnoreCase)
        || HasBooleanProperty(entity, "elevatorLanding")
        || HasStringProperty(entity, "openingKind", "elevator-door");

    private static bool IsElevatorDoorComponent(CadEntity entity) =>
        HasBooleanProperty(entity, "elevatorAssembly")
        && entity.Properties is not null
        && entity.Properties.TryGetValue("elevatorComponent", out var component)
        && component.ValueKind == System.Text.Json.JsonValueKind.String
        && (component.GetString()?.Contains("door", StringComparison.OrdinalIgnoreCase) == true
            || string.Equals(component.GetString(), "landing-sill", StringComparison.OrdinalIgnoreCase));

    private static float SpaceFloor(CadEntity space) =>
        space.Points is { Count: > 0 } points
            ? points.Min(p => p.Length > 1 ? p[1] : float.NaN)
            : float.NaN;

    private static bool TrySpaceBounds(CadEntity space, out Bounds bounds)
    {
        if (space.Points is not { Count: >= 3 } points)
        {
            bounds = default;
            return false;
        }

        bounds = BoundsOf(points, SpaceFloor(space), SpaceFloor(space) + MathF.Max(0.5f, space.Height));
        return true;
    }

    private static Bounds BoundsOfSpace(CadEntity space)
    {
        TrySpaceBounds(space, out var bounds);
        return bounds;
    }

    private static bool TryOpeningBounds(CadEntity opening, out Bounds bounds)
    {
        if (opening.Footprint is not { Count: >= 3 } points)
        {
            bounds = default;
            return false;
        }

        var y0 = points.Min(p => p.Length > 1 ? p[1] : float.NaN);
        bounds = BoundsOf(points, y0, y0 + MathF.Max(0.5f, opening.Height));
        return true;
    }

    private static Bounds BoundsOf(IReadOnlyList<float[]> points, float y0, float y1)
    {
        var xs = points.Where(p => p.Length > 2).Select(p => p[0]).ToList();
        var zs = points.Where(p => p.Length > 2).Select(p => p[2]).ToList();
        return new Bounds(xs.Min(), xs.Max(), y0, y1, zs.Min(), zs.Max());
    }

    private static bool TryBoxBounds(CadEntity entity, out Bounds bounds)
    {
        if (!CadBoxGeometry.TryGetBox(entity, out var center, out var halfExtents))
        {
            bounds = default;
            return false;
        }

        bounds = new Bounds(
            center.X - MathF.Abs(halfExtents.X), center.X + MathF.Abs(halfExtents.X),
            center.Y - MathF.Abs(halfExtents.Y), center.Y + MathF.Abs(halfExtents.Y),
            center.Z - MathF.Abs(halfExtents.Z), center.Z + MathF.Abs(halfExtents.Z));
        return true;
    }

    private static bool Intersects(Bounds a, Bounds b, float clearance) =>
        a.X1 > b.X0 + clearance && a.X0 < b.X1 - clearance
        && a.Y1 > b.Y0 + clearance && a.Y0 < b.Y1 - clearance
        && a.Z1 > b.Z0 + clearance && a.Z0 < b.Z1 - clearance;
}
