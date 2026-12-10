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
        new("14-utility-m1-forward", "UTILITY_M1", -1, Vector3.UnitZ),
        new("utility-m1-aft", "UTILITY_M1", -1, -Vector3.UnitZ),
        new("15-fuel-service", "FUEL", -1, Vector3.UnitZ),
        new("fuel-service-aft", "FUEL", -1, -Vector3.UnitZ),
        new("m1-access-forward", "ACCESS", -1, Vector3.UnitZ),
        new("m1-crossing-aft", "CROSSING", -1, -Vector3.UnitZ),
        new("m1-stairs-port", "STAIRS_P", -1, Vector3.UnitZ),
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
            candidate.Deck == view.Deck
            && string.Equals(candidate.Name, view.SpaceName, StringComparison.OrdinalIgnoreCase));
        if (space?.Points is not { Count: >= 3 } points)
            throw new InvalidOperationException(
                $"Interior selection space '{view.SpaceName}' on deck {view.Deck} is missing.");

        session.ViewMode = CalypsoViewMode.Interior;
        session.WireMeshMode = CalypsoWireMeshMode.None;
        session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
        session.ShowWalkthroughHud = true;
        session.SelectedHookId = null;
        session.SelectedSpaceId = space.Id;
        session.DeckFilter = space.Deck;

        var ring = points.Select(SvgCoords.FromArray).ToArray();
        BoundsOf(ring, out var min, out var max);
        var size = max - min;
        var direction = Vector3.Normalize(view.Direction);
        var center = (min + max) * 0.5f;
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
            // Stand just inside the cabin's fore hatch and look down the
            // 7.2 m clear length; keep the eye a little deeper in the cell so
            // the berth, worktop, and locker read together instead of letting the
            // entry bulkhead dominate the still.
            ? MathF.Min(1.35f, MathF.Max(0.9f, span * 0.19f))
            : MathF.Min(
                MathF.Max(0.45f, span * (isBroadCommonRoom ? 0.30f : 0.20f)),
                MathF.Max(0.45f, span * 0.42f));
        if (MathF.Abs(direction.Y) > 0.5f)
        {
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
            eye -= direction * eyeOffset;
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
            var look = center + direction * lookDistance;
            look.Y = eye.Y;
            renderer.SetInteriorPose(eye, look);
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
        session.VisualLayers = CalypsoVisualLayers.Dk001Plan;
        // Plan outputs are dedicated measured reference sheets.  The HUD is
        // limited to the small deck caption; the complete compartment map is
        // exported separately under docs/maps and must not obscure this sheet.
        session.ShowWalkthroughHud = true;
        session.SelectedSpaceId = null;
        session.DeckFilter = deck;
        session.StatusText = $"deck-plan:{DeckLabel(deck)}";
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
