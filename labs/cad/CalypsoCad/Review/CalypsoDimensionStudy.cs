using System.Globalization;
using System.Text;
using System.Text.Json;
using CalypsoCad.Session;
using CalypsoCad.Structure;

namespace CalypsoCad.Review;

/// <summary>
/// Lock-derived sizing study for the Calypso operating cargo arrangement.
/// This is a dimensional decision record, not a structural or class approval.
/// </summary>
internal static class CalypsoDimensionStudy
{
    private const float EndMarginM = 1.5f;
    private const float SideClearanceM = 0.5f;
    private const float CargoTopClearanceM = 0.25f;
    private const float DeckTopClearanceM = 0.2f;

    private sealed record CargoFitSpec(
        int DeepCount,
        int AthwartCount,
        int VerticalTiers,
        float Length,
        float Width,
        float Height,
        float Cell,
        float EndMargin);

    private sealed record Scenario(
        string Id,
        string Description,
        float RequiredLoa,
        float RequiredBeam,
        float RequiredOah,
        float RequiredCargoLength,
        bool RequiresReLayout,
        string Decision);

    internal static (string JsonPath, string MarkdownPath) Emit(string? outputDirectory = null)
    {
        var authority = CalypsoLockGenerator.ReadAuthority();
        var candidate = new CargoFitSpec(
            DeepCount: 1,
            AthwartCount: authority.C40Columns,
            VerticalTiers: authority.C40Tiers,
            Length: authority.C40Length,
            Width: authority.C40Width,
            Height: authority.C40Height,
            Cell: authority.C40Cell,
            EndMargin: EndMarginM);

        var cargoPackLength = candidate.DeepCount * candidate.Length
                              + (candidate.DeepCount - 1) * candidate.Cell
                              + candidate.EndMargin * 2f;
        var cargoBeamFloor = candidate.AthwartCount * candidate.Width
                             + (candidate.AthwartCount - 1) * candidate.Cell
                             + SideClearanceM * 2f;
        var currentDeepCapacity = Math.Max(
            0,
            (int)MathF.Floor(
                (authority.HoldClearLength - candidate.EndMargin * 2f + candidate.Cell)
                / (candidate.Length + candidate.Cell)));
        var requiredBeam = MathF.Max(authority.Beam, cargoBeamFloor);
        var requiredOah = MathF.Max(
            authority.Oah,
            MathF.Max(
                authority.DeckD1 + authority.RoomHeight + DeckTopClearanceM,
                authority.DeckM1 + candidate.VerticalTiers * candidate.Height + CargoTopClearanceM));

        var scenarios = new[]
        {
            new Scenario(
                "operating-baseline",
                "Retain the lock-defined one-deep, five-abreast, three-high C40 arrangement.",
                authority.Loa,
                requiredBeam,
                requiredOah,
                cargoPackLength,
                RequiresReLayout: false,
                "The 69 m midpoint retains the fixed cargo layout; no growth or re-layout is proposed."),
        };

        var study = new
        {
            generatedUtc = DateTime.UtcNow,
            source = authority.SourcePath,
            lockRevision = authority.Revision,
            baseline = new
            {
                loaM = authority.Loa,
                beamM = authority.Beam,
                oahM = authority.Oah,
                holdForeM = authority.HoldFore,
                holdAftM = authority.HoldAft,
                holdClearLengthM = authority.HoldClearLength,
                c40Deep = 1,
                c40Abreast = authority.C40Columns,
                c40High = authority.C40Tiers,
                c40Count = authority.BaselineC40Count,
                currentDeepCapacity,
            },
            operatingLayout = new
            {
                description = "1 deep × 5 abreast × 3 high C40 operating arrangement",
                deepCount = candidate.DeepCount,
                abreastCount = candidate.AthwartCount,
                highCount = candidate.VerticalTiers,
                count = candidate.DeepCount * candidate.AthwartCount * candidate.VerticalTiers,
            },
            candidate = new
            {
                description = "Fixed operating C40 arrangement: 1 deep × 5 abreast × 3 high",
                deepCount = candidate.DeepCount,
                athwartCount = candidate.AthwartCount,
                verticalTiers = candidate.VerticalTiers,
                lengthM = candidate.Length,
                widthM = candidate.Width,
                heightM = candidate.Height,
                cellM = candidate.Cell,
                endMarginM = candidate.EndMargin,
                cargoPackLengthM = cargoPackLength,
                cargoBeamFloorM = cargoBeamFloor,
                requiredBeamM = requiredBeam,
                requiredOahM = requiredOah,
            },
            scenarios,
            assumptions = new[]
            {
                "The operating layout is fixed at 1 deep × 5 abreast × 3 high; no 3 × 5 × 1 alternative is authorized.",
                "The study uses the lock-defined C40 L/W/H/cell values and hold stations.",
                $"End margin is {F(EndMarginM)} m at each end of the pack.",
                $"Athwart side clearance is {F(SideClearanceM)} m per side for the beam-floor study only.",
                "Beam and OAH are reported as minimum envelope floors; pressure-hull scantlings, stability, payload mass, and class review remain separate gates.",
            },
        };

        var dir = outputDirectory ?? CalypsoProjectPaths.DimensionStudyDirectory;
        Directory.CreateDirectory(dir);
        var jsonPath = Path.Combine(dir, "calypso-dimension-study.json");
        var markdownPath = Path.Combine(dir, "calypso-dimension-study.md");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(study, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(markdownPath, RenderMarkdown(authority, candidate, cargoPackLength, cargoBeamFloor,
            requiredBeam, requiredOah, currentDeepCapacity, scenarios));
        return (jsonPath, markdownPath);
    }

    private static string RenderMarkdown(
        CalypsoLockGenerator.LockAuthoritySnapshot authority,
        CargoFitSpec candidate,
        float cargoPackLength,
        float cargoBeamFloor,
        float requiredBeam,
        float requiredOah,
        int currentDeepCapacity,
        IReadOnlyList<Scenario> scenarios)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Calypso dimension study — operating C40 arrangement");
        sb.AppendLine();
        sb.AppendLine($"Lock authority: `CAL-INT-GA-001 Rev {authority.Revision}`.");
        sb.AppendLine("This study records the fixed operating cargo layout. It is not a proposal to rotate, deepen, or re-layout the C40 stack.");
        sb.AppendLine();
        sb.AppendLine("## Baseline");
        sb.AppendLine();
        sb.AppendLine($"- Envelope: {F(authority.Loa)} m LOA × {F(authority.Beam)} m beam × {F(authority.Oah)} m OAH.");
        sb.AppendLine($"- HOLD: {F(authority.HoldFore)}–{F(authority.HoldAft)} m, {F(authority.HoldClearLength)} m clear length.");
        sb.AppendLine($"- Existing C40 arrangement: 1 deep × {authority.C40Columns} abreast × {authority.C40Tiers} high = {authority.BaselineC40Count}; current longitudinal capacity = {currentDeepCapacity} deep position.");
        sb.AppendLine();
        sb.AppendLine("## Operating fit");
        sb.AppendLine();
        sb.AppendLine($"- {candidate.DeepCount} deep × {candidate.AthwartCount} abreast × {candidate.VerticalTiers} high.");
        sb.AppendLine($"- Required pack length including end margins: {F(cargoPackLength)} m.");
        sb.AppendLine($"- Cargo beam floor including side clearances: {F(cargoBeamFloor)} m; retained ship beam floor: {F(requiredBeam)} m.");
        sb.AppendLine($"- Retained deck/pressure envelope floor: {F(requiredOah)} m OAH.");
        sb.AppendLine();
        sb.AppendLine("## Decision");
        sb.AppendLine();
        sb.AppendLine("| Scenario | Required LOA | Beam floor | OAH floor | Re-layout | Decision |");
        sb.AppendLine("| --- | ---: | ---: | ---: | :---: | --- |");
        foreach (var scenario in scenarios)
        {
            sb.AppendLine($"| {scenario.Id} | {F(scenario.RequiredLoa)} m | {F(scenario.RequiredBeam)} m | {F(scenario.RequiredOah)} m | {(scenario.RequiresReLayout ? "yes" : "no")} | {scenario.Decision} |");
        }

        sb.AppendLine();
        sb.AppendLine("The 69 m midpoint fits the locked C40 arrangement exactly: one deep, five abreast, and three high. No cargo growth or re-layout is proposed by this study.");
        sb.AppendLine();
        sb.AppendLine("## Study assumptions");
        sb.AppendLine();
        sb.AppendLine($"- End margin: {F(EndMarginM)} m each end.");
        sb.AppendLine($"- Athwart side clearance: {F(SideClearanceM)} m each side for the beam-floor screen.");
        sb.AppendLine("- The one-deep/five-abreast/three-high operating orientation is fixed by the cargo lock.");
        sb.AppendLine("- This is a dimensional screen only; scantlings, mass/stability, pressure, fabrication, and class review remain required.");
        return sb.ToString();
    }

    private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
