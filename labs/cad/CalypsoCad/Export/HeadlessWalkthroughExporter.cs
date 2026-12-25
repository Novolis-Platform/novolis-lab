using System.Numerics;
using CalypsoCad.Session;
using CalypsoCad.Viewport;
using Novolis.Cad.Primitives;
using Novolis.Ship.Topology;
using Novolis.Silk;
using Novolis.Silk.Capture;

namespace CalypsoCad.Export;

/// <summary>
/// Headless camera-path walkthrough via Silk native video (exact offscreen FBO → H.264).
/// Keyframe PNGs only — no PNG frame dump.
/// </summary>
internal static class HeadlessWalkthroughExporter
{
    private const float WalkStepMeters = 0.55f;
    // Hold each 0.55 m sample for 0.42 s: a deliberate ~1.3 m/s review pace.
    private const int WalkFramesPerWaypoint = 10;

    private static readonly string[] Deck0WalkSequence =
    [
        "ACCESS",
        "CROSSING",
        "CORR_P",
        "CREW_1",
        "CREW_2",
        "CREW_3",
        "INFIRMARY",
        "GALLEY",
        "CORR_S",
        "CREW_4",
        "CREW_5",
        "ENG",
        "HOLD",
        "CORR_P",
    ];

    public static string? ExportClosingShot(
        CalypsoSession session,
        CalypsoRenderer renderer,
        string generatedRoot,
        int width = SilkCaptureSize.UhdWidth,
        int height = SilkCaptureSize.UhdHeight)
    {
        _ = generatedRoot;
        var exportsDir = ViewportPngExporter.ExportsDirectory(session.GeneratedDirectory);
        Directory.CreateDirectory(exportsDir);
        var path = Path.Combine(exportsDir, "walkthrough-walk-end.png");
        var closingPath = BuildDeck0WalkPath(session.Document);
        var closing = closingPath[^1];
        var byId = session.Document.Entities.ToDictionary(e => e.Id);
        byId.TryGetValue(closing.SpaceId, out var closingSpace);
        session.ViewMode = CalypsoViewMode.Interior;
        session.WireMeshMode = CalypsoWireMeshMode.None;
        // Headless sessions start in the structural review layer. That layer
        // intentionally hides spaces, partitions, and openings; leaving it in
        // place makes a valid walk pose render as an empty/black frame. The
        // closing still is a shirtsleeves view, so select the interior layer
        // explicitly rather than relying on the Explorer's last preset.
        session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
        session.ShowWalkthroughHud = true;
        session.SelectedHookId = null;
        session.CutPlaneOffset = 0f;
        session.CutPlaneUserDriven = false;
        renderer.SetInteriorWalkPose(closing.Eye, closing.Look, closingSpace, cleanPresentation: true);
        session.StatusText = "walkthrough:walk-preview";
        var saved = SilkHeadlessCapture.CaptureSequence(
            width,
            height,
            [(path, () => { })],
            frame => renderer.DrawFrame(frame, 0f));
        return saved.Count == 0 ? null : saved[0];
    }

    public static IReadOnlyList<string> Export(
        CalypsoSession session,
        CalypsoRenderer renderer,
        string generatedRoot,
        int width = SilkCaptureSize.UhdWidth,
        int height = SilkCaptureSize.UhdHeight,
        int fps = 24)
    {
        var exportsDir = ViewportPngExporter.ExportsDirectory(generatedRoot);
        Directory.CreateDirectory(exportsDir);
        var framesDir = Path.Combine(exportsDir, "walkthrough");
        if (Directory.Exists(framesDir))
            Directory.Delete(framesDir, recursive: true);

        var previousSelected = session.SelectedSpaceId;
        var previousView = session.ViewMode;
        var previousWire = session.WireMeshMode;
        var previousDeck = session.DeckFilter;
        var previousLayers = session.VisualLayers;
        var previousWalkthroughHud = session.ShowWalkthroughHud;
        session.ShowWalkthroughHud = true;

        var prepares = new List<Action>();
        const int orbitFrames = 60;
        for (var i = 0; i < orbitFrames; i++)
        {
            var t = i / (float)(orbitFrames - 1);
            var yaw = 0.35f + t * (MathF.PI * 1.85f);
            var pitch = 0.18f + 0.22f * MathF.Sin(t * MathF.PI);
            var dist = 92f - 8f * MathF.Sin(t * MathF.PI);
            var idx = i;
            prepares.Add(() =>
            {
                session.ViewMode = CalypsoViewMode.Orbit;
                session.WireMeshMode = CalypsoWireMeshMode.None;
                session.VisualLayers = CalypsoVisualLayers.FunctionalArrangement;
                session.DeckFilter = null;
                session.CutPlaneLongitudinal = true;
                renderer.SetOrbitPose(new Vector3(0f, 3.8f, 0f), dist, yaw, pitch);
                session.StatusText = $"walkthrough:orbit:{idx + 1}/{orbitFrames}";
            });
        }

        const int detailFrames = 24;
        for (var i = 0; i < detailFrames; i++)
        {
            var t = i / (float)(detailFrames - 1);
            var yaw = MathF.PI * (0.85f + t * 0.35f);
            var dist = 48f - 6f * t;
            var pitch = 0.14f + 0.08f * t;
            var idx = i;
            prepares.Add(() =>
            {
                session.ViewMode = CalypsoViewMode.Orbit;
                session.WireMeshMode = CalypsoWireMeshMode.None;
                session.VisualLayers = CalypsoVisualLayers.FunctionalArrangement;
                renderer.SetOrbitPose(new Vector3(0f, 2.8f, -20f), dist, yaw, pitch);
                session.StatusText = $"walkthrough:ramp:{idx + 1}/{detailFrames}";
            });
        }

        const int cutFrames = 36;
        for (var i = 0; i < cutFrames; i++)
        {
            var t = i / (float)(cutFrames - 1);
            var offset = -8f + t * 16f;
            var yaw = MathF.PI * 0.45f + t * 0.55f;
            var idx = i;
            prepares.Add(() =>
            {
                session.ViewMode = CalypsoViewMode.Orbit;
                session.WireMeshMode = CalypsoWireMeshMode.CutawayPartial;
                session.VisualLayers = CalypsoVisualLayers.FunctionalArrangement;
                session.CutPlaneLongitudinal = true;
                session.CutPlaneUserDriven = true;
                session.CutPlaneOffset = offset;
                renderer.SetOrbitPose(new Vector3(0f, 4f, 0f), 82f, yaw, 0.28f);
                session.StatusText = $"walkthrough:cutaway:{idx + 1}/{cutFrames} off={offset:0.0}";
            });
        }

        // The review walkthrough is deliberately deck-scoped.  The generic open-hatch
        // cover tour is useful for topology acceptance, but it can enter the continuous
        // ENG atrium from D+1/D-1 and interpolate a camera through several metres of
        // vertical volume.  That is not a walkable shirtsleeves path, so keep this camera
        // tour on DK0 and visit the spaces in an intentional operational order.
        var walkPath = BuildDeck0WalkPath(session.Document);
        var byId = session.Document.Entities.ToDictionary(e => e.Id);
        var walkStartIndex = prepares.Count;
        if (walkPath.Count == 0)
        {
            for (var i = 0; i < 12; i++)
            {
                var idx = i;
                prepares.Add(() =>
                {
                    session.WireMeshMode = CalypsoWireMeshMode.None;
                    session.ViewMode = CalypsoViewMode.Interior;
                    session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
                    session.SelectedHookId = null;
                    session.CutPlaneOffset = 0f;
                    session.CutPlaneUserDriven = false;
                    var hold = session.Spaces.FirstOrDefault(s =>
                        string.Equals(s.Name, "HOLD", StringComparison.OrdinalIgnoreCase));
                    if (hold is not null)
                    {
                        session.SelectedSpaceId = hold.Id;
                        session.DeckFilter = hold.Level;
                        renderer.SyncInteriorFromSelection();
                    }

                    session.StatusText = $"walkthrough:hold-fallback:{idx + 1}/12";
                });
            }
        }
        else
        {
            for (var i = 0; i < walkPath.Count; i++)
            {
                var wp = walkPath[i];
                for (var hold = 0; hold < WalkFramesPerWaypoint; hold++)
                {
                    var idx = i;
                    prepares.Add(() =>
                    {
                        session.WireMeshMode = CalypsoWireMeshMode.None;
                        session.ViewMode = CalypsoViewMode.Interior;
                        session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
                        session.SelectedHookId = null;
                        session.CutPlaneOffset = 0f;
                        session.CutPlaneUserDriven = false;
                        byId.TryGetValue(wp.SpaceId, out var space);
                        if (space is not null)
                            session.SelectedSpaceId = space.Id;
                        renderer.SetInteriorWalkPose(wp.Eye, wp.Look, space);
                        session.StatusText =
                            $"walkthrough:walk:{wp.Label}:{idx + 1}/{walkPath.Count}";
                    });
                }
            }
        }

        const int catFrames = 24;
        if (walkPath.Count == 0)
            throw new InvalidOperationException("Walkthrough closing pose is missing.");
        var closingWaypoint = walkPath[^1];
        byId.TryGetValue(closingWaypoint.SpaceId, out var closingSpace);
        for (var i = 0; i < catFrames; i++)
        {
            var idx = i;
            prepares.Add(() =>
            {
                // Hold the last validated deck-0 route pose. Do not teleport into a
                // cargo-bay preset for the closing frames: that view is an inspection
                // pose, not a shirtsleeves continuation of the walk.
                session.VisualLayers = CalypsoVisualLayers.DefaultInterior;
                renderer.SetInteriorWalkPose(
                    closingWaypoint.Eye,
                    closingWaypoint.Look,
                    closingSpace,
                    cleanPresentation: true);
                session.StatusText = $"walkthrough:walk-end:{idx + 1}/{catFrames}";
            });
        }

        var keyIndices = new Dictionary<int, string>
        {
            [0] = "walkthrough-orbit-start.png",
            [orbitFrames / 2] = "walkthrough-orbit-mid.png",
            [orbitFrames + detailFrames / 2] = "walkthrough-ramp.png",
            [orbitFrames + detailFrames + cutFrames / 2] = "walkthrough-cutaway.png",
            [Math.Min(walkStartIndex + WalkFramesPerWaypoint * 8, prepares.Count - 1)] =
                "walkthrough-walk-start.png",
            [prepares.Count - 1] = "walkthrough-walk-end.png",
        };

        var mp4 = Path.Combine(exportsDir, "walkthrough.mp4");
        var outputs = new List<string>();
        try
        {
            Console.WriteLine(
                $"Walkthrough (Silk native video): {prepares.Count} frames @ {width}x{height} → {mp4}");
            var result = SilkHeadlessCapture.CaptureVideo(
                new VideoEncodeOptions
                {
                    OutputPath = mp4,
                    Width = width,
                    Height = height,
                    Fps = fps,
                    Crf = 18,
                    Preset = "medium",
                },
                prepares,
                frame => renderer.DrawFrame(frame, 0f),
                onFrame: (pixels, w, h, index) =>
                {
                    if (keyIndices.TryGetValue(index, out var name))
                    {
                        var path = Path.Combine(exportsDir, name);
                        File.WriteAllBytes(path, RgbaPng.Encode(pixels, w, h));
                        outputs.Add(path);
                    }

                    return true;
                },
                warmFramesPerStep: 0);

            outputs.Insert(0, result.OutputPath);
            Console.WriteLine(
                $"Wrote walkthrough MP4: {result.OutputPath} ({result.FrameCount} frames, exact {result.Width}x{result.Height})");
            return outputs;
        }
        finally
        {
            session.SelectedSpaceId = previousSelected;
            session.ViewMode = previousView;
            session.WireMeshMode = previousWire;
            session.DeckFilter = previousDeck;
            session.VisualLayers = previousLayers;
            session.ShowWalkthroughHud = previousWalkthroughHud;
            session.CutPlaneOffset = 0f;
            session.CutPlaneUserDriven = false;
            renderer.SyncInteriorFromSelection();
        }
    }

    private static List<ShipWalkWaypoint> BuildDeck0WalkPath(CadDocument document)
    {
        var byId = document.Entities.ToDictionary(e => e.Id);
        var openings = document.Entities
            .Where(e => e.Kind == "opening")
            .ToDictionary(e => e.Id);
        var spaces = document.Entities
            .Where(e => e.Kind == "space" && e.Level == 0 && e.Name is not null)
            .GroupBy(e => e.Name!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var edges = ShipWalk.BuildOpenEdges(document)
            .Where(edge =>
                openings.TryGetValue(edge.OpeningId, out var opening)
                && opening.Level == 0
                && byId.TryGetValue(edge.FromSpaceId, out var from)
                && byId.TryGetValue(edge.ToSpaceId, out var to)
                && from.Level == 0
                && to.Level == 0)
            .ToList();

        var adjacency = edges
            .GroupBy(edge => edge.FromSpaceId)
            .ToDictionary(group => group.Key, group => group.ToList());

        List<ShipWalkWaypoint> path = [];
        var current = GetDeck0Space("BRIDGE");
        foreach (var targetName in Deck0WalkSequence)
        {
            var target = GetDeck0Space(targetName);
            if (current.Id == target.Id)
                continue;

            if (!TryFindScopedPath(current.Id, target.Id, adjacency, out var spacePath, out var usedEdges))
            {
                throw new InvalidOperationException(
                    $"Deck 0 walkthrough cannot reach {targetName} from {current.Name} through open DK0 hatches.");
            }

            var segment = ShipWalk.BuildStandingPath(
                document,
                spacePath,
                usedEdges,
                eyeHeight: ShipWalk.DefaultEyeHeight,
                stepMeters: WalkStepMeters);
            if (segment.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Deck 0 walkthrough produced no standing path for {current.Name} → {targetName}.");
            }

            if (path.Count == 0)
                path.AddRange(segment);
            else
                path.AddRange(segment.Skip(1));
            current = target;
        }

        if (path.Count == 0)
            throw new InvalidOperationException("Deck 0 walkthrough produced no waypoints.");

        if (path.Any(waypoint =>
                !byId.TryGetValue(waypoint.SpaceId, out var space) || space.Level != 0))
        {
            throw new InvalidOperationException("Deck 0 walkthrough contains a non-DK0 waypoint.");
        }

        return path;

        CadEntity GetDeck0Space(string name) => spaces.TryGetValue(name, out var space)
            ? space
            : throw new InvalidOperationException($"Deck 0 walkthrough space '{name}' is missing.");
    }

    private static bool TryFindScopedPath(
        Guid start,
        Guid goal,
        IReadOnlyDictionary<Guid, List<ShipWalkEdge>> adjacency,
        out List<Guid> spacePath,
        out List<ShipWalkEdge> usedEdges)
    {
        spacePath = [];
        usedEdges = [];
        var previous = new Dictionary<Guid, (Guid Previous, ShipWalkEdge Edge)>();
        var queue = new Queue<Guid>();
        var seen = new HashSet<Guid> { start };
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == goal)
                break;
            if (!adjacency.TryGetValue(current, out var outgoing))
                continue;

            foreach (var edge in outgoing)
            {
                if (!seen.Add(edge.ToSpaceId))
                    continue;
                previous[edge.ToSpaceId] = (current, edge);
                queue.Enqueue(edge.ToSpaceId);
            }
        }

        if (start != goal && !previous.ContainsKey(goal))
            return false;

        var spaces = new List<Guid> { goal };
        var edges = new List<ShipWalkEdge>();
        var cursor = goal;
        while (cursor != start)
        {
            var step = previous[cursor];
            edges.Add(step.Edge);
            spaces.Add(step.Previous);
            cursor = step.Previous;
        }

        spaces.Reverse();
        edges.Reverse();
        spacePath = spaces;
        usedEdges = edges;
        return true;
    }
}
