using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using CalypsoCad.Session;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace CalypsoCad.Export;

/// <summary>
/// Writes the canonical compartment/deck reference separately from the
/// walkthrough HUD and renders. The source of truth is the emitted CAD space
/// entities, including the deck-independent HOLD and ENG volumes.
/// </summary>
internal static class CalypsoCompartmentReferenceExporter
{
    private readonly record struct ReferenceSpace(
        int PlanDeck,
        int SourceDeck,
        string Name,
        bool FullHeight,
        float Height,
        Vector3 Min,
        Vector3 Max,
        IReadOnlyList<Vector3> Footprint);

    private readonly record struct ReferencePlan(
        int Deck,
        string Label,
        IReadOnlyList<ReferenceSpace> Spaces);

    public static (string MarkdownPath, string JsonPath) Export(CalypsoSession session)
    {
        var outDir = CalypsoProjectPaths.MapsDirectory;
        Directory.CreateDirectory(outDir);

        var allSpaces = session.Document.Entities
            .Where(entity => entity.Kind == "space" && entity.Points is { Count: >= 3 })
            .ToList();

        var plans = new[] { -1, 0, 1 }
            .Select(deck => new ReferencePlan(
                deck,
                DeckLabel(deck),
                SpacesForDeck(allSpaces, deck)
                    .Select(space => ToReferenceSpace(space, deck))
                    .OrderByDescending(space => (space.Min.Z + space.Max.Z) * 0.5f)
                    .ThenBy(space => space.Min.X)
                    .ToList()))
            .ToList();

        var jsonPath = Path.Combine(outDir, "calypso-compartment-reference.json");
        var jsonPayload = new
        {
            name = "Calypso compartment and deck reference",
            kind = "reference-layout",
            generatedFrom = "emitted calypso.cadjson space entities",
            coordinateFrame = new
            {
                bow = "+Z",
                stern = "-Z",
                port = "-X",
                starboard = "+X",
                vertical = "+Y",
            },
            fullHeightVolumes = new[] { "HOLD", "ENG" },
            cargoArrangement = "C40: 1 deep x 5 abreast x 3 high = 15",
            decks = plans.Select(plan => new
            {
                deck = plan.Deck,
                label = plan.Label,
                compartments = plan.Spaces.Select(space => new
                {
                    name = space.Name,
                    sourceDeck = space.SourceDeck,
                    projectedOnPlan = space.PlanDeck != space.SourceDeck,
                    fullHeight = space.FullHeight,
                    heightM = Round(space.Height),
                    xMinM = Round(space.Min.X),
                    xMaxM = Round(space.Max.X),
                    zMinM = Round(space.Min.Z),
                    zMaxM = Round(space.Max.Z),
                    footprint = space.Footprint.Select(point => new
                    {
                        xM = Round(point.X),
                        zM = Round(point.Z),
                    }),
                }),
            }),
        };
        File.WriteAllText(
            jsonPath,
            JsonSerializer.Serialize(jsonPayload, new JsonSerializerOptions { WriteIndented = true }));

        var markdownPath = Path.Combine(outDir, "calypso-compartment-reference.md");
        File.WriteAllText(markdownPath, BuildMarkdown(plans));

        return (markdownPath, jsonPath);
    }

    private static string BuildMarkdown(IReadOnlyList<ReferencePlan> plans)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Calypso compartment and deck reference");
        sb.AppendLine();
        sb.AppendLine("> Reference layout only. This is intentionally separate from the walkthrough minimap and from rendered stills.");
        sb.AppendLine();
        sb.AppendLine("## Coordinate frame");
        sb.AppendLine();
        sb.AppendLine("- Bow: `+Z`; stern: `-Z`");
        sb.AppendLine("- Port: `-X`; starboard: `+X`");
        sb.AppendLine("- Deck-up: `+Y`");
        sb.AppendLine("- `V` marks a deck-independent full-height volume.");
        sb.AppendLine("- C40 hold arrangement: **1 deep × 5 abreast × 3 high = 15 containers**.");
        sb.AppendLine();
        sb.AppendLine("## Simplified longitudinal layout");
        sb.AppendLine();
        sb.AppendLine("```text");
        sb.AppendLine("BOW / +Z");
        sb.AppendLine("  DK+1   LOUNGE · PAX_1..PAX_5 · upper CORR_P/CORR_S · STORE_P1");
        sb.AppendLine("  DK0    BRIDGE · CORR_P/CORR_S · CREW_1..CREW_5 · GALLEY · INFIRMARY");
        sb.AppendLine("         AIRLOCK_A/B (port + starboard) · ACCESS · CROSSING");
        sb.AppendLine("  DK-1   FUEL · UTILITY_M1 · lower CORR_P/CORR_S · STAIRS_P · ELEV_S");
        sb.AppendLine("  ALL    ENG (V, DK0 boundary) · HOLD (V, DK0 boundary; C40 bay)");
        sb.AppendLine("STERN / -Z");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("The longitudinal sketch is a reading aid. The tables below carry the emitted footprint extents and are the dimensional reference.");
        sb.AppendLine();

        foreach (var plan in plans)
        {
            sb.AppendLine($"## {plan.Label}");
            sb.AppendLine();
            sb.AppendLine("| Compartment | X port→starboard (m) | Z stern→bow (m) | Height (m) | Notes |");
            sb.AppendLine("|---|---:|---:|---:|---|");
            foreach (var space in plan.Spaces)
            {
                var notes = space.FullHeight
                    ? $"V; source boundary {DeckLabel(space.SourceDeck)}"
                    : SpaceNote(space.Name);
                sb.AppendLine(
                    $"| `{space.Name}` | `{F(space.Min.X)} .. {F(space.Max.X)}` | `{F(space.Min.Z)} .. {F(space.Max.Z)}` | `{F(space.Height)}` | {notes} |");
            }

            sb.AppendLine();
        }

        sb.AppendLine("## Circulation reading");
        sb.AppendLine();
        sb.AppendLine("- DK0 is the primary shirtsleeves deck: bridge → port/starboard passageways → crossing/access spine → cabins, galley, infirmary, and airlocks.");
        sb.AppendLine("- `STAIRS_P` and `ELEV_S` provide the vertical connection to DK−1 and DK+1.");
        sb.AppendLine("- `ENG` and `HOLD` are single continuous vertical volumes, not repeated per-deck rooms.");
        sb.AppendLine("- Passageway names are functional tracks; hatch openings are the interfaces between sealed compartments.");
        sb.AppendLine();
        sb.AppendLine("The companion JSON contains the exact emitted polygon vertices for each deck plan, including projected `ENG`/`HOLD` footprints.");
        return sb.ToString();
    }

    private static ReferenceSpace ToReferenceSpace(CadEntity space, int planDeck)
    {
        var points = space.Points!
            .Select(SvgCoords.FromArray)
            .ToArray();
        BoundsOf(points, out var min, out var max);
        return new ReferenceSpace(
            planDeck,
            space.Level,
            space.Name ?? "(unnamed)",
            IsFullHeight(space.Name),
            Math.Max(0.5f, space.Height),
            min,
            max,
            points);
    }

    private static List<CadEntity> SpacesForDeck(IReadOnlyList<CadEntity> allSpaces, int deck)
    {
        var spaces = allSpaces.Where(space => space.Level == deck).ToList();
        if (deck != 0)
        {
            foreach (var volume in allSpaces.Where(space => space.Level == 0 && IsFullHeight(space.Name)))
            {
                if (!spaces.Any(space => string.Equals(space.Name, volume.Name, StringComparison.OrdinalIgnoreCase)))
                    spaces.Add(volume);
            }
        }

        return spaces
            .OrderBy(space => space.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsFullHeight(string? name) =>
        string.Equals(name, "HOLD", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "ENG", StringComparison.OrdinalIgnoreCase);

    private static string SpaceNote(string name)
    {
        if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase))
            return "crew cabin";
        if (name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase))
            return "passenger cabin";
        if (name.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase))
            return "airlock chamber";
        if (name.StartsWith("CORR_", StringComparison.OrdinalIgnoreCase))
            return "passageway";
        return name.ToUpperInvariant() switch
        {
            "ACCESS" => "access spine",
            "CROSSING" => "cross-deck passage",
            "STAIRS_P" => "stairs / vertical circulation",
            "ELEV_S" => "elevator / vertical circulation",
            "UTILITY_M1" => "technical service room",
            "FUEL" => "propellant service room",
            "STORE_P1" => "stores",
            "LOUNGE" => "crew common room",
            "BRIDGE" => "flight deck",
            "GALLEY" => "food preparation",
            "INFIRMARY" => "medical",
            _ => "compartment",
        };
    }

    private static string DeckLabel(int deck) => deck switch
    {
        -1 => "DK-1",
        0 => "DK0",
        1 => "DK+1",
        _ => $"DK{deck}",
    };

    private static double Round(float value) =>
        Math.Round(value, 3, MidpointRounding.AwayFromZero);

    private static string F(float value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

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
