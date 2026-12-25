using System.Numerics;
using CalypsoCad.Export;
using CalypsoCad.Session;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;
using Novolis.Ship.Primitives;
using Novolis.Silk;

namespace CalypsoCad.Viewport;

/// <summary>
/// Small, deterministic CPU HUD for the review walkthrough. It is deliberately
/// derived from the emitted deck spaces rather than a second hand-authored map.
/// World +Z is bow and +X is starboard, so the plan is drawn bow-up with port left.
/// </summary>
internal static class CalypsoWalkthroughHud
{
    private const int CanvasWidth = 960;
    private const int CanvasHeight = 540;
    private static Rgba32[] _pixels = [];

    private readonly record struct MapTransform(
        float MinX,
        float MaxX,
        float MinZ,
        float MaxZ,
        float Left,
        float Top,
        float Scale)
    {
        public Vector2 Point(float x, float z) =>
            new(Left + (x - MinX) * Scale, Top + (MaxZ - z) * Scale);
    }

    public static void Draw(SilkFrame frame, CalypsoSession session, Vector3 eye, Vector3 target)
    {
        if (_pixels.Length != CanvasWidth * CanvasHeight)
            _pixels = new Rgba32[CanvasWidth * CanvasHeight];
        Array.Clear(_pixels);

        var emittedSpaces = session.Document.Entities
            .Where(e => e.Kind == "space" && e.Points is { Count: >= 3 })
            .ToList();
        var currentDeck = ResolveLiveDeck(session, emittedSpaces, eye);

        if (session.ViewMode == CalypsoViewMode.Plan)
        {
            // Plan sheets are a dedicated reference artifact.  Keep the
            // compact live minimap for walkthrough/interior frames, but do not
            // place the full compartment reference over the measured plan.
            // The complete labeled map lives in docs/maps beside the JSON
            // footprint source; this is only a small sheet caption.
            DrawPlanSheetLabel(
                emittedSpaces,
                session.DeckFilter ?? currentDeck,
                session.PlanFocusSpaceId,
                session.SelectedSpace?.Name);
        }
        else
        {
            DrawMinimap(session, eye, target, emittedSpaces, currentDeck);
        }

        frame.BlitOverlay(_pixels, CanvasWidth, CanvasHeight);
    }

    private static void DrawPlanSheetLabel(
        IReadOnlyList<CadEntity> allSpaces,
        int currentDeck,
        Guid? focusSpaceId,
        string? selectedSpaceName)
    {
        const int panelX = 14;
        const int panelY = 12;
        var focusedCabin = focusSpaceId is not null
                           && (selectedSpaceName?.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) == true
                               || selectedSpaceName?.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) == true);
        var panelW = focusedCabin ? 376 : 288;
        var panelH = focusedCabin ? 90 : 50;

        FillRect(panelX, panelY, panelW, panelH, new Rgba32(6, 12, 18, 220));
        DrawRect(panelX, panelY, panelW, panelH, new Rgba32(148, 190, 208, 230), 1);
        DrawText($"DECK PLAN / {DeckLabel(currentDeck)}", panelX + 10, panelY + 7, 2,
            new Rgba32(222, 236, 242));

        var scoped = SpacesForDeck(allSpaces, currentDeck);
        DrawText($"{scoped.Count} SPACES + ENG/HOLD V", panelX + 10, panelY + 27, 1,
            new Rgba32(255, 222, 120));
        DrawText("STERN <-  BOW ->", panelX + 10, panelY + 38, 1,
            new Rgba32(184, 208, 216));
        if (focusedCabin)
        {
            var drawing = currentDeck == 0 ? "CAL-INT-DK0-001" : "CAL-INT-DKP1-001";
            DrawText($"DRAWING / {drawing}", panelX + 10, panelY + 50, 1,
                new Rgba32(138, 194, 208));
            DrawText("C0n / O.A. 2.00 / CLR 1.92 x 7.20", panelX + 10, panelY + 61, 1,
                new Rgba32(255, 222, 120));
            DrawText("FORE HATCH +Z / 5 MODULES", panelX + 10, panelY + 72, 1,
                new Rgba32(184, 208, 216));
            DrawText("C1 PORT / C5 STBD", panelX + 10, panelY + 83, 1,
                new Rgba32(184, 208, 216));
        }
    }

    private static void DrawMinimap(
        CalypsoSession session,
        Vector3 eye,
        Vector3 target,
        IReadOnlyList<CadEntity> allSpaces,
        int currentDeck)
    {
        const int panelW = 300;
        const int panelH = 226;
        const int panelX = CanvasWidth - panelW - 18;
        const int panelY = 8;

        FillRect(panelX, panelY, panelW, panelH, new Rgba32(6, 12, 18, 224));
        DrawRect(panelX, panelY, panelW, panelH, new Rgba32(148, 190, 208, 230), 2);
        DrawText("MINIMAP / POSITION", panelX + 14, panelY + 10, 2, new Rgba32(222, 236, 242));

        var current = session.SelectedSpace?.Name ?? "VIEW";
        var currentLabel = DisplaySpaceLabel(current);
        DrawText($"{DeckLabel(currentDeck)} / {currentLabel}", panelX + 14, panelY + 29, 1,
            new Rgba32(138, 194, 208));
        DrawText($"CURRENT / {currentLabel}", panelX + 14, panelY + 41, 1,
            new Rgba32(255, 188, 118));
        // X is the authoritative athwartships coordinate: −X is port and +X
        // is starboard.  Keep the sign in the HUD so the marker cannot be
        // mistaken for a mirrored plan when the camera is close to a wall.
        var markerWorld = session.ViewMode == CalypsoViewMode.Interior ? eye : target;
        DrawText($"LIVE / {SideLabel(markerWorld.X)}", panelX + 14, panelY + 53, 1,
            new Rgba32(132, 164, 176));
        if (IsCabin(current))
        {
            // Perspective is a poor scale witness in a narrow, long cabin.
            // Keep the normal minimap intact, but put the lock dimensions next
            // to the current-room label so a still cannot be read as a smaller
            // room simply because its side walls fill the lens.
            DrawText("1.92W x 7.20L", panelX + 14, panelY + 65, 1,
                new Rgba32(255, 222, 120));
            DrawText("H 3.20M", panelX + 14, panelY + 73, 1,
                new Rgba32(255, 222, 120));
        }

        var spaces = SpacesForDeck(allSpaces, currentDeck);
        var transform = BuildTransform(spaces, panelX + 18, panelY + 72, panelW - 36, 120);
        var mapLeft = (int)transform.Left;
        var mapTop = (int)transform.Top;
        var mapRight = (int)(transform.Left + (transform.MaxX - transform.MinX) * transform.Scale);
        var mapBottom = (int)(transform.Top + (transform.MaxZ - transform.MinZ) * transform.Scale);
        FillRect(mapLeft - 3, mapTop - 3, mapRight - mapLeft + 6, mapBottom - mapTop + 6,
            new Rgba32(12, 30, 38, 110));
        DrawRect(mapLeft - 3, mapTop - 3, mapRight - mapLeft + 6, mapBottom - mapTop + 6,
            new Rgba32(76, 122, 136, 170), 1);

        // The minimap carries compact named section labels and the live pose.
        // The full compartment reference is deliberately kept outside the HUD.
        DrawNamedSections(spaces, transform, currentDeck, session.SelectedSpaceId);
        DrawLine((mapLeft + mapRight) / 2, mapTop + 3, (mapLeft + mapRight) / 2, mapBottom - 3,
            new Rgba32(78, 122, 136, 150), 1);
        DrawLine(mapLeft + 3, (mapTop + mapBottom) / 2, mapRight - 3, (mapTop + mapBottom) / 2,
            new Rgba32(78, 122, 136, 95), 1);
        DrawText("FWD / BOW", (mapLeft + mapRight) / 2 - 31, mapTop - 15, 1,
            new Rgba32(230, 196, 108));
        DrawText("AFT / STERN", (mapLeft + mapRight) / 2 - 38, mapBottom + 6, 1,
            new Rgba32(180, 194, 204));
        DrawText("PORT", panelX + 18, mapBottom + 6, 1, new Rgba32(188, 204, 214));
        DrawText("STBD", panelX + panelW - 42, mapBottom + 6, 1, new Rgba32(188, 204, 214));

        var marker = transform.Point(markerWorld.X, markerWorld.Z);
        marker.X = Math.Clamp(marker.X, mapLeft + 4, mapRight - 4);
        marker.Y = Math.Clamp(marker.Y, mapTop + 4, mapBottom - 4);

        var viewVector = target - eye;
        var heading = new Vector2(viewVector.X, viewVector.Z);
        var verticalDominant = MathF.Abs(viewVector.Y) > MathF.Max(0.75f, heading.Length() * 1.15f);
        if (verticalDominant)
        {
            // The minimap is a plan view, so a straight inter-deck look has no
            // honest horizontal arrow.  Mark it explicitly instead of making
            // vertical engineering inspection look like a false bow heading.
            DrawCircle(marker, 10, new Rgba32(255, 102, 76, 220), filled: false);
            DrawText(viewVector.Y > 0f ? "VERT +Y" : "VERT -Y", panelX + 112, panelY + panelH - 22,
                1, new Rgba32(255, 188, 118));
        }
        else
        {
            if (heading.LengthSquared() < 0.01f)
                heading = Vector2.UnitY;
            else
                heading = Vector2.Normalize(heading);
            var headingScreen = new Vector2(heading.X, -heading.Y);
            var tip = marker + headingScreen * 24f;
            tip.X = Math.Clamp(tip.X, mapLeft + 5, mapRight - 5);
            tip.Y = Math.Clamp(tip.Y, mapTop + 5, mapBottom - 5);
            DrawArrow(marker, tip, new Rgba32(255, 102, 76, 255), 2);
        }
        DrawCircle(marker, 4, new Rgba32(246, 240, 210, 255), filled: true);
        DrawCircle(marker, 6, new Rgba32(255, 119, 86, 255), filled: false);

        var markerLabel = session.ViewMode == CalypsoViewMode.Interior ? "YOU" : "VIEW";
        const int statusY = panelY + panelH - 22;
        DrawText(markerLabel, panelX + 14, statusY, 1, new Rgba32(255, 188, 118));
        DrawLine(panelX + 57, statusY + 5, panelX + 82, statusY + 5,
            new Rgba32(255, 102, 76, 255), 2);
        DrawText("HEADING", panelX + 88, statusY, 1, new Rgba32(210, 220, 224));
    }

    private static void DrawNamedSections(
        IReadOnlyList<CadEntity> spaces,
        MapTransform transform,
        int currentDeck,
        Guid? selectedSpaceId)
    {
        foreach (var space in spaces)
        {
            if (space.Points is not { Count: >= 3 } points)
                continue;

            var polygon = points
                .Select(p => SvgCoords.FromArray(p))
                .Select(p => transform.Point(p.X, p.Z))
                .ToArray();
            var selected = space.Id == selectedSpaceId;
            FillPolygon(polygon, selected ? new Rgba32(236, 178, 62, 220) : SpaceColor(space.Name));
            DrawPolygon(polygon,
                selected ? new Rgba32(255, 227, 126, 255) : new Rgba32(88, 136, 150, 220),
                selected ? 2 : 1);

            if (!IsMajorMapLabel(space.Name))
                continue;

            var label = CompactLabel(space.Name, currentDeck != 0 && IsVerticalVolume(space.Name));
            if (label.Length == 0)
                continue;

            var center = points
                .Select(SvgCoords.FromArray)
                .Aggregate(Vector3.Zero, (sum, point) => sum + point) / points.Count;
            var labelPoint = transform.Point(center.X, center.Z);
            var labelWidth = TextWidth(label, 1);
            var x = (int)MathF.Round(labelPoint.X - labelWidth * 0.5f);
            var y = (int)MathF.Round(labelPoint.Y - 4f);
            DrawText(label, x, y, 1, new Rgba32(226, 240, 242));
        }
    }

    private static void DrawDeckMap(
        IReadOnlyList<CadEntity> allSpaces,
        int currentDeck,
        Guid? selectedSpaceId)
    {
        const int panelW = 520;
        const int panelH = 286;
        const int panelX = CanvasWidth - panelW - 18;
        const int panelY = 246;

        FillRect(panelX, panelY, panelW, panelH, new Rgba32(6, 12, 18, 224));
        DrawRect(panelX, panelY, panelW, panelH, new Rgba32(148, 190, 208, 230), 2);
        DrawText("DECK MAP / COMPARTMENTS", panelX + 14, panelY + 10, 2,
            new Rgba32(222, 236, 242));
        DrawText($"{allSpaces.Count} EMITTED / 3 DECKS", panelX + 14, panelY + 29, 1,
            new Rgba32(132, 164, 176));

        const int thumbY = panelY + 34;
        DrawDeckThumbnail(allSpaces, -1, panelX + 14, thumbY, 158, 70, currentDeck, selectedSpaceId);
        DrawDeckThumbnail(allSpaces, 0, panelX + 180, thumbY, 158, 70, currentDeck, selectedSpaceId);
        DrawDeckThumbnail(allSpaces, 1, panelX + 346, thumbY, 158, 70, currentDeck, selectedSpaceId);

        DrawCompartmentIndex(allSpaces, panelX + 14, panelY + 106, currentDeck, selectedSpaceId);
        DrawMapKey(panelX + 286, panelY + 106);
    }

    private static void DrawMapKey(int x, int y)
    {
        DrawText("MAP KEY", x, y, 1, new Rgba32(210, 226, 232));
        DrawText("BOW +Z", x, y + 16, 1, new Rgba32(184, 208, 216));
        DrawText("PORT -X", x, y + 28, 1, new Rgba32(184, 208, 216));
        DrawText("STBD +X", x, y + 40, 1, new Rgba32(184, 208, 216));
        DrawText("V FULL HEIGHT", x, y + 52, 1, new Rgba32(184, 208, 216));
        DrawText("C40 1D/5A/3H", x, y + 64, 1, new Rgba32(184, 208, 216));
        DrawText("C = CREW / P = PAX", x, y + 82, 1, new Rgba32(132, 164, 176));
    }

    private static MapTransform BuildTransform(
        IReadOnlyList<CadEntity> spaces,
        int x,
        int y,
        int width,
        int height)
    {
        var points = spaces
            .SelectMany(s => s.Points ?? [])
            .Where(p => p.Length >= 3)
            .Select(SvgCoords.FromArray)
            .ToList();
        if (points.Count == 0)
            points = [new Vector3(-9f, 0f, -30f), new Vector3(9f, 0f, 30f)];

        var minX = points.Min(p => p.X) - 0.8f;
        var maxX = points.Max(p => p.X) + 0.8f;
        var minZ = points.Min(p => p.Z) - 0.8f;
        var maxZ = points.Max(p => p.Z) + 0.8f;
        var spanX = MathF.Max(1f, maxX - minX);
        var spanZ = MathF.Max(1f, maxZ - minZ);
        var scale = MathF.Min((width - 8f) / spanX, (height - 8f) / spanZ);
        var usedW = spanX * scale;
        var usedH = spanZ * scale;
        return new MapTransform(
            minX,
            maxX,
            minZ,
            maxZ,
            x + (width - usedW) * 0.5f,
            y + (height - usedH) * 0.5f,
            scale);
    }

    private static List<CadEntity> SpacesForDeck(IReadOnlyList<CadEntity> allSpaces, int deck)
    {
        var spaces = allSpaces
            .Where(e => e.Level == deck)
            .ToList();

        // ENG and HOLD are deck-independent vertical volumes. They are emitted once
        // as boundary volumes, but must appear in every deck thumbnail they occupy.
        if (deck != 0)
        {
            foreach (var volume in allSpaces.Where(e => e.Level == 0 && IsVerticalVolume(e.Name)))
            {
                if (!spaces.Any(e => string.Equals(e.Name, volume.Name, StringComparison.OrdinalIgnoreCase)))
                    spaces.Add(volume);
            }
        }

        return spaces
            .OrderBy(e => string.Equals(e.Name, "HOLD", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static int ResolveLiveDeck(
        CalypsoSession session,
        IReadOnlyList<CadEntity> allSpaces,
        Vector3 eye)
    {
        var selected = session.SelectedSpace;
        if (session.ViewMode != CalypsoViewMode.Interior
            || selected is null
            || !IsVerticalVolume(selected.Name))
            return session.DeckFilter ?? selected?.Level ?? 0;

        // ENG and HOLD are emitted once as continuous pressure volumes. Their
        // entity deck is an ownership anchor, not the deck occupied by the
        // live camera. Compare the camera's standing elevation with the
        // ordinary deck floors emitted in the same document.
        var candidates = allSpaces
            .Where(space => !IsVerticalVolume(space.Name)
                            && space.Points is { Count: >= 3 })
            .GroupBy(space => space.Level)
            .Select(group =>
            {
                var floor = group
                    .SelectMany(space => space.Points ?? [])
                    .Where(point => point.Length >= 3)
                    .Select(point => SvgCoords.FromArray(point).Y)
                    .DefaultIfEmpty(float.NaN)
                    .Min();
                return (Deck: group.Key, StandingY: floor + 1.55f);
            })
            .Where(candidate => float.IsFinite(candidate.StandingY))
            .OrderBy(candidate => MathF.Abs(candidate.StandingY - eye.Y))
            .FirstOrDefault();

        return candidates == default ? selected.Level : candidates.Deck;
    }

    private static string SideLabel(float x) => x switch
    {
        < -0.45f => "PORT -X",
        > 0.45f => "STBD +X",
        _ => "CL",
    };

    private static bool IsVerticalVolume(string? name) =>
        name is "ENG" or "HOLD";

    private static string DeckLabel(int deck) => deck switch
    {
        -1 => "DK-1",
        0 => "DK0",
        1 => "DK+1",
        _ => $"DK{deck}",
    };

    private static void DrawDeckThumbnail(
        IReadOnlyList<CadEntity> allSpaces,
        int deck,
        int x,
        int y,
        int width,
        int height,
        int currentDeck,
        Guid? selectedSpaceId)
    {
        var active = deck == currentDeck;
        DrawText(DeckLabel(deck), x, y, 1, active ? new Rgba32(255, 222, 120) : new Rgba32(166, 194, 204));
        var spaces = SpacesForDeck(allSpaces, deck);
        var transform = BuildTransform(spaces, x + 12, y + 13, width - 24, height - 16);
        var left = (int)transform.Left;
        var top = (int)transform.Top;
        var right = (int)(transform.Left + (transform.MaxX - transform.MinX) * transform.Scale);
        var bottom = (int)(transform.Top + (transform.MaxZ - transform.MinZ) * transform.Scale);
        FillRect(left - 2, top - 2, right - left + 4, bottom - top + 4, new Rgba32(12, 30, 38, 100));
        DrawRect(left - 2, top - 2, right - left + 4, bottom - top + 4,
            active ? new Rgba32(214, 174, 72, 230) : new Rgba32(76, 122, 136, 180), 1);

        foreach (var space in spaces)
        {
            if (space.Points is not { Count: >= 3 } points)
                continue;
            var polygon = points
                .Select(p => SvgCoords.FromArray(p))
                .Select(p => transform.Point(p.X, p.Z))
                .ToArray();
            var selected = active && space.Id == selectedSpaceId;
            FillPolygon(polygon, selected ? new Rgba32(236, 178, 62, 210) : SpaceColor(space.Name));
            DrawPolygon(polygon, selected ? new Rgba32(255, 227, 126, 255) : new Rgba32(88, 136, 150, 220),
                selected ? 2 : 1);
        }
    }

    private static void DrawCompartmentIndex(
        IReadOnlyList<CadEntity> allSpaces,
        int x,
        int y,
        int currentDeck,
        Guid? selectedSpaceId)
    {
        DrawText("COMPARTMENTS", x, y, 1, new Rgba32(210, 226, 232));
        var decks = new[] { -1, 0, 1 };
        const int columnWidth = 74;
        const int rowStep = 7;
        for (var column = 0; column < decks.Length; column++)
        {
            var deck = decks[column];
            var columnX = x + column * columnWidth;
            var active = deck == currentDeck;
            DrawText(DeckLabel(deck), columnX, y + 12, 1,
                active ? new Rgba32(255, 222, 120) : new Rgba32(150, 182, 194));

            var labels = SpacesForDeck(allSpaces, deck)
                .Select(space => CompactLabel(space.Name, deck != 0 && IsVerticalVolume(space.Name)))
                .Where(label => label.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (var row = 0; row < labels.Count; row++)
            {
                var label = labels[row];
                var selected = SpacesForDeck(allSpaces, deck).Any(space =>
                    space.Id == selectedSpaceId && string.Equals(CompactLabel(space.Name, deck != 0 && IsVerticalVolume(space.Name)), label,
                        StringComparison.OrdinalIgnoreCase));
                DrawText(label, columnX, y + 22 + row * rowStep, 1,
                    selected ? new Rgba32(255, 244, 190) : new Rgba32(184, 208, 216));
            }
        }

        DrawText("V FULL HEIGHT", x, y + 22 + 20 * rowStep, 1, new Rgba32(132, 164, 176));
    }

    private static string CompactLabel(string? name, bool vertical)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";
        var label = name.ToUpperInvariant() switch
        {
            "AIRLOCK_A_PORT" => "A-AIR P",
            "AIRLOCK_A_STBD" => "A-AIR S",
            "AIRLOCK_B_PORT" => "B-AIR P",
            "AIRLOCK_B_STBD" => "B-AIR S",
            "UTILITY_M1" => "UTIL",
            "STORE_P1" => "STORE",
            "STAIRS_P" => "STAIR",
            "ELEV_S" => "ELEV",
            "CROSSING" => "XING",
            "CORR_P" => "COR P",
            "CORR_S" => "COR S",
            "INFIRMARY" => "MED",
            "GALLEY" => "GAL",
            "BRIDGE" => "BRG",
            "LOUNGE" => "LOUNGE",
            "ACCESS" => "ACCESS",
            "FUEL" => "FUEL",
            "ENG" => "ENG",
            "HOLD" => "HOLD",
            _ when name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) => "C" + name[5..],
            _ when name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) => "P" + name[4..],
            _ => name.ToUpperInvariant(),
        };
        if (vertical)
            label += " V";
        return label.Length <= 8 ? label : label[..8];
    }

    private static Rgba32 SpaceColor(string? name)
    {
        if (name is null)
            return new Rgba32(78, 112, 124, 125);
        if (name.Equals("HOLD", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(170, 120, 52, 145);
        if (name.Equals("ENG", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(172, 84, 56, 150);
        if (name.StartsWith("AIRLOCK", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(196, 150, 68, 155);
        if (name.Equals("FUEL", StringComparison.OrdinalIgnoreCase)
            || name.Equals("UTILITY_M1", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(138, 96, 156, 150);
        if (name.StartsWith("CORR", StringComparison.OrdinalIgnoreCase)
            || name is "ACCESS" or "CROSSING")
            return new Rgba32(54, 144, 168, 170);
        if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(108, 128, 176, 155);
        if (name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(112, 146, 190, 155);
        if (name.Equals("BRIDGE", StringComparison.OrdinalIgnoreCase))
            return new Rgba32(196, 150, 68, 165);
        return new Rgba32(82, 112, 126, 145);
    }

    private static string ShortLabel(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "VIEW";
        if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase))
            return "C" + name[5..];
        if (name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase))
            return "P" + name[4..];
        return name.ToUpperInvariant() switch
        {
            "BRIDGE" => "BRG",
            "CROSSING" => "XING",
            "CORR_P" => "P CORR",
            "CORR_S" => "S CORR",
            "INFIRMARY" => "MED",
            "GALLEY" => "GAL",
            "UTILITY_M1" => "UTIL",
            _ => name.ToUpperInvariant(),
        };
    }

    private static string DisplaySpaceLabel(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "VIEW";

        var label = name.ToUpperInvariant() switch
        {
            "AIRLOCK_A_PORT" => "AIRLOCK A PORT",
            "AIRLOCK_A_STBD" => "AIRLOCK A STBD",
            "AIRLOCK_B_PORT" => "AIRLOCK B PORT",
            "AIRLOCK_B_STBD" => "AIRLOCK B STBD",
            "UTILITY_M1" => "UTILITY M1",
            "STORE_P1" => "STORE P1",
            "STAIRS_P" => "PORT STAIRS",
            "ELEV_S" => "STBD ELEVATOR",
            "CROSSING" => "CROSSING",
            "CORR_P" => "PORT CORRIDOR",
            "CORR_S" => "STBD CORRIDOR",
            "INFIRMARY" => "INFIRMARY",
            "GALLEY" => "GALLEY",
            "BRIDGE" => "BRIDGE",
            "LOUNGE" => "LOUNGE",
            "ACCESS" => "ACCESS",
            "FUEL" => "FUEL",
            "ENG" => "ENGINEERING",
            "HOLD" => "CARGO HOLD",
            _ when name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) => "CREW " + name[5..],
            _ when name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) => "PAX " + name[4..],
            _ => name.ToUpperInvariant().Replace('_', ' '),
        };

        return label.Length <= 28 ? label : label[..28];
    }

    private static bool IsCabin(string? name) =>
        name?.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) == true
        || name?.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsMajorMapLabel(string? name) =>
        name is "BRIDGE" or "ENG" or "HOLD"
        || name?.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) == true
        || name?.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) == true;

    private static string MapLabel(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";
        if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase))
            return "C" + name[5..];
        if (name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase))
            return "P" + name[4..];
        return name.ToUpperInvariant() switch
        {
            "BRIDGE" => "BRG",
            "ENG" => "ENG",
            "HOLD" => "HOLD",
            _ => "",
        };
    }

    private static void DrawArrow(Vector2 from, Vector2 to, Rgba32 color, int thickness)
    {
        DrawLine((int)from.X, (int)from.Y, (int)to.X, (int)to.Y, color, thickness);
        var d = Vector2.Normalize(from - to);
        var left = to + Rotate(d, 0.55f) * 8f;
        var right = to + Rotate(d, -0.55f) * 8f;
        DrawLine((int)to.X, (int)to.Y, (int)left.X, (int)left.Y, color, thickness);
        DrawLine((int)to.X, (int)to.Y, (int)right.X, (int)right.Y, color, thickness);
    }

    private static Vector2 Rotate(Vector2 v, float radians) =>
        new(v.X * MathF.Cos(radians) - v.Y * MathF.Sin(radians),
            v.X * MathF.Sin(radians) + v.Y * MathF.Cos(radians));

    private static int TextWidth(string text, int scale) => Math.Max(0, text.Length * 6 * scale - scale);

    private static void DrawText(string text, int x, int y, int scale, Rgba32 color)
    {
        var cursor = x;
        foreach (var c in text.ToUpperInvariant())
        {
            var glyph = Glyph(c);
            for (var row = 0; row < glyph.Length; row++)
            {
                for (var col = 0; col < glyph[row].Length; col++)
                {
                    if (glyph[row][col] == '1')
                        FillRect(cursor + col * scale, y + row * scale, scale, scale, color);
                }
            }

            cursor += 6 * scale;
        }
    }

    private static string[] Glyph(char c) => c switch
    {
        'A' => ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
        'B' => ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
        'C' => ["01111", "10000", "10000", "10000", "10000", "10000", "01111"],
        'D' => ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
        'E' => ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
        'F' => ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
        'G' => ["01111", "10000", "10000", "10111", "10001", "10001", "01111"],
        'H' => ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
        'I' => ["11111", "00100", "00100", "00100", "00100", "00100", "11111"],
        'J' => ["00111", "00010", "00010", "00010", "10010", "10010", "01100"],
        'K' => ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
        'L' => ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
        'M' => ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
        'N' => ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
        'O' => ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
        'P' => ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
        'Q' => ["01110", "10001", "10001", "10001", "10101", "10010", "01101"],
        'R' => ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
        'S' => ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
        'T' => ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
        'U' => ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
        'V' => ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
        'W' => ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
        'X' => ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
        'Y' => ["10001", "10001", "01010", "00100", "00100", "00100", "00100"],
        'Z' => ["11111", "00001", "00010", "00100", "01000", "10000", "11111"],
        '0' => ["01110", "10001", "10011", "10101", "11001", "10001", "01110"],
        '1' => ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
        '2' => ["01110", "10001", "00001", "00010", "00100", "01000", "11111"],
        '3' => ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
        '4' => ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
        '5' => ["11111", "10000", "10000", "11110", "00001", "00001", "11110"],
        '6' => ["01110", "10000", "10000", "11110", "10001", "10001", "01110"],
        '7' => ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
        '8' => ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
        '9' => ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
        '/' => ["00001", "00010", "00010", "00100", "01000", "01000", "10000"],
        '-' => ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
        '+' => ["00000", "00100", "00100", "11111", "00100", "00100", "00000"],
        '=' => ["00000", "11111", "00000", "00000", "11111", "00000", "00000"],
        _ => ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
    };

    private static void FillRect(int x, int y, int width, int height, Rgba32 color)
    {
        var x0 = Math.Clamp(x, 0, CanvasWidth);
        var y0 = Math.Clamp(y, 0, CanvasHeight);
        var x1 = Math.Clamp(x + width, 0, CanvasWidth);
        var y1 = Math.Clamp(y + height, 0, CanvasHeight);
        for (var yy = y0; yy < y1; yy++)
        {
            var row = yy * CanvasWidth;
            for (var xx = x0; xx < x1; xx++)
                _pixels[row + xx] = color;
        }
    }

    private static void DrawRect(int x, int y, int width, int height, Rgba32 color, int thickness)
    {
        FillRect(x, y, width, thickness, color);
        FillRect(x, y + height - thickness, width, thickness, color);
        FillRect(x, y, thickness, height, color);
        FillRect(x + width - thickness, y, thickness, height, color);
    }

    private static void DrawPolygon(IReadOnlyList<Vector2> points, Rgba32 color, int thickness)
    {
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            DrawLine((int)a.X, (int)a.Y, (int)b.X, (int)b.Y, color, thickness);
        }
    }

    private static void FillPolygon(IReadOnlyList<Vector2> points, Rgba32 color)
    {
        if (points.Count < 3)
            return;
        var yMin = Math.Max(0, (int)MathF.Floor(points.Min(p => p.Y)));
        var yMax = Math.Min(CanvasHeight - 1, (int)MathF.Ceiling(points.Max(p => p.Y)));
        for (var y = yMin; y <= yMax; y++)
        {
            var intersections = new List<float>();
            for (var i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y))
                    intersections.Add(a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y));
            }

            intersections.Sort();
            for (var i = 0; i + 1 < intersections.Count; i += 2)
            {
                var x0 = Math.Max(0, (int)MathF.Ceiling(intersections[i]));
                var x1 = Math.Min(CanvasWidth - 1, (int)MathF.Floor(intersections[i + 1]));
                if (x1 >= x0)
                    FillRect(x0, y, x1 - x0 + 1, 1, color);
            }
        }
    }

    private static void DrawCircle(Vector2 center, int radius, Rgba32 color, bool filled)
    {
        if (filled)
        {
            for (var y = -radius; y <= radius; y++)
            {
                var half = (int)MathF.Sqrt(Math.Max(0, radius * radius - y * y));
                FillRect((int)center.X - half, (int)center.Y + y, half * 2 + 1, 1, color);
            }
            return;
        }

        const int steps = 32;
        for (var i = 0; i < steps; i++)
        {
            var a = i * MathF.Tau / steps;
            var b = (i + 1) * MathF.Tau / steps;
            DrawLine(
                (int)(center.X + MathF.Cos(a) * radius),
                (int)(center.Y + MathF.Sin(a) * radius),
                (int)(center.X + MathF.Cos(b) * radius),
                (int)(center.Y + MathF.Sin(b) * radius),
                color,
                1);
        }
    }

    private static void DrawLine(int x0, int y0, int x1, int y1, Rgba32 color, int thickness)
    {
        var dx = Math.Abs(x1 - x0);
        var sx = x0 < x1 ? 1 : -1;
        var dy = -Math.Abs(y1 - y0);
        var sy = y0 < y1 ? 1 : -1;
        var error = dx + dy;
        while (true)
        {
            FillRect(x0 - thickness / 2, y0 - thickness / 2, thickness, thickness, color);
            if (x0 == x1 && y0 == y1)
                break;
            var e2 = 2 * error;
            if (e2 >= dy)
            {
                error += dy;
                x0 += sx;
            }
            if (e2 <= dx)
            {
                error += dx;
                y0 += sy;
            }
        }
    }
}
