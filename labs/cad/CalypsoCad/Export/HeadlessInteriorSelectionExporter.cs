using System.Numerics;
using CalypsoCad.Session;
using CalypsoCad.Viewport;
using CalypsoCad.Visibility;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;
using Novolis.Silk;
using Novolis.Silk.Capture;

namespace CalypsoCad.Export;

/// <summary>
/// Deliberate interior review set: representative rooms, both ends of long
/// passages, both sides of the accommodation blocks, and the two special
/// multi-deck volumes. This is a still set, not an indiscriminate camera dump.
/// </summary>
internal static class HeadlessInteriorSelectionExporter
{
    private readonly record struct RoomView(
        string FileStem,
        string SpaceName,
        int Deck,
        Vector3 Direction);

    private static readonly RoomView[] RoomViews =
    [
        new("01-bridge-forward", "BRIDGE", 0, Vector3.UnitZ),
        new("02-bridge-port", "BRIDGE", 0, -Vector3.UnitX),
        new("bridge-aft", "BRIDGE", 0, -Vector3.UnitZ),
        new("03-port-corridor-bow", "CORR_P", 0, Vector3.UnitZ),
        new("04-port-corridor-stern", "CORR_P", 0, -Vector3.UnitZ),
        new("starboard-corridor-bow", "CORR_S", 0, Vector3.UnitZ),
        new("starboard-corridor-stern", "CORR_S", 0, -Vector3.UnitZ),
        new("05-crew-1-forward", "CREW_1", 0, Vector3.UnitZ),
        new("06-crew-1-aft", "CREW_1", 0, -Vector3.UnitZ),
        new("crew-2-forward", "CREW_2", 0, Vector3.UnitZ),
        new("crew-3-forward", "CREW_3", 0, Vector3.UnitZ),
        new("crew-4-forward", "CREW_4", 0, Vector3.UnitZ),
        new("crew-5-forward", "CREW_5", 0, Vector3.UnitZ),
        new("07-galley-forward", "GALLEY", 0, Vector3.UnitZ),
        new("08-infirmary-forward", "INFIRMARY", 0, Vector3.UnitZ),
        // The airlock chambers run fore/aft along the shell blister.  A is
        // entered from CROSSING on its inboard side, so the useful inspection
        // view looks aft through D2 rather than into the blind forward end.
        // A is entered from CROSSING through the inboard D1 side hatch.  Aim
        // across that chamber so the review frame proves the side-interface
        // rather than staring at the blind end wall.
        // Airlock A is four metres fore/aft but only 1.6 m across.  Look down
        // its long axis so the still proves the chamber and D2 interface
        // instead of staring into a side wall / closed leaf.
        new("09-airlock-a-port", "AIRLOCK_A_port", 0, -Vector3.UnitZ),
        new("airlock-b-port", "AIRLOCK_B_port", 0, -Vector3.UnitZ),
        new("airlock-a-starboard", "AIRLOCK_A_stbd", 0, -Vector3.UnitZ),
        new("10-engineering-up", "ENG", 0, Vector3.UnitY),
        new("11-engineering-down", "ENG", 0, -Vector3.UnitY),
        new("engineering-forward", "ENG", 0, Vector3.UnitZ),
        new("engineering-aft", "ENG", 0, -Vector3.UnitZ),
        // The technical volumes are inspected down their service routes.  A
        // centered fore/aft pose shows both equipment banks without putting
        // the camera against a rack face; FUEL is deliberately low and
        // crouched because it is a crawl/service void, not a standing room.
        new("14-utility-m1-forward", "UTILITY_M1", -1, Vector3.UnitZ),
        new("utility-m1-aft", "UTILITY_M1", -1, -Vector3.UnitZ),
        new("15-fuel-service", "FUEL", -1, Vector3.UnitZ),
        new("fuel-service-aft", "FUEL", -1, -Vector3.UnitZ),
        new("m1-access-forward", "ACCESS", -1, Vector3.UnitZ),
        new("m1-crossing-aft", "CROSSING", -1, -Vector3.UnitZ),
        new("m1-stairs-port", "STAIRS_P", -1, Vector3.UnitZ),
        new("m1-stairs-oblique", "STAIRS_P", -1, -Vector3.UnitX),
        new("m1-elevator-starboard", "ELEV_S", -1, Vector3.UnitZ),
        new("deck0-elevator-car", "ELEV_S", 0, Vector3.UnitZ),
        // LOUNGE is a broad athwartship common room.  Keep the paired
        // cross-room views so both sofa banks and the centre table are read;
        // the earlier fore/aft aim only showed a close bulkhead/ceiling plane.
        new("18-lounge-forward", "LOUNGE", 1, Vector3.UnitZ),
        new("lounge-aft", "LOUNGE", 1, -Vector3.UnitZ),
        new("19-pax-1-forward", "PAX_1", 1, Vector3.UnitZ),
        new("20-pax-1-aft", "PAX_1", 1, -Vector3.UnitZ),
        new("pax-2-forward", "PAX_2", 1, Vector3.UnitZ),
        new("pax-3-forward", "PAX_3", 1, Vector3.UnitZ),
        new("pax-4-forward", "PAX_4", 1, Vector3.UnitZ),
        new("pax-5-forward", "PAX_5", 1, Vector3.UnitZ),
        new("store-p1-forward", "STORE_P1", 1, Vector3.UnitZ),
        new("21-store-p1-stern", "STORE_P1", 1, -Vector3.UnitZ),
        new("deck1-pax-5-aft", "PAX_5", 1, -Vector3.UnitZ),
        new("deck1-lounge-starboard", "LOUNGE", 1, Vector3.UnitX),
        new("deck1-store-port", "STORE_P1", 1, -Vector3.UnitX),
        new("deck0-galley-aft", "GALLEY", 0, -Vector3.UnitZ),
        new("deck0-infirmary-aft", "INFIRMARY", 0, -Vector3.UnitZ),
        new("deck0-airlock-b-starboard", "AIRLOCK_B_stbd", 0, -Vector3.UnitZ),
    ];

    public static IReadOnlyList<string> Export(
        CalypsoSession session,
        CalypsoRenderer renderer,
        int width = SilkCaptureSize.UhdWidth,
        int height = SilkCaptureSize.UhdHeight)
    {
        var outputDirectory = Path.Combine(
            CalypsoProjectPaths.RendersExportsDirectory,
            "interior-selection");
        Directory.CreateDirectory(outputDirectory);

        var previousSelected = session.SelectedSpaceId;
        var previousPlanFocus = session.PlanFocusSpaceId;
        var previousView = session.ViewMode;
        var previousWire = session.WireMeshMode;
        var previousDeck = session.DeckFilter;
        var previousLayers = session.VisualLayers;
        var previousHud = session.ShowWalkthroughHud;
        var previousVisibility = session.Visibility.CaptureSnapshot();

        var jobs = new List<(string Path, Action Prepare)>();
        foreach (var view in RoomViews)
        {
            var captured = view;
            jobs.Add((
                Path.Combine(outputDirectory, $"interior-{captured.FileStem}.png"),
                () => PrepareRoom(session, renderer, captured)));
        }

        var deckPlansDirectory = Path.Combine(
            CalypsoProjectPaths.RendersDirectory,
            "deck-plans");
        Directory.CreateDirectory(deckPlansDirectory);
        foreach (var old in Directory.EnumerateFiles(deckPlansDirectory, "*.png"))
            File.Delete(old);

        foreach (var deck in new[] { -1, 0, 1 })
        {
            var capturedDeck = deck;
            jobs.Add((
                Path.Combine(deckPlansDirectory, $"plan-{DeckLabel(capturedDeck)}.png"),
                () => PrepareDeckPlan(session, capturedDeck)));
        }

        jobs.Add((
            Path.Combine(deckPlansDirectory, "cabins-dk0-drawing-review.png"),
            () => PrepareCabinPlan(session, 0, "CREW_3")));
        jobs.Add((
            Path.Combine(deckPlansDirectory, "cabins-dkp1-drawing-review.png"),
            () => PrepareCabinPlan(session, 1, "PAX_3")));

        jobs.Add((
            Path.Combine(outputDirectory, "12-hold-c40-aisle-aft.png"),
            () => PreparePreset(session, renderer, "catwalk-containers", "hold-c40-aisle-aft")));
        jobs.Add((
            Path.Combine(outputDirectory, "13-hold-port-aisle-forward.png"),
            () => PreparePreset(session, renderer, "catwalk-passage-port-clean", "hold-port-aisle-forward")));
        jobs.Add((
            Path.Combine(outputDirectory, "16-hold-starboard-aisle-forward.png"),
            () => PreparePreset(session, renderer, "catwalk-passage-stbd", "hold-starboard-aisle-forward")));
        jobs.Add((
            Path.Combine(outputDirectory, "17-hold-span-port-to-starboard.png"),
            () => PreparePreset(session, renderer, "catwalk-span", "hold-span-port-to-starboard")));
        jobs.Add((
            Path.Combine(outputDirectory, "hold-c40-container-quarter.png"),
            () => PreparePreset(session, renderer, "catwalk-containers-quarter", "hold-c40-container-quarter")));
        jobs.Add((
            Path.Combine(outputDirectory, "hold-port-aisle-aft.png"),
            () => PreparePreset(session, renderer, "catwalk-passage-port", "hold-port-aisle-aft")));
        jobs.Add((
            Path.Combine(outputDirectory, "hold-span-low-oblique.png"),
            () => PreparePreset(session, renderer, "catwalk-span", "hold-span-low-oblique")));

        try
        {
            // Headless sessions may restore the user's last "primary structure"
            // state, which intentionally hides the entire interior branch.  The
            // selection set is an interior review deliverable, so establish a
            // clean arrangement state before preparing any camera.  Applying a
            // snapshot also clears stale overrides instead of layering this
            // export on top of a persisted visibility preset.
            session.Visibility.ApplySnapshot(
                VisibilityPresets.ArrangementNoSolidOml(),
                recordUndo: false,
                asPreset: "interior-selection");

            Console.WriteLine(
                $"Interior selection (Silk stills): {jobs.Count} frames @ {width}x{height} → {outputDirectory}");
            return SilkHeadlessCapture.CaptureSequence(
                width,
                height,
                jobs,
                frame => renderer.DrawFrame(frame, 0f));
        }
        finally
        {
            session.SelectedSpaceId = previousSelected;
            session.PlanFocusSpaceId = previousPlanFocus;
            session.ViewMode = previousView;
            session.WireMeshMode = previousWire;
            session.DeckFilter = previousDeck;
            session.VisualLayers = previousLayers;
            session.ShowWalkthroughHud = previousHud;
            session.Visibility.ApplySnapshot(
                previousVisibility,
                recordUndo: false,
                asPreset: previousVisibility.Label);
            renderer.SyncInteriorFromSelection();
        }
    }

    private static void PrepareRoom(
        CalypsoSession session,
        CalypsoRenderer renderer,
        RoomView view)
    {
        var space = session.Spaces.FirstOrDefault(candidate =>
            candidate.Level == view.Deck
            && string.Equals(candidate.Name, view.SpaceName, StringComparison.OrdinalIgnoreCase));
        if (space?.Points is not { Count: >= 3 } points)
            throw new InvalidOperationException(
                $"Interior selection space '{view.SpaceName}' on deck {view.Deck} is missing.");

        session.ViewMode = CalypsoViewMode.Interior;
        // Keep perspective stills physically honest.  The drawing comparison
        // is exported as a separate orthographic plan below; using a cutaway
        // in the room still leaked distant structural objects into the cabin
        // and made a correct pressure boundary look like a different layout.
        session.WireMeshMode = CalypsoWireMeshMode.None;
        session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
        session.ShowWalkthroughHud = true;
        session.SelectedHookId = null;
        session.SelectedSpaceId = space.Id;
        session.DeckFilter = space.Level;

        var ring = points.Select(SvgCoords.FromArray).ToArray();
        BoundsOf(ring, out var min, out var max);
        var size = max - min;
        var direction = Vector3.Normalize(view.Direction);
        var center = (min + max) * 0.5f;

        // Deck -1 has deliberately different room types: a low propellant
        // service volume, a broad transverse junction, a stair, and a tall
        // utility bay.  Use inspection poses that reveal their fit-out and
        // preserve the clear route, rather than applying one generic corridor
        // camera to all of them.
        if (view.Deck == -1)
        {
            var floorY = min.Y;
            var roomName = view.SpaceName;
            if (string.Equals(roomName, "FUEL", StringComparison.OrdinalIgnoreCase))
            {
                var sign = direction.Z >= 0f ? 1f : -1f;
                // Stay in the narrow clear slot between the paired main
                // tanks.  The fore pose clears the RCS tank; the aft pose
                // clears both tank end caps and looks back toward the
                // isolation/service end of the bay.
                renderer.SetInteriorPose(
                    new Vector3(center.X, floorY + 0.42f,
                        sign > 0f ? min.Z + 4.65f : max.Z - 0.72f),
                    new Vector3(center.X, floorY + 0.50f,
                        sign > 0f ? max.Z - 2.10f : min.Z + 5.00f));
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }

            if (string.Equals(roomName, "UTILITY_M1", StringComparison.OrdinalIgnoreCase))
            {
                var sign = direction.Z >= 0f ? 1f : -1f;
                // The centered route is intentionally well clear of the aft
                // manifold and the nearest fore/aft rack, while still making
                // both port and starboard banks readable in perspective.
                renderer.SetInteriorPose(
                    new Vector3(center.X, floorY + 1.55f,
                        sign > 0f ? min.Z + 3.20f : max.Z - 3.20f),
                    new Vector3(center.X, floorY + 1.62f,
                        sign > 0f ? max.Z - 3.10f : min.Z + 3.10f));
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }

            if (string.Equals(roomName, "CROSSING", StringComparison.OrdinalIgnoreCase))
            {
                renderer.SetInteriorPose(
                    new Vector3(min.X + 1.0f, floorY + 1.55f, center.Z),
                    new Vector3(max.X - 1.0f, floorY + 1.55f, center.Z));
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }

            if (string.Equals(roomName, "ACCESS", StringComparison.OrdinalIgnoreCase))
            {
                renderer.SetInteriorPose(
                    new Vector3(center.X, floorY + 1.45f, min.Z + 0.75f),
                    new Vector3(center.X, floorY + 1.45f, max.Z - 0.75f));
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }

            if (string.Equals(roomName, "STAIRS_P", StringComparison.OrdinalIgnoreCase))
            {
                // Match the live viewer: enter from the DK-1 landing and aim
                // uphill toward DK0 so the tread surfaces, risers, landing,
                // and handrails are visible instead of their undersides.
                if (MathF.Abs(direction.X) > 0.5f)
                {
                    renderer.SetInteriorPose(
                        new Vector3(max.X - 0.48f, floorY + 1.48f, center.Z + 0.35f),
                        new Vector3(min.X + 0.62f, floorY + 1.70f, center.Z + 0.35f));
                    renderer.SetInteriorReviewStyle("stairs-review");
                    session.StatusText = $"interior-selection:{view.FileStem}";
                    return;
                }
                var stairX = min.X + 0.66f;
                renderer.SetInteriorPose(
                    new Vector3(stairX, floorY + 1.18f, max.Z - 0.78f),
                    new Vector3(stairX, floorY + 2.35f, min.Z + 1.15f));
                renderer.SetInteriorReviewStyle("stairs-review");
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }

            if (string.Equals(roomName, "ELEV_S", StringComparison.OrdinalIgnoreCase))
            {
                // The landing door is on the aft end of the shaft. Look from
                // the fore side toward it so the sill, split leaves, jambs,
                // and call panel are visible in the still.
                renderer.SetInteriorPose(
                    new Vector3(center.X, floorY + 1.35f, max.Z - 0.85f),
                    new Vector3(center.X, floorY + 1.35f, min.Z + 0.85f));
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }
        }

        if (view.Deck == 0
            && string.Equals(view.SpaceName, "ELEV_S", StringComparison.OrdinalIgnoreCase))
        {
            // D0 is the review position for the actual car shell. Look through
            // the fore landing opening from just outside the shaft so the car
            // floor, outline, split door opening, and landing threshold are
            // all visible in one controlled cutaway.
            var floorY = min.Y;
            var carReviewEye = new Vector3(center.X, floorY + 1.35f, min.Z - 2.25f);
            var carReviewTarget = new Vector3(center.X, floorY + 1.20f, min.Z + 0.95f);
            renderer.SetInteriorCutawayPose(carReviewEye, carReviewTarget);
            renderer.SetInteriorReviewStyle("elevator-review");
            session.StatusText = $"interior-selection:{view.FileStem}";
            return;
        }

        if (view.SpaceName.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase))
        {
            // Review from the actual access interface, not straight down the
            // tunnel at the next closed pressure leaf.  A is approached from
            // D1 on the inboard side; B is approached from D2 at its fore
            // end.  The review pose leaves the far D2/D3 barrier visible.
            var port = view.SpaceName.EndsWith("_port", StringComparison.OrdinalIgnoreCase);
            var stageA = view.SpaceName.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase);
            Vector3 airlockEye;
            Vector3 look;
            if (stageA)
            {
                var inboardX = port ? max.X : min.X;
                airlockEye = new Vector3(
                    inboardX + (port ? 1.75f : -1.75f),
                    min.Y + 1.48f,
                    min.Z + size.Z * 0.58f);
                look = new Vector3(
                    center.X,
                    min.Y + 1.35f,
                    min.Z + MathF.Min(0.95f, size.Z * 0.24f));
            }
            else
            {
                var outboardOffset = port ? -0.24f : 0.24f;
                airlockEye = new Vector3(
                    center.X + (port ? 0.12f : -0.12f),
                    min.Y + 1.48f,
                    max.Z + 1.75f);
                look = new Vector3(
                    center.X + outboardOffset,
                    min.Y + 1.35f,
                    min.Z + MathF.Min(0.90f, size.Z * 0.25f));
            }
            renderer.SetAirlockReviewPose(airlockEye, look);
            session.StatusText = $"interior-selection:{view.FileStem}";
            return;
        }

        var eyeY = min.Y + Math.Clamp(space.Height * 0.55f, 0.65f, 1.95f);
        var eye = new Vector3(center.X, eyeY, center.Z);
        var span = MathF.Abs(direction.X) > MathF.Abs(direction.Z) ? size.X : size.Z;
        var isCabin = view.SpaceName.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
                      || view.SpaceName.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase);
        var isBroadCommonRoom = string.Equals(view.SpaceName, "LOUNGE", StringComparison.OrdinalIgnoreCase);
        // The first-generation stills put the camera too close to the near
        // bulkhead.  Use a human-scale setback for cabins/common rooms so the
        // clear envelope and its fit-out are visible in the same frame.
        var eyeOffset = isCabin
            // Stand inside the cabin's clear cell and look toward the fore
            // hatch. The room fit-out, not the closed hatch boundary, should
            // define the review image.
            ? MathF.Min(0.95f, MathF.Max(0.80f, span * 0.13f))
            : MathF.Min(
                MathF.Max(0.45f, span * (isBroadCommonRoom ? 0.30f : 0.20f)),
                MathF.Max(0.45f, span * 0.42f));
        if (MathF.Abs(direction.Y) > 0.5f)
        {
            if (string.Equals(view.SpaceName, "ENG", StringComparison.OrdinalIgnoreCase))
            {
                // ENG is a continuous pressure volume, not a vertical room
                // stack. A straight-up/down camera only sees the overhead or
                // floor finish. Use two port-side cutaways instead, keeping
                // the full-height volume while showing the tank, equipment
                // banks, and clear aisle without putting a bulkhead in front
                // of the inspection lens.
                var foreView = direction.Y > 0f;
                var engEye = foreView
                    ? new Vector3(min.X - 2.50f, min.Y + 2.40f, min.Z + 1.45f)
                    : new Vector3(min.X - 2.50f, min.Y + 2.40f, max.Z + 1.45f);
                var engTarget = new Vector3(
                    center.X,
                    min.Y + 1.65f,
                    foreView ? min.Z + 2.65f : max.Z - 2.65f);
                renderer.SetInteriorCutawayPose(engEye, engTarget);
                renderer.SetInteriorReviewStyle("engineering-review");
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }

            // Space.Points is the floor footprint, so max.Y is still the
            // floor elevation.  Use the declared room height for the ceiling
            // side of a full-height volume such as ENG.
            var floorY = min.Y;
            var ceilingY = floorY + Math.Max(2.2f, space.Height);
            eye = new Vector3(center.X, direction.Y > 0f ? floorY + 1.8f : ceilingY - 1.8f, center.Z);
            var targetY = direction.Y > 0f ? ceilingY - 1.4f : floorY + 1.4f;
            renderer.SetInteriorPose(eye, new Vector3(center.X, targetY, center.Z));
        }
        else
        {
            if (isCabin)
            {
                // Cabin drawings place the sole access hatch on the fore/bow
                // boundary. Use a controlled side cutaway so the complete
                // 1.92 x 7.20 m clear cell and its bathroom/utilities/bunks
                // can be read together without placing the lens inside a
                // berth or service box.
                var reviewZ = direction.Z > 0f ? min.Z + 0.95f : max.Z - 0.95f;
                var cabinReviewEye = new Vector3(max.X + 1.25f, min.Y + 1.10f, reviewZ);
                var cabinReviewTarget = new Vector3(center.X, min.Y + 1.05f, center.Z);
                renderer.SetInteriorCutawayPose(cabinReviewEye, cabinReviewTarget);
                renderer.SetInteriorReviewStyle("cabin-review");
                session.StatusText = $"interior-selection:{view.FileStem}";
                return;
            }
            else
            {
                eye -= direction * eyeOffset;
            }
            // Keep ordinary room shots aimed into the useful interior volume,
            // not through it into the far bulkhead. Long passageways and the
            // two technical volumes can use a longer sight line.
            var lookDistance = IsLongSight(view.SpaceName)
                ? MathF.Max(2.2f, span * 0.30f)
                : isCabin
                    ? MathF.Min(2.25f, MathF.Max(1.45f, span * 0.30f))
                    : isBroadCommonRoom
                        ? MathF.Min(2.6f, MathF.Max(1.35f, span * 0.30f))
                        : MathF.Min(1.2f, MathF.Max(0.65f, span * 0.16f));
            var look = isCabin
                // A drawing-faithful cabin view is centred on the room rather
                // than aimed at the floor-side aft furniture.  This exposes
                // the full 7.2 m F–A run and keeps the fore hatch in the shot.
                ? center
                : center + direction * lookDistance;
            look.Y = isCabin ? min.Y + 1.35f : eye.Y;
            renderer.SetInteriorPose(eye, look);
            if (isCabin)
                renderer.SetInteriorReviewStyle("cabin-review");
            else if (string.Equals(view.SpaceName, "ENG", StringComparison.OrdinalIgnoreCase))
                renderer.SetInteriorReviewStyle("engineering-review");
        }

        session.StatusText = $"interior-selection:{view.FileStem}";
    }

    private static bool IsLongSight(string spaceName) =>
        spaceName.StartsWith("CORR", StringComparison.OrdinalIgnoreCase)
        || spaceName.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase)
        || spaceName is "ACCESS" or "CROSSING" or "UTILITY_M1" or "FUEL" or "BRIDGE" or "ENG";

    private static void PreparePreset(
        CalypsoSession session,
        CalypsoRenderer renderer,
        string preset,
        string label)
    {
        session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
        session.ShowWalkthroughHud = true;
        renderer.ApplyInteriorPreset(preset);
        session.StatusText = $"interior-selection:{label}";
    }

    private static void PrepareDeckPlan(CalypsoSession session, int deck)
    {
        session.ViewMode = CalypsoViewMode.Plan;
        session.WireMeshMode = CalypsoWireMeshMode.None;
        session.PlanFocusSpaceId = null;
        session.VisualLayers = CalypsoVisualLayers.Dk001Plan;
        // Plan outputs are dedicated measured reference sheets.  The HUD is
        // limited to the small deck caption; the complete compartment map is
        // exported separately under docs/maps and must not obscure this sheet.
        session.ShowWalkthroughHud = true;
        session.SelectedSpaceId = null;
        session.DeckFilter = deck;
        session.StatusText = $"deck-plan:{DeckLabel(deck)}";
    }

    private static void PrepareCabinPlan(CalypsoSession session, int deck, string spaceName)
    {
        var space = session.Spaces.FirstOrDefault(candidate =>
            candidate.Level == deck
            && string.Equals(candidate.Name, spaceName, StringComparison.OrdinalIgnoreCase));
        if (space is null)
            throw new InvalidOperationException($"Cabin drawing review space '{spaceName}' on deck {deck} is missing.");

        session.ViewMode = CalypsoViewMode.Plan;
        session.WireMeshMode = CalypsoWireMeshMode.None;
        session.VisualLayers = CalypsoVisualLayers.Dk001Plan;
        session.ShowWalkthroughHud = true;
        session.SelectedHookId = null;
        session.SelectedSpaceId = space.Id;
        session.PlanFocusSpaceId = space.Id;
        session.DeckFilter = deck;
        session.StatusText = $"cabin-drawing-review:{spaceName}:CAL-INT-DK{(deck == 0 ? "0" : "P1")}-001";
    }

    private static string DeckLabel(int deck) => deck switch
    {
        -1 => "dk-m1",
        0 => "dk0",
        1 => "dk-p1",
        _ => $"dk{deck}",
    };

    private static void BoundsOf(
        IReadOnlyList<Vector3> points,
        out Vector3 min,
        out Vector3 max)
    {
        min = points[0];
        max = points[0];
        for (var i = 1; i < points.Count; i++)
        {
            min = Vector3.Min(min, points[i]);
            max = Vector3.Max(max, points[i]);
        }
    }
}
