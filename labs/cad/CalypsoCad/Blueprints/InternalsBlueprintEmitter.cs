using System.Globalization;
using System.Text;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Blueprints;

/// <summary>
/// Emits ISO 5457 A1 landscape HTML+SVG general-arrangement sheets for Calypso internals.
/// Conventions: ISO 128-15 (stern left / bow right; profile above plan), ASME Y14 / ISO 7200 title block,
/// ISO 128-25 line weights. Reads CAL-INT-GA-001.json — does not invent geometry.
/// </summary>
internal static class InternalsBlueprintEmitter
{
    private const string StdNote = "INTERPRET PER ISO 128-15 / ISO 5457 / ISO 7200. UNITS: METRES. STERN LEFT, BOW RIGHT.";

    private enum DeckAnnotMode
    {
        /// <summary>CAD figured dimensions on the as-locked geometry.</summary>
        CadDimensions,

        /// <summary>Type C0n expected clear / with-walls overlays on the same plans.</summary>
        ExpectedOverlay,
    }

    // ISO 5457 A1 landscape trimmed (mm)
    private const double SheetW = 841;
    private const double SheetH = 594;
    private const double BorderL = 20;
    private const double Border = 10;
    private const double FrameX = BorderL;
    private const double FrameY = Border;
    private const double FrameW = SheetW - BorderL - Border; // 811
    private const double FrameH = SheetH - 2 * Border; // 574

    // ISO 7200-style title block (mm) — bottom-right of drawing space
    private const double TbW = 180;
    private const double TbH = 56;

    public static string Emit(string? lockJsonPath = null, string? outputDirectory = null, string? cadJsonPath = null)
    {
        var jsonPath = lockJsonPath ?? ResolveLockPath();
        var outDir = outputDirectory ?? CalypsoCad.Session.CalypsoInputs.Internals;
        Directory.CreateDirectory(outDir);

        // Read-only: never mutate CAL-INT-GA-001.json from --blueprints.
        // Cabin/corridor authorship belongs in lock-edit / generator paths only.

        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        var root = doc.RootElement;
        var lockDoc = LockSnapshot.From(root);
        var cad = CadJsonStructureQuery.Load(cadJsonPath);
        lockDoc.Generated = cad;
        var sandwiches = CadJsonStructureQuery.SandwichPanels(cad, (float)lockDoc.Loa);
        if (sandwiches.Count == 0)
            throw new InvalidOperationException(
                "calypso.cadjson has no deck-sandwich-* panels — regenerate structure before blueprints.");

        var written = new List<string>();
        written.Add(Write(outDir, "CAL-INT-GA-001.html", BuildGaSheet(lockDoc, sandwiches)));
        written.Add(Write(outDir, "CAL-INT-DK-001.html", BuildDeckSheet(lockDoc, DeckAnnotMode.CadDimensions)));
        written.Add(Write(outDir, "CAL-INT-DK-002.html", BuildDeckSheet(lockDoc, DeckAnnotMode.ExpectedOverlay)));
        written.Add(Write(outDir, "CAL-INT-DKM1-001.html",
            BuildSingleDeckSheet(lockDoc, sandwiches, -1, "CAL-INT-DKM1-001", "DECK −1 PLAN", "C — DECK −1 FULL")));
        written.Add(Write(outDir, "CAL-INT-DK0-001.html",
            BuildSingleDeckSheet(lockDoc, sandwiches, 0, "CAL-INT-DK0-001", "DECK 0 PLAN", "D — DECK 0 FULL")));
        written.Add(Write(outDir, "CAL-INT-DKP1-001.html",
            BuildSingleDeckSheet(lockDoc, sandwiches, 1, "CAL-INT-DKP1-001", "DECK +1 PLAN", "E — DECK +1 FULL")));
        written.Add(Write(outDir, "CAL-INT-PRF-001.html", BuildProfileSheet(lockDoc, sandwiches)));
        written.Add(Write(outDir, "CAL-INT-SEC-001.html", BuildSectionsSheet(lockDoc, sandwiches)));
        written.Add(Write(outDir, "CAL-INT-SCH-001.html", BuildScheduleSheet(lockDoc)));
        written.Add(Write(outDir, "CAL-INT-HTC-001.html", BuildHatchDetailSheet(lockDoc)));
        written.Add(Write(outDir, "CAL-INT-HOLD-001.html", BuildHoldSheet(lockDoc)));
        written.Add(Write(outDir, "CAL-INT-PASS-001.html", BuildPassageSheet(lockDoc)));
        written.Add(Write(outDir, "index.html", BuildPackageIndex(written, lockDoc.Revision)));

        Console.WriteLine($"Wrote {written.Count} blueprint sheets (Rev {lockDoc.Revision}) → {outDir}");
        foreach (var w in written)
            Console.WriteLine($"  {Path.GetFileName(w)}");
        return outDir;
    }

    private static string Write(string dir, string name, string html)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    private static string ResolveLockPath() => CalypsoCad.Session.CalypsoInputs.Arrangement;

    // ─── Sheets ──────────────────────────────────────────────────────────────

    private static string BuildGaSheet(
        LockSnapshot L, IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;

        drawH -= TbH + 90;
        var profileH = drawH * 0.42;
        var planH = drawH * 0.52;
        var gap = drawH * 0.06;

        var sb = new StringBuilder(48_000);
        BeginSvg(sb, "CAL-INT-GA-001", "GENERAL ARRANGEMENT — PROFILE & DECK 0", L);
        SheetChrome(sb, "CAL-INT-GA-001", "GENERAL ARRANGEMENT", "PROFILE (CL) + DECK 0 PLAN", "AS NOTED", L);

        // VIEW A — profile
        ViewLabel(sb, drawX, drawY + 10, "A — SIDE ELEVATION (CL)");
        DrawProfile(sb, L, drawX + 10, drawY + 18, drawW - 20, profileH - 28, sandwiches, out var sProf);
        ScaleCallout(sb, drawX + 10, drawY + profileH - 6, sProf, "PROFILE");

        // VIEW B — deck 0 plan
        var planY = drawY + profileH + gap;
        ViewLabel(sb, drawX, planY + 10, "B — DECK 0 PLAN");
        DrawDeckPlan(sb, L, 0, drawX + 10, planY + 18, drawW - 20, planH - 28, out var sPlan,
            DeckAnnotMode.CadDimensions);
        ScaleCallout(sb, drawX + 10, planY + planH - 6, sPlan, "PLAN");

        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 78, 220, 70, new[]
        {
            "1. CLEAR DIMS INSIDE FINISHES; CABIN MODULE O/A 2.0 (= 1.92 CLEAR).",
            "2. HATCHES ARE OPENINGS (NOT SYMBOLS ON SOLID WALL).",
            "3. OUTER SKIN: CAL-HULL-GA-001 (SAME LOA).",
            "4. MATERIAL LINING REF: AISI 316L SHELL t=8 mm.",
            "5. DO NOT SCALE — USE FIGURED DIMENSIONS.",
        });

        EndSvg(sb);
        return WrapHtml("CAL-INT-GA-001", "General arrangement", sb.ToString(), L);
    }

    private static string BuildDeckSheet(LockSnapshot L, DeckAnnotMode mode)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;
        var rowH = (drawH - TbH - 94) / 3.0;

        var dwg = mode == DeckAnnotMode.CadDimensions ? "CAL-INT-DK-001" : "CAL-INT-DK-002";
        var title = mode == DeckAnnotMode.CadDimensions ? "DECK PLANS — DIMENSIONS" : "DECK PLANS — C0n OVERLAY";
        var subtitle = mode == DeckAnnotMode.CadDimensions
            ? "DECKS −1, 0, +1 · FIGURED CLEAR / MODULE"
            : "DECKS −1, 0, +1 · TYPE C0n EXPECTED SIZES";

        var sb = new StringBuilder(80_000);
        BeginSvg(sb, dwg, title, L);
        SheetChrome(sb, dwg, title, subtitle, "AS NOTED", L);

        var decks = new (int d, string name)[] { (-1, "C — DECK −1"), (0, "D — DECK 0"), (1, "E — DECK +1") };
        for (var i = 0; i < decks.Length; i++)
        {
            var (d, name) = decks[i];
            var y = drawY + i * rowH;
            ViewLabel(sb, drawX, y + 10, name);
            DrawDeckPlan(sb, L, d, drawX + 10, y + 16, drawW - 20, rowH - 22, out _, mode, 4);
        }

        var notes = mode == DeckAnnotMode.CadDimensions
            ? new[]
            {
                "1. FIGURED DIMS ARE CLEAR INSIDE FINISHES UNLESS MARKED “O/A”.",
                $"2. C0n MODULE O/A {InternalsLockCabinPatch.ModuleW:0.##} m (= CLEAR {InternalsLockCabinPatch.ClearW:0.##} + WALL {InternalsLockCabinPatch.WallT:0.##}).",
                $"3. CABIN CLEAR F–A {InternalsLockCabinPatch.ClearD:0.##} m; LEFTOVER EXTENDS INF / GAL / STORE.",
                $"4. SPINE CORRIDORS {InternalsLockCorridorPatch.CorrW:0.#} m CLEAR (TRAVERSABLE) — STACK ±{InternalsLockCabinPatch.Stack:0.#} = 5×{InternalsLockCabinPatch.ModuleW:0.#}.",
            }
            : new[]
            {
                "1. GREEN DASH = TYPE C0n CLEAR CELL (1.92 × 7.2).",
                "2. AMBER DASH = MODULE ENVELOPE WITH WALLS (2.0 m ATHWART).",
                $"3. LOCK GEOMETRY SHOULD COINCIDE WITH OVERLAYS AFTER REV {L.Revision}.",
                $"4. CORRIDORS REMAIN {InternalsLockCorridorPatch.CorrW:0.#} m CLEAR — DO NOT GROW STACK PAST ±{InternalsLockCabinPatch.Stack:0.#}.",
            };

        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 72, 280, 64, notes);

        EndSvg(sb);
        return WrapHtml(dwg, mode == DeckAnnotMode.CadDimensions ? "Deck plans — dimensions" : "Deck plans — C0n overlay",
            sb.ToString(), L);
    }

    private static string BuildSingleDeckSheet(
        LockSnapshot L, IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches,
        int deck, string dwg, string title, string viewName)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;
        var planH = (drawH - TbH - 96) * 0.62;
        var secH = (drawH - TbH - 96) * 0.34;
        var secZ = deck switch
        {
            -1 => HoldSectionStation(L),
            1 => 30.28,
            _ => L.Hatches.FirstOrDefault(h => h.Id == "D3-P")?.Z ?? 24.45,
        };

        var sb = new StringBuilder(64_000);
        BeginSvg(sb, dwg, title, L);
        SheetChrome(sb, dwg, title, $"DECK PLAN + TRANSVERSE · DK {DeckLabel(deck)}", "AS NOTED", L);
        ViewLabel(sb, drawX, drawY + 10, viewName);
        DrawDeckPlan(sb, L, deck, drawX + 10, drawY + 18, drawW - 20, planH - 22, out var sPlan,
            DeckAnnotMode.CadDimensions, 8);
        ScaleCallout(sb, drawX + 10, drawY + planH - 2, sPlan, "PLAN");

        var secY = drawY + planH + 8;
        ViewLabel(sb, drawX, secY + 10, $"S — TRANSVERSE @ z={Nice(secZ)} m FROM STEM · LOOKING AFT");
        DrawTransverseSection(sb, L, secZ, sandwiches, drawX + 10, secY + 16, drawW - 20, secH - 20);
        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 72, 280, 64, new[]
        {
            $"1. SINGLE-DECK SHEET FOR DK {DeckLabel(deck)} — PAIR WITH CAL-INT-DK-001.",
            "2. FIGURED DIMS ARE CLEAR INSIDE FINISHES UNLESS MARKED “O/A”.",
            "3. BH STATIONS AS DASHED TRANSVERSE LINES FROM LOCK.",
            "4. DO NOT SCALE — USE FIGURED DIMENSIONS.",
        });
        EndSvg(sb);
        return WrapHtml(dwg, title, sb.ToString(), L);
    }

    private static string BuildProfileSheet(
        LockSnapshot L, IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;

        var usable = drawH - TbH - 96;
        var profileH = usable * 0.46;
        var planH = usable * 0.50;
        var sb = new StringBuilder(48_000);
        BeginSvg(sb, "CAL-INT-PRF-001", "SIDE ELEVATION (CL)", L);
        SheetChrome(sb, "CAL-INT-PRF-001", "SIDE ELEVATION", "PROFILE ON CL + DECK 0 PLAN", "AS NOTED", L);
        ViewLabel(sb, drawX, drawY + 10, "A — SIDE ELEVATION (CL) FULL");
        DrawProfile(sb, L, drawX + 10, drawY + 18, drawW - 20, profileH - 24, sandwiches, out var sProf);
        ScaleCallout(sb, drawX + 10, drawY + profileH - 4, sProf, "PROFILE");
        var planY = drawY + profileH + 8;
        ViewLabel(sb, drawX, planY + 10, "B — DECK 0 PLAN");
        DrawDeckPlan(sb, L, 0, drawX + 10, planY + 16, drawW - 20, planH - 22, out var sPlan,
            DeckAnnotMode.CadDimensions);
        ScaleCallout(sb, drawX + 10, planY + planH - 4, sPlan, "PLAN");
        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 72, 280, 64, new[]
        {
            "1. DECK LINES FROM CAD PLATE TOPS (MERGED SPANS).",
            "2. KEY COMPARTMENTS SHOWN ON CL BAND — NOT FULL LOFT FILL.",
            "3. OUTER SKIN: CAL-HULL-GA-001 (SAME LOA).",
            "4. DO NOT SCALE — USE FIGURED DIMENSIONS.",
        });
        EndSvg(sb);
        return WrapHtml("CAL-INT-PRF-001", "Side elevation", sb.ToString(), L);
    }

    private static string BuildSectionsSheet(
        LockSnapshot L, IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;

        // Prefer lock BH stations; pad with midbody / hold samples.
        var zs = L.BhStations.Where(z => z > 1 && z < L.Loa - 1).Take(4).ToList();
        foreach (var z in new[] { 24.0, 40.0, HoldSectionStation(L) })
        {
            if (zs.Count >= 6)
                break;
            if (zs.All(x => Math.Abs(x - z) > 1.5))
                zs.Add(z);
        }

        if (Session.CalypsoInputs.UsesArr002)
            zs[3] = L.Hatches.Single(h=>h.Id=="D3-S").Z;
        zs = zs.OrderBy(z => z).Take(6).ToList();
        var cols = Math.Min(3, Math.Max(1, zs.Count));
        var rows = (int)Math.Ceiling(zs.Count / (double)cols);
        var cellW = (drawW - 16) / cols;
        var cellH = (drawH - 145) / rows;

        var sb = new StringBuilder(64_000);
        BeginSvg(sb, "CAL-INT-SEC-001", "TRANSVERSE SECTIONS", L);
        SheetChrome(sb, "CAL-INT-SEC-001", "TRANSVERSE SECTIONS", "LOOKING AFT · STBD LEFT", "AS NOTED", L);

        for (var i = 0; i < zs.Count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var x = drawX + col * cellW;
            var y = drawY + row * cellH;
            ViewLabel(sb, x + 4, y + 12, $"S{i + 1} — z={Nice(zs[i])} m FROM STEM");
            DrawTransverseSection(sb, L, zs[i], sandwiches, x + 8, y + 18, cellW - 16, cellH - 28);
        }

        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 72, 300, 64, new[]
        {
            "1. LOOKING AFT: STBD (+Y) LEFT, PORT (−Y) RIGHT.",
            "2. HULL OUTLINE FROM LOCK LOFT AT STATION.",
            "3. DECK PLATE TOPS FROM CADJSON WHERE PRESENT.",
            "4. CORR / ACCESS TRACKS MARKED AS VERTICAL CLEAR BANDS.",
        });
        EndSvg(sb);
        return WrapHtml("CAL-INT-SEC-001", "Transverse sections", sb.ToString(), L);
    }

    private static string BuildScheduleSheet(LockSnapshot L)
    {
        var sb = new StringBuilder(48_000);
        BeginSvg(sb, "CAL-INT-SCH-001", "HATCH SCHEDULE & HOLD PACK", L);
        SheetChrome(sb, "CAL-INT-SCH-001", "SCHEDULE & HOLD", "HATCH OPENINGS + CARGO HOLD", "AS NOTED", L);

        var tableX = FrameX + 12;
        var tableY = FrameY + 18;
        var tableW = FrameW - TbW - 28;
        HatchTable(sb, L, tableX, tableY, tableW, 310);

        var holdY = tableY + 318;
        ViewLabel(sb, tableX, holdY, "F — HOLD PACK (PLAN)");
        DrawHoldPlan(sb, L, tableX + 10, holdY + 12, tableW - 20, 140, out double _);

        NotesBlock(sb, FrameX + 300, FrameY + FrameH - TbH - 70, 260, 62, new[]
        {
            "1. CABIN AND STAIR LEAF CLEAR 1.00 × 1.90.",
            "2. ROOM AND ENGINEERING LEAF CLEAR 1.20 × 2.10; HOLD 2.00 × 2.20.",
            "3. AFT CARGO DOOR CLEAR 14.0 × 8.5; SILL 0.25.",
            $"4. C40 GRID 1 DEEP × {L.C40Columns} ABREAST × {L.C40Tiers} HIGH; {(Session.CalypsoInputs.Crown ? "LEAF" : "APRON")} {Nice(L.Hold.ApronD)} AFT OF DOOR.",
        });

        EndSvg(sb);
        return WrapHtml("CAL-INT-SCH-001", "Hatch schedule and hold", sb.ToString(), L);
    }

    private static string BuildHatchDetailSheet(LockSnapshot L)
    {
        var sb = new StringBuilder(64_000);
        BeginSvg(sb, "CAL-INT-HTC-001", "HATCH / OPENING DETAILS", L);
        SheetChrome(sb, "CAL-INT-HTC-001", "HATCH DETAILS", "FULL OPENING SCHEDULE + TYPICAL ELEVATIONS", "AS NOTED", L);

        var tableX = FrameX + 12;
        var tableY = FrameY + 18;
        var tableW = FrameW - TbW - 28;
        HatchTable(sb, L, tableX, tableY, tableW, 360, maxRows: 55);

        // Typical personnel + corridor elevations (schematic clear boxes).
        var elevY = tableY + 306;
        ViewLabel(sb, tableX, elevY, "TYPICAL LEAF ELEVATIONS (CLEAR)");
        DrawOpeningElevation(sb, tableX + 20, elevY + 16, 1.0, 2.1, "PERSONNEL 1.0×2.1");
        DrawOpeningElevation(sb, tableX + 160, elevY + 16, 2.0, 2.1, "CORR / WT 2.0×2.1");
        DrawOpeningElevation(sb, tableX + 320, elevY + 16, 1.2, 2.15, "PASSAGE PORTAL 2.15 CLR H");

        if(Session.CalypsoInputs.Crown)
        {
            // Horizontal cut through the generated D2 male and female sections.
            // At this magnification the entire thickness fits in 42 mm.
            var left=tableX+387;
            var centre=elevY+49;
            var leaves=L.Generated.Entities.Where(e=>e.Name!.StartsWith("D2-P-pressure-leaf-")).ToArray();
            var x0=leaves.Average(e=>e.Points![0][0]);
            var z0=leaves[0].Points![0][2];
            sb.Append($"<text x='{F(left)}' y='{F(elevY+9)}' class='anno'>D2 / HORIZONTAL CUT / CENTRE JOINT</text>");
            foreach(var item in leaves)
            {
                var vertices=item.MeshVertices!;
                var indexes=item.MeshIndices!;
                var colour=item.Name!.EndsWith("--1") ? "#165d89" : "#087769";
                for(int i=0;i<indexes.Count;i+=3)
                {
                    var tri=indexes.Skip(i).Take(3).Select(k=>vertices[k]).ToArray();
                    if(tri.Any(p=>p[1]<item.Points![0][1])) continue;
                    var uv=tri.Select(p=>$"{F(left+48+Math.Clamp((p[0]-x0)*700,-40,40))},{F(centre-(p[2]-z0)*700)}");
                    sb.Append($"<polygon points='{string.Join(" ",uv)}' fill='{colour}' stroke='{colour}' stroke-width='.1'/>");
                }
            }
            sb.Append($"<text x='{F(left)}' y='{F(centre+29)}' class='anno'>FULL HEIGHT / 14 mm TONGUE / ENDS CROPPED</text>");
        }
        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 70, 300, 62, new[]
        {
            "1. SCHEDULE AUTHORITY: CAL-INT-GA-001.json hatches[].",
            "2. FACE / NORMAL FROM LOCK — NOT INVENTED ON SHEET.",
            "3. SEE CAL-INT-PASS-001 FOR CORRIDOR TRACK GEOMETRY.",
            "4. D1/D2 AIRLOCK LEAVES CLOSED UNDER VACUUM.",
        });
        EndSvg(sb);
        return WrapHtml("CAL-INT-HTC-001", "Hatch / opening details", sb.ToString(), L);
    }

    private static string BuildHoldSheet(LockSnapshot L)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;

        var sb = new StringBuilder(48_000);
        BeginSvg(sb, "CAL-INT-HOLD-001", "CARGO HOLD ARRANGEMENT", L);
        SheetChrome(sb, "CAL-INT-HOLD-001", "CARGO HOLD", "HOLD PACK · C40 · AFT DOOR", "AS NOTED", L);
        ViewLabel(sb, drawX, drawY + 10, "F — HOLD PACK (PLAN) FULL");
        DrawHoldPlan(sb, L, drawX + 20, drawY + 24, drawW - 40, drawH * 0.48, out var sHold);
        ScaleCallout(sb, drawX + 20, drawY + drawH * 0.48 + 20, sHold, "HOLD");

        // Hold footprint on deck −1 context strip
        ViewLabel(sb, drawX, drawY + drawH * 0.50, "G — HOLD TRANSVERSE THROUGH C40 PACK");
        DrawTransverseSection(sb, L, HoldSectionStation(L),
            CadJsonStructureQuery.SandwichPanels(L.Generated, (float)L.Loa),
            drawX + 10, drawY + drawH * 0.50 + 8, drawW * 0.42, drawH * 0.28);

        ViewLabel(sb, drawX + drawW * 0.46, drawY + drawH * 0.50, "H — HOLD IN DECK −1 CONTEXT");
        DrawDeckPlan(sb, L, -1, drawX + drawW * 0.46, drawY + drawH * 0.50 + 12, drawW * 0.52, drawH * 0.26, out _,
            DeckAnnotMode.CadDimensions, 4);

        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 72, 300, 64, new[]
        {
            $"1. HOLD PACK L={Nice(L.Hold.HoldL)} · DOOR {Nice(L.Hold.DoorW)}×{Nice(L.Hold.DoorH)}.",
            $"2. C40 GRID 1 DEEP FORE–AFT × {L.C40Columns} ABREAST × {L.C40Tiers} HIGH.",
            $"3. {(Session.CalypsoInputs.Crown ? "SUPPORTED ROLLERDECK LEAF" : "APRON")} {Nice(L.Hold.ApronD)} AFT OF DOOR.",
            "4. CATWALK_D IS LONGITUDINAL — NOT A CENTER CUT.",
        });
        EndSvg(sb);
        return WrapHtml("CAL-INT-HOLD-001", "Cargo hold arrangement", sb.ToString(), L);
    }

    private static string BuildPassageSheet(LockSnapshot L)
    {
        var drawX = FrameX + 8;
        var drawY = FrameY + 8;
        var drawW = FrameW - TbW - 16;
        var drawH = FrameH - 16;
        var rowH = (drawH - 90) / 2.0;

        var sb = new StringBuilder(64_000);
        BeginSvg(sb, "CAL-INT-PASS-001", "PASSAGEWAYS & CORRIDORS", L);
        SheetChrome(sb, "CAL-INT-PASS-001", "PASSAGEWAYS", "CORR_P/S · ACCESS · CROSS · HATCHES", "1:200", L);

        ViewLabel(sb, drawX, drawY + 10, "D — DECK 0 CIRCULATION");
        DrawDeckPlan(sb, L, 0, drawX + 10, drawY + 16, drawW - 20, rowH - 22, out _,
            DeckAnnotMode.CadDimensions);
        HighlightCorrTracks(sb, L, drawX + 10, drawY + 16, drawW - 20, rowH - 22);

        ViewLabel(sb, drawX, drawY + rowH + 10, "E — DECK +1 CIRCULATION");
        DrawDeckPlan(sb, L, 1, drawX + 10, drawY + rowH + 16, drawW - 20, rowH - 22, out _,
            DeckAnnotMode.CadDimensions);
        HighlightCorrTracks(sb, L, drawX + 10, drawY + rowH + 16, drawW - 20, rowH - 22);

        NotesBlock(sb, FrameX + 8, FrameY + FrameH - TbH - 72, 320, 64, new[]
        {
            $"1. SPINE CORRIDORS {InternalsLockCorridorPatch.CorrW:0.#} m CLEAR (±{InternalsLockCorridorPatch.CorrInner:0.#}…±{InternalsLockCorridorPatch.CorrOuter:0.#}).",
            "2. ACCESS (FORE CL) → CROSS → CORR_P/S IS ONE PASSAGEWAY (DK-001).",
            "3. FRAME WEB PORTALS: SILL + 2.15 m CLEAR HEAD (SHIRT-SLEEVES).",
            "4. HATCH SYMBOLS ON TRACKS = LOCK OPENINGS.",
        });
        EndSvg(sb);
        return WrapHtml("CAL-INT-PASS-001", "Passageways and corridors", sb.ToString(), L);
    }

    private static string BuildPackageIndex(IReadOnlyList<string> written, string revision)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"/>");
        sb.AppendLine($"<title>Calypso internals blueprints Rev {revision}</title>");
        sb.AppendLine("<style>body{font:14px/1.45 \"IBM Plex Mono\",Consolas,monospace;margin:2rem;background:#f4f1ea;color:#222}");
        sb.AppendLine("a{color:#0645ad} li{margin:0.35rem 0} .note{color:#555;max-width:48rem}</style></head><body>");
        sb.AppendLine($"<h1>Calypso internals blueprints — Rev {revision}</h1>");
        sb.AppendLine("<p class=\"note\">ISO 5457 A1 · ISO 128-15 stern left / bow right · lock <code>CAL-INT-GA-001.json</code>. Detail pack under <a href=\"details/index.html\">details/</a>.</p>");
        sb.AppendLine("<ol>");
        foreach (var path in written)
        {
            var name = Path.GetFileName(path);
            if (string.Equals(name, "index.html", StringComparison.OrdinalIgnoreCase))
                continue;
            sb.AppendLine($"<li><a href=\"{name}\">{name}</a></li>");
        }

        sb.AppendLine("</ol></body></html>");
        return sb.ToString();
    }

    // ─── Drawing primitives ──────────────────────────────────────────────────

    private static void DrawProfile(
        StringBuilder sb, LockSnapshot L, double x, double y, double w, double h,
        IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches, out double scale)
    {
        var minUp = L.Loft.SelectMany(p => p.Verts).Min(v => v.Up);
        var maxUp = L.Loft.SelectMany(p => p.Verts).Max(v => v.Up);
        var spanUp = Math.Max(L.Oah, maxUp - minUp);
        scale = FitScale(w, h, L.Loa, spanUp, 36, 28);
        var ox = x + (w - L.Loa * scale) * 0.5;
        var oy = y + (h + spanUp * scale) * 0.5 + minUp * scale;

        // CL long-dashed dotted (ISO centre line)
        CenterLine(sb, ox, y+h/2, ox + L.Loa * scale, y+h/2);

        // Hull outline (soft chamfer box silhouette at stations)
        sb.Append($"<path d=\"{HullProfilePath(L, ox, oy, scale)}\" class=\"ol\" fill=\"none\"/>");

        // Deck plate tops from cadjson sandwich entities (not invented full-LOA bands).
        foreach (var (name, deckNum, lockUp) in new[] { ("−1", -1, L.DkM1), ("0", 0, L.Dk0), ("+1", 1, L.Dk1) })
        {
            var up = CadJsonStructureQuery.PlateTopForDeck(sandwiches, deckNum) ?? lockUp;
            var yy = oy - up * scale;
            foreach (var (z0, z1) in CadJsonStructureQuery.MergedPlateSpans(sandwiches, deckNum))
            {
                var x0 = ShipX(ox, scale, L.Loa, z1);
                var x1 = ShipX(ox, scale, L.Loa, z0);
                sb.Append(
                    $"<line x1=\"{F(Math.Min(x0, x1))}\" y1=\"{F(yy)}\" x2=\"{F(Math.Max(x0, x1))}\" y2=\"{F(yy)}\" class=\"thin\"/>");
            }

            sb.Append($"<text x=\"{F(ox - 4)}\" y=\"{F(yy + 1)}\" class=\"anno\" text-anchor=\"end\">DK {name}</text>");
        }

        // Key compartments on CL. The hold top coincides with the IML.
        foreach (var c in L.Compartments.Where(c => MatchesDeck(c, 0) || c.DeckTag is "atrium" or "cargo"))
        {
            var x0 = ShipX(ox, scale, L.Loa, c.Z1); // aft edge (leftward = larger z)
            var x1 = ShipX(ox, scale, L.Loa, c.Z0);
            var y0 = oy - c.Up1 * scale;
            var y1 = oy - c.Up0 * scale;
            if(c.Id=="HOLD" && Session.CalypsoInputs.Crown)
            {
                // Open outline so the profile does not imply a ceiling plate.
                sb.Append($"<path d='M{F(x0)} {F(y0)}V{F(y1)}H{F(x1)}V{F(y0)}' fill='none' stroke='#146455' stroke-width='.5'/>");
                sb.Append($"<text x='{F((x0+x1)/2)}' y='{F(y0+scale*1.5)}' class='room' text-anchor='middle'>HOLD / {Nice(c.Up1-c.Up0)} m TO IML</text>");
                double factor=scale;
                foreach(var item in L.Generated.Entities.Where(e=>e.Kind=="box" && e.Points is {Count:2} &&
                    (e.Name!.StartsWith("C40-c") || e.Name.StartsWith("cargo-catwalk-") || e.Name.StartsWith("recreation-"))))
                {
                    var a=item.Points![0];var r=item.Points[1];
                    if(Math.Abs(a[0])>r[0]+.001f) continue;
                    string color=item.Name!.StartsWith("C40") ? "#b9cbd4" : "#187368";
                    sb.Append($"<rect x='{F(ox+(L.Loa/2+a[2]-r[2])*factor)}' y='{F(oy-(a[1]+r[1])*factor)}' width='{F(2*r[2]*factor)}' height='{F(2*r[1]*factor)}' fill='{color}' stroke='#305164' stroke-width='.25'/>");
                }
                continue;
            }
            sb.Append(
                $"<rect x=\"{F(Math.Min(x0, x1))}\" y=\"{F(Math.Min(y0, y1))}\" width=\"{F(Math.Abs(x1 - x0))}\" height=\"{F(Math.Abs(y1 - y0))}\" class=\"space\"/>");
            if (c.Id is not null && Math.Abs(x1 - x0) >= 16)
            {
                sb.Append(
                    $"<text x=\"{F((x0 + x1) * 0.5)}\" y=\"{F((y0 + y1) * 0.5 + 1.2)}\" class=\"room\" text-anchor=\"middle\">{Esc(ShortId(c.Id))}</text>");
            }
        }

        AnnotateProfileDims(sb, L, sandwiches, ox, oy, scale, y, h);

        // Orientation
        sb.Append($"<text x=\"{F(ox)}\" y=\"{F(y + 8)}\" class=\"anno\">STERN</text>");
        sb.Append($"<text x=\"{F(ox + L.Loa * scale)}\" y=\"{F(y + 8)}\" class=\"anno\" text-anchor=\"end\">BOW</text>");
    }

    private static void DrawDeckPlan(StringBuilder sb, LockSnapshot L, int deck, double x, double y, double w, double h,
        out double scale, DeckAnnotMode mode = DeckAnnotMode.CadDimensions, double millimetresPerMetre = 5)
    {
        _ = millimetresPerMetre;
        scale = FitScale(w, h, L.Loa, L.Beam, 34, 30);
        var ox = x + (w - L.Loa * scale) * 0.5;
        var oy = y + h * 0.5; // CL

        CenterLine(sb, ox, oy, ox + L.Loa * scale, oy);

        var floor = deck switch { -1 => L.DkM1, 0 => L.Dk0, _ => L.Dk1 };
        sb.Append($"<path d=\"{HullPlanPathAtHeight(L, ox, oy, scale, floor)}\" class=\"ol\" fill=\"none\"/>");
        if (deck == 1 || Session.CalypsoInputs.UsesArr002)
        {
            sb.Append($"<path d=\"{HullPlanPathAtHeight(L, ox, oy, scale, floor + 2.1)}\" fill=\"none\" stroke=\"#9a541a\" stroke-width=\"0.6\" stroke-dasharray=\"2 1\"/>");
            sb.Append($"<path d=\"{HullPlanPathAtHeight(L, ox, oy, scale, floor + 3.2)}\" fill=\"none\" stroke=\"#646d78\" stroke-width=\"0.4\" stroke-dasharray=\"3 2\"/>");
            sb.Append($"<text x=\"{F(ox + 4)}\" y=\"{F(y + 7)}\" class=\"anno\">Orange 2.1 m headroom / Grey deck reference +3.2 m / Hold open to crown</text>");
        }

        if (Session.CalypsoInputs.Crown)
        {
            // Stipple the region between floor and standing-headroom cuts.
            var id=$"reach-{F(ox)}-{F(oy)}".Replace(".","_");
            sb.Append($"<defs><pattern id='{id}' width='2' height='2' patternUnits='userSpaceOnUse'><circle cx='1' cy='1' r='.22' fill='#956130'/></pattern></defs>");
            sb.Append($"<path fill-rule='evenodd' fill='url(#{id})' d='{HullPlanPathAtHeight(L,ox,oy,scale,floor)} {HullPlanPathAtHeight(L,ox,oy,scale,floor+2.1)}'/>");
        }
        foreach (var z in L.BhStations)
        {
            var sx = ShipX(ox, scale, L.Loa, z);
            var hb = LockDraftGeometry.LoftWaterlineHalfBeam(L.Loft, z, floor) * scale;
            sb.Append(
                $"<line x1=\"{F(sx)}\" y1=\"{F(oy - hb)}\" x2=\"{F(sx)}\" y2=\"{F(oy + hb)}\" class=\"bh\"/>");
        }

        foreach (var yFace in new[]
                 {
                     -InternalsLockCorridorPatch.CorrOuter, -InternalsLockCorridorPatch.CorrInner,
                     InternalsLockCorridorPatch.CorrInner, InternalsLockCorridorPatch.CorrOuter,
                 })
        {
            if (L.CorrZ1 <= L.CorrZ0)
                continue;
            var x0 = ShipX(ox, scale, L.Loa, L.CorrZ1);
            var x1 = ShipX(ox, scale, L.Loa, L.CorrZ0);
            var sy = oy - yFace * scale;
            sb.Append(
                $"<line x1=\"{F(Math.Min(x0, x1))}\" y1=\"{F(sy)}\" x2=\"{F(Math.Max(x0, x1))}\" y2=\"{F(sy)}\" class=\"bh\"/>");
        }

        var spaces = L.Compartments.Where(c => MatchesDeck(c, deck)).ToList();
        if (deck == 0)
            spaces.AddRange(L.Airlocks);

        foreach (var c in spaces)
            DrawSpaceFootprint(sb, L, c, deck, ox, oy, scale);

        if (deck is -1 or 0)
            DrawHoldCargoPlan(sb, L, ox, oy, scale);

        var planScale = scale;
        foreach (var opening in L.Generated.Entities.Where(e => e.Kind == "opening" && e.Level == deck && e.Height > 0 && e.Footprint is { Count: >= 3 }))
        {
            var path = string.Join(" L ", opening.Footprint!.Select(p => $"{F(ox + (L.Loa * 0.5 + p[2]) * planScale)},{F(oy - p[0] * planScale)}"));
            sb.Append($"<path d=\"M {path} Z\" class=\"hatch\"/>");
        }
        foreach (var part in L.Generated.Entities.Where(e => e.Kind == "box" && e.Level == deck))
        {
            if (part.Points is not { Count: 2 } p || part.Name is not { } name)
                continue;
            var color = name switch
            {
                _ when name.StartsWith("recreation-") => "#007769",
                _ when name.StartsWith("wc-") => "#803e19",
                _ when name.StartsWith("pallet-") || name.Contains("-lift-gate") => "#168043",
                _ when name.StartsWith("cargo-catwalk-") && name.Contains("ladder") => "#b93631",
                _ when name.StartsWith("cargo-catwalk-") => "#426959",
                _ when name.StartsWith("outfit-STAIRS_P-") && name.Contains("tread") => "#615c47",
                _ when name.StartsWith("outfit-ELEV_S-") => "#524eaa",
                _ when part.Properties?.GetValueOrDefault("role").ToString() == "arrangement-fitout" => "#165d89",
                _ => null,
            };
            if (color is null)
                continue;
            var left = ox + (L.Loa * 0.5 + p[0][2] - p[1][2]) * scale;
            var top = oy - (p[0][0] + p[1][0]) * scale;
            sb.Append($"<rect x=\"{F(left)}\" y=\"{F(top)}\" width=\"{F(2 * p[1][2] * scale)}\" height=\"{F(2 * p[1][0] * scale)}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"0.25\"><title>{System.Net.WebUtility.HtmlEncode(name)}</title></rect>");
        }

        if (mode == DeckAnnotMode.CadDimensions && deck is 0 or 1)
            AnnotateCabinCadDims(sb, L, deck, ox, oy, scale, y, h);
        else if (mode == DeckAnnotMode.ExpectedOverlay && deck is 0 or 1)
            AnnotateCabinC0nOverlay(sb, L, deck, ox, oy, scale);

        AnnotatePlanDims(sb, L, ox, oy, scale, y, h);
        sb.Append($"<text x=\"{F(ox)}\" y=\"{F(y + h - 2)}\" class=\"anno\">STERN</text>");
        sb.Append($"<text x=\"{F(ox + L.Loa * scale)}\" y=\"{F(y + h - 2)}\" class=\"anno\" text-anchor=\"end\">BOW</text>");
        sb.Append($"<text x=\"{F(ox + L.Loa * scale + 4)}\" y=\"{F(oy - L.Beam * 0.25 * scale)}\" class=\"anno\">STBD</text>");
        sb.Append($"<text x=\"{F(ox + L.Loa * scale + 4)}\" y=\"{F(oy + L.Beam * 0.25 * scale)}\" class=\"anno\">PORT</text>");
    }

    /// <summary>Figured dims for C0n band + corridors + extended INF/GAL/STORE.</summary>
    private static void AnnotateCabinCadDims(StringBuilder sb, LockSnapshot L, int deck, double ox, double oy,
        double scale, double viewY, double viewH)
    {
        var prefix = deck == 0 ? "CREW_" : "PAX_";
        var cabins = L.Compartments
            .Where(c => c.Id is not null && c.Id.StartsWith(prefix, StringComparison.Ordinal) && MatchesDeck(c, deck))
            .OrderBy(c => c.Y0)
            .ToList();
        if (cabins.Count == 0)
            return;

        var c0 = cabins[0];
        var cLast = cabins[^1];
        var stackY0 = -InternalsLockCabinPatch.Stack;
        var stackY1 = InternalsLockCabinPatch.Stack;

        // Athwart chain: module O/A ticks across mid stack (above plan)
        var yDim = oy - stackY1 * scale - 6;
        var xFore = ShipX(ox, scale, L.Loa, c0.Z0);
        for (var i = 0; i <= InternalsLockCabinPatch.CabinCount; i++)
        {
            var yFace = stackY0 + i * InternalsLockCabinPatch.ModuleW;
            var py = oy - yFace * scale;
            sb.Append($"<line x1=\"{F(xFore - 1)}\" y1=\"{F(py)}\" x2=\"{F(xFore + 3)}\" y2=\"{F(py)}\" class=\"dim\"/>");
        }

        for (var i = 0; i < InternalsLockCabinPatch.CabinCount; i++)
        {
            var yA = stackY0 + i * InternalsLockCabinPatch.ModuleW;
            var yB = yA + InternalsLockCabinPatch.ModuleW;
            DimV(sb, xFore + 5, oy - yA * scale, xFore + 5, oy - yB * scale,
                i == 2 ? $"O/A {Nice(InternalsLockCabinPatch.ModuleW)}" : Nice(InternalsLockCabinPatch.ModuleW));
        }

        // Clear width on mid cabin
        var mid = cabins[cabins.Count / 2];
        var xMid = ShipX(ox, scale, L.Loa, (mid.Z0 + mid.Z1) * 0.5);
        DimV(sb, xMid + 4, oy - mid.Y0 * scale, xMid + 4, oy - mid.Y1 * scale,
            $"CLR {Nice(mid.Y1 - mid.Y0)}");

        // Cabin clear F–A
        var yFa = oy - stackY0 * scale + 5;
        DimH(sb, ShipX(ox, scale, L.Loa, c0.Z1), yFa, ShipX(ox, scale, L.Loa, c0.Z0), yFa,
            $"CAB CLR F–A {Nice(c0.Z1 - c0.Z0)}");

        // Corridor clear (port)
        var corr = L.Compartments.FirstOrDefault(c => c.Id == "CORR_P" && MatchesDeck(c, deck));
        if (corr is not null)
        {
            var zCorr = (corr.Z0 + corr.Z1) * 0.5;
            var xc = ShipX(ox, scale, L.Loa, zCorr);
            DimV(sb, xc - 6, oy - corr.Y0 * scale, xc - 6, oy - corr.Y1 * scale,
                $"CORR CLR {Nice(Math.Abs(corr.Y1 - corr.Y0))}");
        }

        // Service pack F–A (INF/GAL or STORE)
        Comp? svc = deck == 0
            ? L.Compartments.FirstOrDefault(c => c.Id == "INFIRMARY")
            : L.Compartments.FirstOrDefault(c => c.Id == "STORE_P1");
        if (svc is not null)
        {
            var ySvc = oy + stackY1 * scale + 5;
            var label = deck == 0 ? "INF/GAL F–A" : "STORE F–A";
            DimH(sb, ShipX(ox, scale, L.Loa, svc.Z1), ySvc, ShipX(ox, scale, L.Loa, svc.Z0), ySvc,
                $"{label} {Nice(svc.Z1 - svc.Z0)}");
        }

        // Stack overall
        DimV(sb, ShipX(ox, scale, L.Loa, cLast.Z1) - 8, oy - stackY0 * scale, ShipX(ox, scale, L.Loa, cLast.Z1) - 8,
            oy - stackY1 * scale, $"STACK {Nice(stackY1 - stackY0)}");

        _ = viewY;
        _ = viewH;
        _ = yDim;
    }

    /// <summary>Ghost Type C0n clear + with-walls envelopes over lock cabins.</summary>
    private static void AnnotateCabinC0nOverlay(StringBuilder sb, LockSnapshot L, int deck, double ox, double oy,
        double scale)
    {
        var prefix = deck == 0 ? "CREW_" : "PAX_";
        var cabins = L.Compartments
            .Where(c => c.Id is not null && c.Id.StartsWith(prefix, StringComparison.Ordinal) && MatchesDeck(c, deck))
            .OrderBy(c => c.Y0)
            .ToList();

        for (var i = 0; i < InternalsLockCabinPatch.CabinCount; i++)
        {
            var outer0 = -InternalsLockCabinPatch.Stack + i * InternalsLockCabinPatch.ModuleW;
            var outer1 = outer0 + InternalsLockCabinPatch.ModuleW;
            var clearY0 = outer0 + InternalsLockCabinPatch.WallT / 2;
            var clearY1 = outer1 - InternalsLockCabinPatch.WallT / 2;
            var z0 = InternalsLockCabinPatch.CabinClearZ0;
            var z1 = InternalsLockCabinPatch.CabinClearZ1;

            // Module O/A (with walls)
            DrawOverlayRect(sb, L, ox, oy, scale, outer0, outer1, z0 - InternalsLockCabinPatch.WallT / 2,
                z1 + InternalsLockCabinPatch.WallT / 2, "expw");
            // Clear cell
            DrawOverlayRect(sb, L, ox, oy, scale, clearY0, clearY1, z0, z1, "exp");
        }

        if (cabins.Count > 0)
        {
            var mid = cabins[cabins.Count / 2];
            var cx = ShipX(ox, scale, L.Loa, (mid.Z0 + mid.Z1) * 0.5);
            var cy = oy - (mid.Y0 + mid.Y1) * 0.5 * scale;
            sb.Append(
                $"<text x=\"{F(cx)}\" y=\"{F(cy - 3)}\" class=\"expt\" text-anchor=\"middle\">C0n CLR {Nice(InternalsLockCabinPatch.ClearW)}×{Nice(InternalsLockCabinPatch.ClearD)}</text>");
            sb.Append(
                $"<text x=\"{F(cx)}\" y=\"{F(cy + 5)}\" class=\"expwt\" text-anchor=\"middle\">MOD O/A {Nice(InternalsLockCabinPatch.ModuleW)} W/WALLS</text>");
        }

        // Expected service fore edge (leftover → INF/GAL/STORE)
        var zMed0 = InternalsLockCabinPatch.MedClearZ0;
        var zMed1 = InternalsLockCabinPatch.MedClearZ1;
        DrawOverlayRect(sb, L, ox, oy, scale, -InternalsLockCabinPatch.Stack + InternalsLockCabinPatch.WallT / 2,
            InternalsLockCabinPatch.Stack - InternalsLockCabinPatch.WallT / 2, zMed0, zMed1, "exps");
        var xs = ShipX(ox, scale, L.Loa, (zMed0 + zMed1) * 0.5);
        var svcLabel = deck == 0 ? "INF+GAL EXT" : "STORE EXT";
        sb.Append(
            $"<text x=\"{F(xs)}\" y=\"{F(oy + 2)}\" class=\"expt\" text-anchor=\"middle\">{Esc(svcLabel)}</text>");
    }

    private static void DrawOverlayRect(StringBuilder sb, LockSnapshot L, double ox, double oy, double scale,
        double y0, double y1, double z0, double z1, string cls)
    {
        var x0 = ShipX(ox, scale, L.Loa, z1);
        var x1 = ShipX(ox, scale, L.Loa, z0);
        var py0 = oy - y1 * scale;
        var py1 = oy - y0 * scale;
        sb.Append(
            $"<rect x=\"{F(Math.Min(x0, x1))}\" y=\"{F(Math.Min(py0, py1))}\" width=\"{F(Math.Abs(x1 - x0))}\" height=\"{F(Math.Abs(py1 - py0))}\" class=\"{cls}\"/>");
    }

    private static void DrawSpaceFootprint(StringBuilder sb, LockSnapshot L, Comp c, int deck, double ox, double oy, double scale)
    {
        var cls = c.Id is not null && c.Id.StartsWith("CORR", StringComparison.Ordinal) ? "corr"
            : c.Id is not null && c.Id.StartsWith("AIRLOCK", StringComparison.Ordinal) ? "air"
            : "space";

        // Prefer lock planRing (fore taper); else AABB clipped to hull beam stations.
        var generated = L.Generated.Entities.FirstOrDefault(e => e.Kind == "space" && e.Name == c.Id && (e.Level == deck || c.DeckTag is "atrium" or "cargo"));
        var ring = generated?.Points is { Count: >= 3 } points
            ? points.Select(p => (Y: (double)p[0], Z: L.Loa * 0.5 - p[2])).ToList()
            : throw new InvalidOperationException($"No generated plan geometry for {c.Id} on deck {deck}.");
        if (ring.Count >= 3)
        {
            var d = new StringBuilder("M");
            for (var i = 0; i < ring.Count; i++)
            {
                var (yy, zz) = ring[i];
                d.Append(i == 0 ? " " : " L ");
                d.Append($"{F(ShipX(ox, scale, L.Loa, zz))},{F(oy - yy * scale)}");
            }

            d.Append(" Z");
            sb.Append($"<path d=\"{d}\" class=\"{cls}\"/>");
        }
        else
        {
            var x0 = ShipX(ox, scale, L.Loa, c.Z1);
            var x1 = ShipX(ox, scale, L.Loa, c.Z0);
            var y0 = oy - c.Y1 * scale;
            var y1 = oy - c.Y0 * scale;
            sb.Append(
                $"<rect x=\"{F(Math.Min(x0, x1))}\" y=\"{F(Math.Min(y0, y1))}\" width=\"{F(Math.Abs(x1 - x0))}\" height=\"{F(Math.Abs(y1 - y0))}\" class=\"{cls}\"/>");
        }

        double cx;
        double cy;
        if (ring.Count >= 3)
        {
            cx = ring.Average(p => ShipX(ox, scale, L.Loa, p.Z));
            cy = ring.Average(p => oy - p.Y * scale);
        }
        else
        {
            cx = ShipX(ox, scale, L.Loa, (c.Z0 + c.Z1) * 0.5);
            cy = oy - (c.Y0 + c.Y1) * 0.5 * scale;
        }

        if (c.Id is not null && ShouldLabel(c.Id))
        {
            sb.Append($"<text x=\"{F(cx)}\" y=\"{F(cy + 1)}\" class=\"room\" text-anchor=\"middle\">{Esc(ShortId(c.Id))}</text>");
            var spanZ = Math.Abs(c.Z1 - c.Z0) * scale;
            var spanY = Math.Abs(c.Y1 - c.Y0) * scale;
            if (spanZ >= 18 && spanY >= 10 && ShowRoomSize(c.Id))
            {
                sb.Append(
                    $"<text x=\"{F(cx)}\" y=\"{F(cy + 5)}\" class=\"size\" text-anchor=\"middle\">{Nice(Math.Abs(c.Z1 - c.Z0))}×{Nice(Math.Abs(c.Y1 - c.Y0))}</text>");
            }
        }
    }

    private static List<(double Y, double Z)> BuildHullClippedRing(Comp c, LockSnapshot L, int samples = 16)
    {
        var ring = new List<(double Y, double Z)>(samples * 2 + 2);
        var z0 = Math.Min(c.Z0, c.Z1);
        var z1 = Math.Max(c.Z0, c.Z1);
        for (var i = 0; i <= samples; i++)
        {
            var z = z0 + (z1 - z0) * i / samples;
            var hb = HullHalfBeamAt(L, z);
            var yHi = Math.Min(c.Y1, hb);
            var yLo = Math.Max(c.Y0, -hb);
            if (yHi < yLo)
                yHi = yLo = Math.Clamp(0, c.Y0, c.Y1);
            ring.Add((yHi, z));
        }

        for (var i = samples; i >= 0; i--)
        {
            var z = z0 + (z1 - z0) * i / samples;
            var hb = HullHalfBeamAt(L, z);
            var yHi = Math.Min(c.Y1, hb);
            var yLo = Math.Max(c.Y0, -hb);
            if (yHi < yLo)
                yHi = yLo = Math.Clamp(0, c.Y0, c.Y1);
            ring.Add((yLo, z));
        }

        return ring;
    }

    private static bool ShouldLabel(string id) =>
        id.Length <= 12
        || id is "BRIDGE" or "INFIRMARY" or "GALLEY" or "CROSSING" or "LOUNGE" or "UTILITY_M1"
            or "STORE_P1" or "HOLD" or "ENG" or "CREW" or "FUEL" or "ACCESS"
        || id.StartsWith("CABIN", StringComparison.Ordinal)
        || id.StartsWith("CREW_", StringComparison.Ordinal)
        || id.StartsWith("PAX_", StringComparison.Ordinal)
        || id.StartsWith("VEST_", StringComparison.Ordinal)
        || id.StartsWith("CORR", StringComparison.Ordinal)
        || id.StartsWith("AIRLOCK", StringComparison.Ordinal)
        || id.StartsWith("STAIRS", StringComparison.Ordinal)
        || id.StartsWith("ELEV", StringComparison.Ordinal);

    private static void DrawHatchOnBulkhead(StringBuilder sb, LockSnapshot lockDoc, Hatch hch, double ox, double oy, double scale)
    {
        var hx = ShipX(ox, scale, lockDoc.Loa, hch.Z);
        var hy = oy - hch.Y * scale;
        var half = Math.Max(0.8, hch.ClearW * scale * 0.5);
        var t = Math.Max(0.55, 0.18 * scale);
        var n = hch.Normal ?? "";

        double rx, ry, ww, hh;
        if (n.Contains('Y', StringComparison.OrdinalIgnoreCase))
        {
            rx = hx - half;
            ry = hy - t;
            ww = half * 2;
            hh = t * 2;
        }
        else
        {
            rx = hx - t;
            ry = hy - half;
            ww = t * 2;
            hh = half * 2;
        }

        sb.Append($"<rect x=\"{F(rx)}\" y=\"{F(ry)}\" width=\"{F(ww)}\" height=\"{F(hh)}\" class=\"hatch\"/>");
        if (hch.Id is not null && hch.Id.Length <= 10)
            sb.Append($"<text x=\"{F(hx + 1.2)}\" y=\"{F(hy - 1.2)}\" class=\"anno\">{Esc(hch.Id)}</text>");
    }

    private static double HoldSectionStation(LockSnapshot L)
    {
        var pack = L.Generated.Entities.FirstOrDefault(e => e.Name == "C40-c0-t0" && e.Points is { Count: 2 });
        if (pack?.Points is { Count: 2 } p)
            return L.Loa * 0.5 - p[0][2];
        var hold = L.Compartments.FirstOrDefault(c => c.Id == "HOLD");
        return hold is null ? 54.0 : (hold.Z0 + hold.Z1) * 0.5;
    }

    private static void DrawHoldCargoPlan(StringBuilder sb, LockSnapshot L, double ox, double oy, double scale)
    {
        foreach (var box in L.Generated.Entities.Where(e => e.Kind == "box" && e.Name is not null
                     && e.Name.StartsWith("C40-c", StringComparison.Ordinal)
                     && e.Name.EndsWith("-t0", StringComparison.Ordinal)
                     && e.Points is { Count: 2 }))
        {
            var c = box.Points![0];
            var r = box.Points[1];
            var left = ox + (L.Loa * 0.5 + c[2] - r[2]) * scale;
            var top = oy - (c[0] + r[0]) * scale;
            sb.Append($"<rect data-c40='{Esc(box.Name!)}' x='{F(left)}' y='{F(top)}' width='{F(2 * r[2] * scale)}' height='{F(2 * r[0] * scale)}' fill='#eef3f6' stroke='#305164' stroke-width='0.28'/>");
        }
    }

    private static void DrawHoldCargoSection(StringBuilder sb, LockSnapshot L, double zStem, double ox, double oy, double scale)
    {
        var at = L.Loa * 0.5 - zStem;
        foreach (var box in L.Generated.Entities.Where(e => e.Kind == "box" && e.Name is not null
                     && e.Name.StartsWith("C40-c", StringComparison.Ordinal)
                     && e.Points is { Count: 2 }))
        {
            var c = box.Points![0];
            var r = box.Points[1];
            if (at < c[2] - r[2] - 0.02 || at > c[2] + r[2] + 0.02)
                continue;
            sb.Append($"<rect data-c40='{Esc(box.Name!)}' x='{F(ox - (c[0] + r[0]) * scale)}' y='{F(oy - (c[1] + r[1]) * scale)}' width='{F(2 * r[0] * scale)}' height='{F(2 * r[1] * scale)}' fill='#d9e3ea' stroke='#305164' stroke-width='0.28'/>");
        }
    }

    private static void DrawHoldPlan(StringBuilder sb, LockSnapshot L, double x, double y, double w, double h,
        out double scale)
    {
        var hold = L.Hold;
        var plan = L.Generated.Entities.First(e => e.Kind == "space" && e.Name == "HOLD").Points!;
        var zMin = plan.Min(p => p[2]);
        var zMax = plan.Max(p => p[2]);
        var xMin = plan.Min(p => p[0]);
        var xMax = plan.Max(p => p[0]);
        var modelL = (zMax - zMin) + hold.ApronD;
        var modelW = xMax - xMin;
        scale = FitScale(w, h, modelL, modelW, 28, 24);
        var s = scale;
        var left = x + (w - modelL * s) * 0.5;
        var ox = left - (L.Loa * 0.5 + zMin - hold.ApronD) * s;
        var oy = y + h * 0.5;
        double PageX(double vesselZ) => ShipX(ox, s, L.Loa, L.Loa * 0.5 - vesselZ);
        var outline = string.Join(" L ", plan.Select(p =>
            $"{F(PageX(p[2]))},{F(oy - p[0] * s)}"));
        sb.Append($"<path d='M {outline} Z' class='ol' fill='none'/>");

        var aftZ = zMin;
        var leafX0 = PageX(aftZ);
        var leafX1 = PageX(aftZ - hold.ApronD);
        sb.Append($"<rect x='{F(Math.Min(leafX0, leafX1))}' y='{F(oy - hold.DoorW * s / 2)}' width='{F(Math.Abs(leafX1 - leafX0))}' height='{F(hold.DoorW * s)}' stroke='#165d89' stroke-dasharray='3 1' fill='none'/>");
        sb.Append($"<text x='{F((leafX0 + leafX1) * 0.5)}' y='{F(oy)}' class='room' text-anchor='middle'>{(Session.CalypsoInputs.Crown ? "LEAF" : "APRON")} {Nice(hold.ApronD)}</text>");

        foreach (var box in L.Generated.Entities.Where(e => e.Kind == "box" && e.Name is not null && e.Name.StartsWith("C40-c", StringComparison.Ordinal) && e.Name.EndsWith("-t0", StringComparison.Ordinal) && e.Points is { Count: 2 }))
        {
            var c = box.Points![0];
            var r = box.Points[1];
            var x0 = PageX(c[2] + r[2]);
            var x1 = PageX(c[2] - r[2]);
            sb.Append($"<rect data-c40='{Esc(box.Name!)}' x='{F(Math.Min(x0, x1))}' y='{F(oy - (c[0] + r[0]) * s)}' width='{F(Math.Abs(x1 - x0))}' height='{F(2 * r[0] * s)}' fill='#eef3f6' stroke='#305164' stroke-width='0.28'/>");
        }

        var holdCx = PageX((zMin + zMax) * 0.5);
        sb.Append($"<text x='{F(holdCx)}' y='{F(oy + 1)}' class='room' text-anchor='middle'>C40 × {L.C40Columns} × {L.C40Tiers}</text>");
        DimH(sb, PageX(zMax), oy - xMin * s + 7, PageX(zMin), oy - xMin * s + 7,
            $"HOLD {Nice(zMax - zMin)}");
        DimV(sb, Math.Min(leafX0, leafX1) - 8, oy - xMax * s, Math.Min(leafX0, leafX1) - 8, oy - xMin * s,
            $"W {Nice(modelW)}");
        DimH(sb, Math.Min(leafX0, leafX1), oy - hold.DoorW * s / 2 - 6, Math.Max(leafX0, leafX1),
            oy - hold.DoorW * s / 2 - 6, $"DOOR {Nice(hold.DoorW)}");
    }

    private static void DrawTransverseSection(
        StringBuilder sb, LockSnapshot L, double zStem,
        IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches,
        double x, double y, double w, double h)
    {
        var hb = HullHalfBeamAt(L, zStem);
        LockDraftGeometry.SampleLoftUpRange(L.Loft, zStem, L.Oah, out var upMin, out var upMax);
        if (hb < 0.5)
            hb = L.Beam * 0.5;
        if (upMax <= upMin + 0.5)
        {
            upMin = 0;
            upMax = L.Oah;
        }

        var minUp = L.Loft.SelectMany(p => p.Verts).Min(v => v.Up);
        var spanUp = Math.Max(L.Oah, upMax - Math.Min(upMin, minUp));
        var scale = FitScale(w, h, Math.Max(L.Beam, hb * 2), spanUp, 22, 20);
        var ox = x + w * 0.5;
        var oy = y + (h + spanUp * scale) * 0.5 + minUp * scale;

        var top = oy - upMax * scale;
        var bot = oy - upMin * scale;
        var contour = LockDraftGeometry.StationVertsAt(L.Loft,zStem);
        var hullPath = string.Join(" L ",contour.Select(v=>$"{F(ox-v.Y*scale)},{F(oy-v.Up*scale)}"));
        var clip = $"section-{F(x)}-{F(y)}".Replace('.', '-');
        sb.Append($"<defs><clipPath id='{clip}'><path d='M {hullPath} Z'/></clipPath></defs>");
        sb.Append($"<path data-station='{F(zStem)}' d='M {hullPath} Z' class='ol' fill='none'/>");
        sb.Append($"<g clip-path='url(#{clip})'>");
        CenterLine(sb, ox, top, ox, bot);

        // Deck plate tops
        foreach (var (name, deckNum, lockUp) in new[] { ("−1", -1, L.DkM1), ("0", 0, L.Dk0), ("+1", 1, L.Dk1) })
        {
            var up = CadJsonStructureQuery.PlateTopForDeck(sandwiches, deckNum) ?? lockUp;
            if (up < upMin - 0.05 || up > upMax + 0.05)
                continue;
            if (Session.CalypsoInputs.Crown && zStem>=L.Compartments.Single(c=>c.Id=="HOLD").Z0 && deckNum>=0)
            {
                foreach(var plate in L.Generated.Entities.Where(e=>e.Name!.StartsWith("cargo-catwalk-") &&
                    e.Points is {Count:2} && e.Level==deckNum && e.Kind=="box"))
                {
                    var p=plate.Points!;
                    if(Math.Abs(p[0][1]+p[1][1]-up)>.001 || Math.Abs(L.Loa/2-zStem-p[0][2])>p[1][2])continue;
                    sb.Append($"<line x1='{F(ox-(p[0][0]+p[1][0])*scale)}' y1='{F(oy-up*scale)}' x2='{F(ox-(p[0][0]-p[1][0])*scale)}' y2='{F(oy-up*scale)}' class='bh'/>");
                }
                continue;
            }
            var yy = oy - up * scale;
            sb.Append(
                $"<line x1=\"{F(ox - hb * scale)}\" y1=\"{F(yy)}\" x2=\"{F(ox + hb * scale)}\" y2=\"{F(yy)}\" class=\"thin\"/>");
            sb.Append($"</g><text x=\"{F(ox + hb * scale + 2)}\" y=\"{F(yy + 1)}\" class=\"anno\">DK {name}</text><g clip-path=\"url(#{clip})\">");
        }

        // Intersect each generated footprint, including all repeated deck instances.
        foreach (var room in L.Generated.Entities.Where(e=>e.Kind=="space" && e.Points is { Count: >= 3 }))
        {
            if(room.Name=="HOLD" && room.MeshVertices is {Count:>0} verts)
            {
                var profiles=verts.GroupBy(p=>L.Loa/2-p[2]).OrderBy(g=>g.Key).ToArray();
                for(int n=1;n<profiles.Length;n++)
                {
                    var a=profiles[n-1];var b=profiles[n];
                    if(zStem<a.Key || zStem>b.Key)continue;
                    double fraction=(zStem-a.Key)/(b.Key-a.Key);
                    var pts = a.Zip(b, (p, q) => (X: p[0] + fraction * (q[0] - p[0]), Up: p[1] + fraction * (q[1] - p[1]))).ToArray();
                    sb.Append($"<polygon data-iml='hold' points='{string.Join(" ", pts.Select(p => $"{F(ox - p.X * scale)},{F(oy - p.Up * scale)}"))}' fill='#f3f7f4' stroke='#146455' stroke-width='.55'/>");
                    var hx = pts.Average(p => ox - p.X * scale);
                    var hy = pts.Average(p => oy - p.Up * scale);
                    sb.Append($"<text x='{F(hx)}' y='{F(hy)}' class='room' text-anchor='middle'>HOLD</text>");
                    break;
                }
                continue;
            }
            var ring = room.Points!;
            var at = L.Loa/2-zStem;
            var cuts = new List<double>();
            for (int i=0;i<ring.Count;i++)
            {
                var a=ring[i];
                var b=ring[(i+1)%ring.Count];
                if ((a[2]>at)==(b[2]>at)) continue;
                cuts.Add(a[0]+(at-a[2])*(b[0]-a[0])/(b[2]-a[2]));
            }
            cuts.Sort();
            for (int i=1;i<cuts.Count;i+=2)
            {
                var u0=ring[0][1];
                var u1=room.Name=="LOUNGE" ? upMax : u0+room.Height;
                var cls=room.Name?.StartsWith("CORR")==true ? "corr" : "space";
                sb.Append($"<rect x='{F(ox-cuts[i]*scale)}' y='{F(oy-u1*scale)}' width='{F((cuts[i]-cuts[i-1])*scale)}' height='{F((u1-u0)*scale)}' class='{cls}'/>");
                var cutW = (cuts[i] - cuts[i - 1]) * scale;
                if (room.Name is not null && cutW >= 8 && (u1 - u0) * scale >= 6)
                {
                    var lx = ox - (cuts[i] + cuts[i - 1]) * 0.5 * scale;
                    var ly = oy - (u0 + u1) * 0.5 * scale;
                    sb.Append($"<text x='{F(lx)}' y='{F(ly)}' class='room' text-anchor='middle'>{Esc(ShortId(room.Name))}</text>");
                }
            }
        }
        DrawHoldCargoSection(sb, L, zStem, ox, oy, scale);
        foreach(var opening in L.Generated.Entities.Where(e=>e.Kind=="opening" && e.Footprint is {Count:>=3} && e.Height>0))
        {
            var fp=opening.Footprint!;
            if(fp.Min(p=>p[2])>L.Loa/2-zStem || fp.Max(p=>p[2])<L.Loa/2-zStem) continue;
            var left=ox-fp.Max(p=>p[0])*scale;
            var width=(fp.Max(p=>p[0])-fp.Min(p=>p[0]))*scale;
            sb.Append($"<rect x='{F(left)}' y='{F(oy-(fp[0][1]+opening.Height)*scale)}' width='{F(width)}' height='{F(opening.Height*scale)}' class='hatch'/>");
        }
        // Passage tracks (CORR inner/outer) as vertical guides
        foreach (var yFace in new[]
                 {
                     -InternalsLockCorridorPatch.CorrOuter, -InternalsLockCorridorPatch.CorrInner,
                     InternalsLockCorridorPatch.CorrInner, InternalsLockCorridorPatch.CorrOuter,
                 })
        {
            if (Math.Abs(yFace) > hb)
                continue;
            var sx = ox - yFace * scale;
            sb.Append(
                $"<line x1=\"{F(sx)}\" y1=\"{F(top)}\" x2=\"{F(sx)}\" y2=\"{F(bot)}\" class=\"bh\"/>");
        }

        sb.Append("</g>");
        sb.Append($"<text x=\"{F(ox - hb * scale)}\" y=\"{F(y + 8)}\" class=\"anno\">STBD</text>");
        sb.Append($"<text x=\"{F(ox + hb * scale)}\" y=\"{F(y + 8)}\" class=\"anno\" text-anchor=\"end\">PORT</text>");
        DimH(sb, ox - hb * scale, bot + 6, ox + hb * scale, bot + 6, $"B {Nice(hb * 2)}");
        DimV(sb, ox + hb * scale + 7, bot, ox + hb * scale + 7, top, $"H {Nice(upMax - upMin)}");
    }

    private static void DrawOpeningElevation(
        StringBuilder sb, double x, double y, double clearW, double clearH, string label)
    {
        const double px = 28; // px per metre for schematic
        var ww = clearW * px;
        var hh = clearH * px;
        sb.Append($"<rect x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(ww)}\" height=\"{F(hh)}\" class=\"hatch\"/>");
        sb.Append($"<text x=\"{F(x + ww * 0.5)}\" y=\"{F(y + hh + 8)}\" class=\"anno\" text-anchor=\"middle\">{Esc(label)}</text>");
        DimH(sb, x, y + hh + 14, x + ww, y + hh + 14, Nice(clearW));
        DimV(sb, x + ww + 6, y + hh, x + ww + 6, y, Nice(clearH));
    }

    private static void HighlightCorrTracks(
        StringBuilder sb, LockSnapshot L, double x, double y, double w, double h)
    {
        const double scale = 5;
        var ox = x + (w - L.Loa * scale) * 0.5;
        var oy = y + h * 0.5;
        if (L.CorrZ1 <= L.CorrZ0)
            return;
        var x0 = ShipX(ox, scale, L.Loa, L.CorrZ1);
        var x1 = ShipX(ox, scale, L.Loa, L.CorrZ0);
        foreach (var (y0, y1) in new[]
                 {
                     (-InternalsLockCorridorPatch.CorrOuter, -InternalsLockCorridorPatch.CorrInner),
                     (InternalsLockCorridorPatch.CorrInner, InternalsLockCorridorPatch.CorrOuter),
                 })
        {
            var py0 = oy - y1 * scale;
            var py1 = oy - y0 * scale;
            sb.Append(
                $"<rect x=\"{F(Math.Min(x0, x1))}\" y=\"{F(Math.Min(py0, py1))}\" width=\"{F(Math.Abs(x1 - x0))}\" height=\"{F(Math.Abs(py1 - py0))}\" class=\"exps\"/>");
        }
    }

    private static string DeckLabel(int deck) => deck switch
    {
        -1 => "−1",
        1 => "+1",
        _ => "0",
    };

    private static void HatchTable(StringBuilder sb, LockSnapshot L, double x, double y, double w, double maxH,
        int maxRows = 0)
    {
        var cols = new[] { 0.16, 0.04, 0.22, 0.10, 0.36, 0.06, 0.06 }; // fractions of w
        var headers = new[] { "ID", "DK", "FROM → TO", "CLEAR", "FACE / MECHANISM / NORMAL / SEAT TOWARD", "Y", "Z" };
        var rowH = 5.2;
        var byHeight = (int)((maxH - 12) / rowH) - 1;
        var n = Math.Min(L.Hatches.Count, maxRows > 0 ? Math.Min(maxRows, byHeight) : byHeight);

        sb.Append($"<text x=\"{F(x)}\" y=\"{F(y)}\" class=\"view\">HATCH OPENING SCHEDULE</text>");
        var hy = y + 6;
        double cx = x;
        for (var i = 0; i < headers.Length; i++)
        {
            sb.Append($"<rect x=\"{F(cx)}\" y=\"{F(hy)}\" width=\"{F(w * cols[i])}\" height=\"{F(rowH)}\" class=\"tbl-h\"/>");
            sb.Append(
                $"<text x=\"{F(cx + 1.5)}\" y=\"{F(hy + rowH - 1.4)}\" class=\"tbl\">{headers[i]}</text>");
            cx += w * cols[i];
        }

        for (var r = 0; r < n; r++)
        {
            var h = L.Hatches[r];
            var ry = hy + (r + 1) * rowH;
            cx = x;
            var face=h.Faces ?? "";
            var p=L.Generated.Entities.FirstOrDefault(e=>e.Kind=="opening" && e.Name==h.Id)?.Properties;
            if(p!=null && p.TryGetValue("mechanism",out var mechanism))
                face=$"{mechanism} / {p["leafState"]} / {p["seatToward"]}";
            var cells = new[]
            {
                h.Id ?? "",
                h.Deck.ToString(CultureInfo.InvariantCulture),
                $"{h.From} → {h.To}",
                $"{Nice(h.ClearW)}×{Nice(h.ClearH)}",
                face,
                Nice(h.Y),
                Nice(h.Z),
            };
            for (var i = 0; i < cells.Length; i++)
            {
                sb.Append($"<rect x=\"{F(cx)}\" y=\"{F(ry)}\" width=\"{F(w * cols[i])}\" height=\"{F(rowH)}\" class=\"tbl-c\"/>");
                sb.Append(
                    $"<text x=\"{F(cx + 1.2)}\" y=\"{F(ry + rowH - 1.4)}\" class=\"tbl\">{Esc(Trim(cells[i], (int)(w * cols[i] / 1.7)))}</text>");
                cx += w * cols[i];
            }
        }

        if (Session.CalypsoInputs.UsesArr002)
        {
            var lines=new[]{
                "Pressure capsule and independent closing spring. Positive dogs retain reverse load. Equalize, inspect and rearm manually.",
                "D1 secured. D1-D3 slide on opposed guides. Sills 15 mm. Manual equalization. Two reserves below each bench.",
                "Docked transfer through sealed tunnel. Authorized EVA pump-down is separate from uncontrolled pressure loss."
            };
            for(int i=0;i<lines.Length;i++)
                sb.Append($"<text x='{F(x)}' y='{F(hy+(n+2+i)*rowH)}' class='anno'>{lines[i]}</text>");
        }
        if (L.Hatches.Count > n)
            sb.Append(
                $"<text x=\"{F(x)}\" y=\"{F(hy + (n + 1.6) * rowH)}\" class=\"anno\">… {L.Hatches.Count - n} ADDITIONAL OPENINGS IN LOCK JSON</text>");
    }

    // ─── Sheet chrome (ISO 5457 / 7200) ───────────────────────────────────────

    private static void BeginSvg(StringBuilder sb, string dwg, string title, LockSnapshot L)
    {
        sb.AppendLine($"<!-- {dwg} Rev {L.Revision} · {title} · LOA {L.Loa} -->");
        sb.AppendLine(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {F(SheetW)} {F(SheetH)}\" width=\"100%\" role=\"img\" aria-label=\"{Esc(dwg)} {Esc(title)}\">");
        sb.AppendLine("""
<style>
  .sheet { fill: #f7f4ea; }
  .frame { fill: none; stroke: #1a1a1a; stroke-width: 0.7; }
  .border { fill: none; stroke: #1a1a1a; stroke-width: 0.35; }
  .ol { stroke: #111; stroke-width: 0.5; fill: none; }
  .thin { stroke: #333; stroke-width: 0.18; fill: none; }
  .cl { stroke: #222; stroke-width: 0.25; stroke-dasharray: 8 1.5 1.2 1.5; fill: none; }
  .space { fill: #fff; stroke: #111; stroke-width: 0.28; }
  .corr { fill: #f0f3f6; stroke: #111; stroke-width: 0.32; }
  .air { fill: #e8eef5; stroke: #111; stroke-width: 0.28; }
  .bh { stroke: #666; stroke-width: 0.22; stroke-dasharray: 2.5 1.2; fill: none; }
  .hatch { fill: #fff; stroke: #0a3d8f; stroke-width: 0.4; }
  .dim { stroke: #222; stroke-width: 0.15; fill: none; }
  .dimt { font: 3.1px "IBM Plex Mono", Consolas, "Liberation Mono", monospace; fill: #111; }
  .room { font: 3.3px "IBM Plex Mono", Consolas, monospace; fill: #111; }
  .size { font: 2.5px "IBM Plex Mono", Consolas, monospace; fill: #333; }
  .anno { font: 2.7px "IBM Plex Mono", Consolas, monospace; fill: #333; }
  .view { font: 4.0px "IBM Plex Mono", Consolas, monospace; fill: #111; font-weight: 600; letter-spacing: 0.04em; }
  .tb { fill: #f7f4ea; stroke: #111; stroke-width: 0.35; }
  .tbl { font: 2.3px "IBM Plex Mono", Consolas, monospace; fill: #111; }
  .tbl-h { fill: #e6e2d6; stroke: #111; stroke-width: 0.2; }
  .tbl-c { fill: #fff; stroke: #111; stroke-width: 0.15; }
  .zone { font: 2.2px "IBM Plex Mono", Consolas, monospace; fill: #555; }
  .note { font: 2.5px "IBM Plex Mono", Consolas, monospace; fill: #111; }
  .exp { fill: none; stroke: #0a6b3c; stroke-width: 0.45; stroke-dasharray: 2.2 1.2; }
  .expw { fill: none; stroke: #a65b12; stroke-width: 0.35; stroke-dasharray: 1.6 1.1; }
  .exps { fill: rgba(10,107,60,0.06); stroke: #0a6b3c; stroke-width: 0.3; stroke-dasharray: 3 1.5; }
  .expt { font: 2.3px "IBM Plex Mono", Consolas, monospace; fill: #0a6b3c; }
  .expwt { font: 2.2px "IBM Plex Mono", Consolas, monospace; fill: #a65b12; }
</style>
""");
        sb.AppendLine($"<rect class=\"sheet\" width=\"{F(SheetW)}\" height=\"{F(SheetH)}\"/>");
    }

    private static void EndSvg(StringBuilder sb) => sb.AppendLine("</svg>");

    private static void SheetChrome(StringBuilder sb, string number, string title, string subtitle, string scale,
        LockSnapshot L)
    {
        // Outer trim edge (visual)
        sb.AppendLine($"<rect x=\"0.5\" y=\"0.5\" width=\"{F(SheetW - 1)}\" height=\"{F(SheetH - 1)}\" class=\"border\"/>");
        // Drawing frame
        sb.AppendLine(
            $"<rect x=\"{F(FrameX)}\" y=\"{F(FrameY)}\" width=\"{F(FrameW)}\" height=\"{F(FrameH)}\" class=\"frame\"/>");

        // Centring marks (ISO 5457)
        var midX = SheetW * 0.5;
        var midY = SheetH * 0.5;
        sb.AppendLine($"<line x1=\"{F(midX)}\" y1=\"0\" x2=\"{F(midX)}\" y2=\"{F(Border - 1)}\" class=\"thin\"/>");
        sb.AppendLine(
            $"<line x1=\"{F(midX)}\" y1=\"{F(SheetH - Border + 1)}\" x2=\"{F(midX)}\" y2=\"{F(SheetH)}\" class=\"thin\"/>");
        sb.AppendLine($"<line x1=\"0\" y1=\"{F(midY)}\" x2=\"{F(BorderL - 1)}\" y2=\"{F(midY)}\" class=\"thin\"/>");
        sb.AppendLine(
            $"<line x1=\"{F(SheetW - Border + 1)}\" y1=\"{F(midY)}\" x2=\"{F(SheetW)}\" y2=\"{F(midY)}\" class=\"thin\"/>");

        // Zone grid letters/numbers in border
        var zonesX = 8;
        var zonesY = 6;
        for (var i = 0; i < zonesX; i++)
        {
            var zx = FrameX + (i + 0.5) * (FrameW / zonesX);
            var letter = (char)('A' + i);
            sb.AppendLine($"<text x=\"{F(zx)}\" y=\"{F(Border - 2.5)}\" class=\"zone\" text-anchor=\"middle\">{letter}</text>");
            sb.AppendLine(
                $"<text x=\"{F(zx)}\" y=\"{F(SheetH - 2.5)}\" class=\"zone\" text-anchor=\"middle\">{letter}</text>");
        }

        for (var i = 0; i < zonesY; i++)
        {
            var zy = FrameY + (i + 0.5) * (FrameH / zonesY);
            sb.AppendLine($"<text x=\"{F(BorderL - 4)}\" y=\"{F(zy + 1)}\" class=\"zone\" text-anchor=\"middle\">{i + 1}</text>");
            sb.AppendLine(
                $"<text x=\"{F(SheetW - Border + 4)}\" y=\"{F(zy + 1)}\" class=\"zone\" text-anchor=\"middle\">{i + 1}</text>");
        }

        // Title block (bottom-right)
        var tx = FrameX + FrameW - TbW;
        var ty = FrameY + FrameH - TbH;
        sb.AppendLine($"<rect x=\"{F(tx)}\" y=\"{F(ty)}\" width=\"{F(TbW)}\" height=\"{F(TbH)}\" class=\"tb\"/>");
        // Internal grid
        sb.AppendLine($"<line x1=\"{F(tx)}\" y1=\"{F(ty + 14)}\" x2=\"{F(tx + TbW)}\" y2=\"{F(ty + 14)}\" class=\"thin\"/>");
        sb.AppendLine($"<line x1=\"{F(tx)}\" y1=\"{F(ty + 28)}\" x2=\"{F(tx + TbW)}\" y2=\"{F(ty + 28)}\" class=\"thin\"/>");
        sb.AppendLine($"<line x1=\"{F(tx)}\" y1=\"{F(ty + 42)}\" x2=\"{F(tx + TbW)}\" y2=\"{F(ty + 42)}\" class=\"thin\"/>");
        sb.AppendLine($"<line x1=\"{F(tx + 110)}\" y1=\"{F(ty)}\" x2=\"{F(tx + 110)}\" y2=\"{F(ty + TbH)}\" class=\"thin\"/>");
        sb.AppendLine($"<line x1=\"{F(tx + 145)}\" y1=\"{F(ty + 14)}\" x2=\"{F(tx + 145)}\" y2=\"{F(ty + TbH)}\" class=\"thin\"/>");

        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 5)}\" class=\"anno\">OWNER / DESIGN</text>");
        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 11)}\" class=\"view\">NOVOLIS · CALYPSO</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 5)}\" class=\"anno\">DWG NO.</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 11)}\" class=\"view\">{Esc(number)}</text>");

        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 19)}\" class=\"anno\">TITLE</text>");
        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 25)}\" class=\"view\">{Esc(title)}</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 19)}\" class=\"anno\">REV</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 25)}\" class=\"view\">{L.Revision}</text>");
        sb.AppendLine($"<text x=\"{F(tx + 147)}\" y=\"{F(ty + 19)}\" class=\"anno\">SCALE</text>");
        sb.AppendLine($"<text x=\"{F(tx + 147)}\" y=\"{F(ty + 25)}\" class=\"view\">{Esc(scale)}</text>");

        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 33)}\" class=\"anno\">SUBTITLE</text>");
        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 39)}\" class=\"room\">{Esc(subtitle)}</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 33)}\" class=\"anno\">SHEET</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 39)}\" class=\"room\">A1 ISO 5457</text>");
        sb.AppendLine($"<text x=\"{F(tx + 147)}\" y=\"{F(ty + 33)}\" class=\"anno\">UNITS</text>");
        sb.AppendLine($"<text x=\"{F(tx + 147)}\" y=\"{F(ty + 39)}\" class=\"room\">m</text>");

        sb.AppendLine($"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 47)}\" class=\"anno\">ENVELOPE</text>");
        sb.AppendLine(
            $"<text x=\"{F(tx + 3)}\" y=\"{F(ty + 53)}\" class=\"room\">LOA {Nice(L.Loa)} · B {Nice(L.Beam)} · OAH {Nice(L.Oah)} · {Esc(L.Material)}</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 47)}\" class=\"anno\">REF</text>");
        sb.AppendLine($"<text x=\"{F(tx + 112)}\" y=\"{F(ty + 53)}\" class=\"room\">CAL-HULL-GA-001</text>");

        // Standard note under frame left of title block
        sb.AppendLine(
            $"<text x=\"{F(FrameX + 4)}\" y=\"{F(FrameY + FrameH - 2)}\" class=\"anno\">{StdNote}</text>");
    }

    private static void ViewLabel(StringBuilder sb, double x, double y, string text) =>
        sb.AppendLine($"<text x=\"{F(x)}\" y=\"{F(y)}\" class=\"view\">{Esc(text)}</text>");

    private static void ScaleCallout(StringBuilder sb, double x, double y, double pxPerM, string tag) =>
        sb.AppendLine(
            $"<text x=\"{F(x)}\" y=\"{F(y)}\" class=\"anno\">{Esc(tag)} · 1:{ScaleRatio(pxPerM)} · {F(pxPerM)} mm/m</text>");

    private static double FitScale(double viewW, double viewH, double modelW, double modelH, double padX, double padY)
    {
        var sx = modelW > 1e-6 ? (viewW - padX) / modelW : 1;
        var sy = modelH > 1e-6 ? (viewH - padY) / modelH : 1;
        return Math.Max(1.5, Math.Min(sx, sy));
    }

    private static int ScaleRatio(double mmPerM) =>
        mmPerM > 1e-6 ? Math.Max(1, (int)Math.Round(1000.0 / mmPerM)) : 1;

    private static bool ShowRoomSize(string id) =>
        id is "HOLD" or "ENG" or "BRIDGE" or "GALLEY" or "INFIRMARY" or "LOUNGE" or "ACCESS"
            or "CROSSING" or "CREW" or "FUEL" or "UTILITY_M1" or "STORE_P1"
        || id.StartsWith("CORR", StringComparison.Ordinal)
        || id.StartsWith("AIRLOCK", StringComparison.Ordinal)
        || id.StartsWith("STAIRS", StringComparison.Ordinal)
        || id.StartsWith("ELEV", StringComparison.Ordinal);

    private static void AnnotatePlanDims(StringBuilder sb, LockSnapshot L, double ox, double oy, double scale,
        double viewY, double viewH)
    {
        var yLoa = Math.Min(viewY + viewH - 8, oy + L.Beam * 0.5 * scale + 10);
        DimH(sb, ox, yLoa, ox + L.Loa * scale, yLoa, $"LOA {Nice(L.Loa)}");

        var zBeam = L.Loa * 0.5;
        var hb = HullHalfBeamAt(L, zBeam);
        if (hb < 0.5)
            hb = L.Beam * 0.5;
        var xBeam = ShipX(ox, scale, L.Loa, zBeam);
        DimV(sb, xBeam + hb * scale + 8, oy + hb * scale, xBeam + hb * scale + 8, oy - hb * scale,
            $"B {Nice(hb * 2)}");

        var ySta = oy - L.Beam * 0.5 * scale - 5;
        var lastLabelX = double.NegativeInfinity;
        foreach (var z in L.BhStations)
        {
            var sx = ShipX(ox, scale, L.Loa, z);
            sb.Append($"<line x1=\"{F(sx)}\" y1=\"{F(ySta - 1.5)}\" x2=\"{F(sx)}\" y2=\"{F(ySta + 1.5)}\" class=\"dim\"/>");
            if (sx - lastLabelX < 16)
                continue;
            sb.Append($"<text x=\"{F(sx)}\" y=\"{F(ySta - 2.2)}\" class=\"anno\" text-anchor=\"middle\">{Nice(z)}</text>");
            lastLabelX = sx;
        }
    }

    private static void AnnotateProfileDims(
        StringBuilder sb, LockSnapshot L, IReadOnlyList<CadJsonStructureQuery.SandwichPanel> sandwiches,
        double ox, double oy, double scale, double viewY, double viewH)
    {
        var minUp = L.Loft.SelectMany(p => p.Verts).Min(v => v.Up);
        var maxUp = L.Loft.SelectMany(p => p.Verts).Max(v => v.Up);
        var yLoa = Math.Min(viewY + viewH - 6, oy - minUp * scale + 8);
        DimH(sb, ox, yLoa, ox + L.Loa * scale, yLoa, $"LOA {Nice(L.Loa)}");
        DimV(sb, ox + L.Loa * scale + 8, oy - minUp * scale, ox + L.Loa * scale + 8, oy - maxUp * scale,
            $"OAH {Nice(L.Oah)}");

        var xDeck = ox - 10;
        foreach (var (name, deckNum, lockUp) in new[] { ("−1", -1, L.DkM1), ("0", 0, L.Dk0), ("+1", 1, L.Dk1) })
        {
            var up = CadJsonStructureQuery.PlateTopForDeck(sandwiches, deckNum) ?? lockUp;
            var yy = oy - up * scale;
            sb.Append($"<line x1=\"{F(xDeck - 2)}\" y1=\"{F(yy)}\" x2=\"{F(xDeck + 2)}\" y2=\"{F(yy)}\" class=\"dim\"/>");
            sb.Append($"<text x=\"{F(xDeck - 3)}\" y=\"{F(yy + 1)}\" class=\"dimt\" text-anchor=\"end\">DK {name} {Nice(up)}</text>");
        }

        var majors = L.Compartments
            .Where(c => c.Id is "HOLD" or "ENG" or "BRIDGE" or "CREW" || MatchesDeck(c, 0) && c.Id is "GALLEY" or "INFIRMARY")
            .OrderByDescending(c => c.Z1)
            .ToList();
        var yChain = yLoa - 7;
        foreach (var c in majors)
        {
            var x0 = ShipX(ox, scale, L.Loa, c.Z1);
            var x1 = ShipX(ox, scale, L.Loa, c.Z0);
            if (Math.Abs(x1 - x0) < 14)
                continue;
            DimH(sb, Math.Min(x0, x1), yChain, Math.Max(x0, x1), yChain, $"{ShortId(c.Id!)} {Nice(Math.Abs(c.Z1 - c.Z0))}");
        }
    }

    private static void NotesBlock(StringBuilder sb, double x, double y, double w, double h, string[] notes)
    {
        sb.AppendLine($"<rect x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(w)}\" height=\"{F(h)}\" class=\"tb\"/>");
        sb.AppendLine($"<text x=\"{F(x + 3)}\" y=\"{F(y + 5)}\" class=\"view\">NOTES</text>");
        for (var i = 0; i < notes.Length; i++)
            sb.AppendLine($"<text x=\"{F(x + 3)}\" y=\"{F(y + 12 + i * 5)}\" class=\"note\">{Esc(notes[i])}</text>");
    }

    private static void CenterLine(StringBuilder sb, double x1, double y1, double x2, double y2) =>
        sb.AppendLine($"<line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" class=\"cl\"/>");

    private static void DimH(StringBuilder sb, double x1, double y, double x2, double y2, string label)
    {
        sb.AppendLine($"<line x1=\"{F(x1)}\" y1=\"{F(y)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" class=\"dim\"/>");
        sb.AppendLine($"<line x1=\"{F(x1)}\" y1=\"{F(y - 2)}\" x2=\"{F(x1)}\" y2=\"{F(y + 2)}\" class=\"dim\"/>");
        sb.AppendLine($"<line x1=\"{F(x2)}\" y1=\"{F(y - 2)}\" x2=\"{F(x2)}\" y2=\"{F(y + 2)}\" class=\"dim\"/>");
        sb.AppendLine(
            $"<text x=\"{F((x1 + x2) * 0.5)}\" y=\"{F(y - 1.5)}\" class=\"dimt\" text-anchor=\"middle\">{Esc(label)}</text>");
    }

    private static void DimV(StringBuilder sb, double x, double y1, double x2, double y2, string label)
    {
        sb.AppendLine($"<line x1=\"{F(x)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" class=\"dim\"/>");
        sb.AppendLine(
            $"<text x=\"{F(x + 2)}\" y=\"{F((y1 + y2) * 0.5)}\" class=\"dimt\">{Esc(label)}</text>");
    }

    // ─── Geometry helpers ────────────────────────────────────────────────────

    /// <summary>ISO 128-15: stern left → larger zFromStem maps left.</summary>
    private static double ShipX(double ox, double scale, double loa, double zFromStem) =>
        ox + (loa - zFromStem) * scale;

    private static IEnumerable<double> HullSampleZs(LockSnapshot L)
    {
        if (L.Loft.Count > 0)
            return L.Loft.Select(s => s.Z);
        return new[] { 0.0, 3.25, 10, 17, L.Loa };
    }

    private static string HullPlanPathAtHeight(LockSnapshot L, double ox, double oy, double scale, double up)
    {
        var samples = Enumerable.Range(0, 277).Select(i => L.Loa * i / 276).Concat(HullSampleZs(L)).Distinct().OrderBy(z => z);
        var sections = samples.Select(z => (Z: z, Half: LockDraftGeometry.LoftWaterlineHalfBeam(L.Loft, z, up))).Where(v => v.Half > 0).ToList();
        if (sections.Count == 0) return "";
        var points = sections.Select(s => $"{F(ShipX(ox, scale, L.Loa, s.Z))},{F(oy - s.Half * scale)}")
            .Concat(sections.AsEnumerable().Reverse().Select(s => $"{F(ShipX(ox, scale, L.Loa, s.Z))},{F(oy + s.Half * scale)}"));
        return $"M {string.Join(" L ", points)} Z";
    }
    private static string HullPlanPath(LockSnapshot L, double ox, double oy, double scale)
    {
        var zs = HullSampleZs(L).ToList();
        var sb = new StringBuilder("M");
        foreach (var z in zs)
        {
            var hb = HullHalfBeamAt(L, z);
            sb.Append($" {F(ShipX(ox, scale, L.Loa, z))},{F(oy - hb * scale)}");
        }

        for (var i = zs.Count - 1; i >= 0; i--)
        {
            var z = zs[i];
            var hb = HullHalfBeamAt(L, z);
            sb.Append($" {F(ShipX(ox, scale, L.Loa, z))},{F(oy + hb * scale)}");
        }

        sb.Append(" Z");
        return sb.ToString();
    }

    private static string HullProfilePath(LockSnapshot L, double ox, double oy, double scale)
    {
        var zs = HullSampleZs(L).ToList();
        var sb = new StringBuilder("M");
        foreach (var z in zs)
        {
            LockDraftGeometry.SampleLoftUpRange(L.Loft, z, L.Oah, out _, out var upMax);
            sb.Append($" {F(ShipX(ox, scale, L.Loa, z))},{F(oy - upMax * scale)}");
        }

        for (var i = zs.Count - 1; i >= 0; i--)
        {
            LockDraftGeometry.SampleLoftUpRange(L.Loft,zs[i],L.Oah,out var bottom,out _);
            sb.Append($" {F(ShipX(ox, scale, L.Loa, zs[i]))},{F(oy-bottom*scale)}");
        }
        sb.Append(" Z");
        return sb.ToString();
    }

    private static double HullHalfBeamAt(LockSnapshot L, double z) =>
        LockDraftGeometry.LoftHalfBeam(L.Loft, z);

    private static bool MatchesDeck(Comp c, int deck)
    {
        if (c.DeckTag == "all") return true;
        // Full-height atrium / cargo void — show footprint on every deck plan.
        if (c.DeckTag is "atrium" or "cargo") return true;
        return c.DeckNum == deck;
    }

    private static string ShortId(string id) => id switch
    {
        "INFIRMARY" => "INFIRM",
        "CROSSING" => "CROSS",
        "UTILITY_M1" => "UTIL",
        "STORE_P1" => "STORE",
        "AIRLOCK_A_port" => "AL-A-P",
        "AIRLOCK_B_port" => "AL-B-P",
        "AIRLOCK_A_stbd" => "AL-A-S",
        "AIRLOCK_B_stbd" => "AL-B-S",
        "CORR_P" => "CORR P",
        "CORR_S" => "CORR S",
        _ when id.StartsWith("VEST_CREW_", StringComparison.Ordinal) => "V" + id["VEST_CREW_".Length..],
        _ when id.StartsWith("VEST_PAX_", StringComparison.Ordinal) => "V" + id["VEST_PAX_".Length..],
        _ when id.StartsWith("CREW_", StringComparison.Ordinal) => "C" + id["CREW_".Length..],
        _ when id.StartsWith("PAX_", StringComparison.Ordinal) => "P" + id["PAX_".Length..],
        _ => id.StartsWith("CABIN_", StringComparison.Ordinal) ? id.Replace("CABIN_", "C", StringComparison.Ordinal) : id,
    };

    private static string WrapHtml(string number, string title, string svg, LockSnapshot L) =>
        $$"""
          <!DOCTYPE html>
          <html lang="en">
          <head>
          <meta charset="utf-8"/>
          <title>{{number}} Rev {{L.Revision}} — {{title}}</title>
          <style>
            @page { size: A1 landscape; margin: 0; }
            html, body { margin: 0; padding: 0; background: #2a2a2a; }
            body { display: flex; justify-content: center; padding: 12px; }
            svg { background: #f7f4ea; max-width: 100%; height: auto; box-shadow: 0 2px 16px rgba(0,0,0,.35); }
            @media print {
              html, body { background: #fff; padding: 0; }
              svg { box-shadow: none; width: 841mm; height: 594mm; }
            }
          </style>
          </head>
          <body>
          {{svg}}
          </body>
          </html>
          """;

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Nice(double v)
    {
        var q = Math.Round(v * 4) / 4;
        return Math.Abs(v - q) < 1e-6
            ? q.ToString("0.##", CultureInfo.InvariantCulture)
            : v.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string Esc(string s) =>
        s.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string Trim(string s, int max) =>
        s.Length <= max ? s : s[..Math.Max(0, max - 1)] + "…";

    // ─── Lock snapshot ───────────────────────────────────────────────────────

    private sealed class LockSnapshot
    {
        public CadDocument Generated { get; set; } = new();
        public string Revision { get; init; } = "I";
        public double Loa { get; init; }
        public double Beam { get; init; }
        public double Oah { get; init; }
        public double DkM1 { get; init; }
        public double Dk0 { get; init; }
        public double Dk1 { get; init; }
        public string Material { get; init; } = "AISI 316L";
        public List<Comp> Compartments { get; init; } = [];
        public List<Comp> Airlocks { get; init; } = [];
        public List<Hatch> Hatches { get; init; } = [];
        public HoldPack Hold { get; init; } = new();
        public List<double> BhStations { get; init; } = [];
        public List<LockDraftGeometry.LoftStation> Loft { get; init; } = [];
        public double CorrZ0 { get; init; }
        public double CorrZ1 { get; init; }
        public int C40Columns { get; init; }
        public int C40Tiers { get; init; }

        public static LockSnapshot From(JsonElement root)
        {
            var env = root.GetProperty("envelope");
            var decks = root.GetProperty("decks");
            var comps = new List<Comp>();
            foreach (var c in root.GetProperty("compartments").EnumerateArray())
                comps.Add(Comp.From(c));

            var airlocks = new List<Comp>();
            if (root.TryGetProperty("airlocks", out var als))
            {
                foreach (var a in als.EnumerateArray())
                {
                    var c = Comp.FromAirlock(a);
                    // Avoid double-draw if also listed under compartments.
                    if (comps.All(x => !string.Equals(x.Id, c.Id, StringComparison.OrdinalIgnoreCase)))
                        airlocks.Add(c);
                }
            }

            var hatches = new List<Hatch>();
            if (root.TryGetProperty("hatches", out var hs))
            {
                foreach (var h in hs.EnumerateArray())
                    hatches.Add(Hatch.Parse(h));
            }

            var bh = new List<double>();
            if (root.TryGetProperty("stations", out var st))
            {
                foreach (var key in new[]
                         {
                             "Z_BRIDGE_AFT", "Z_VERT_FORE", "Z_VERT_AFT", "Z_CROSS_FORE", "Z_CROSS_AFT",
                             "Z_CREW_FORE", "Z_CREW_AFT", "Z_MED_FORE", "Z_MED_AFT", "Z_ENG_FORE", "Z_ENG_AFT",
                         })
                {
                    if (st.TryGetProperty(key, out var z))
                        bh.Add(z.GetDouble());
                }
            }

            var corr = comps.FirstOrDefault(c => c.Id == "CORR_P")
                       ?? throw new InvalidOperationException("Lock missing CORR_P compartment");
            var holdEl = root.GetProperty("hold");
            var c40 = root.GetProperty("exterior").GetProperty("c40");
            return new LockSnapshot
            {
                Revision = root.TryGetProperty("rev", out var rev) && rev.ValueKind == JsonValueKind.String
                    ? rev.GetString() ?? "I"
                    : "I",
                Loa = env.GetProperty("LOA").GetDouble(),
                Beam = env.GetProperty("BEAM").GetDouble(),
                Oah = env.GetProperty("OAH").GetDouble(),
                DkM1 = decks.GetProperty("m1").GetDouble(),
                Dk0 = decks.GetProperty("d0").GetDouble(),
                Dk1 = decks.GetProperty("d1").GetDouble(),
                Material = env.TryGetProperty("MATERIAL", out var m) ? m.GetString() ?? "AISI 316L" : "AISI 316L",
                Compartments = comps,
                Airlocks = airlocks,
                Hatches = hatches,
                Hold = HoldPack.From(holdEl),
                BhStations = bh.Distinct().OrderBy(z => z).ToList(),
                Loft = LockDraftGeometry.ParseLoft(root),
                CorrZ0 = corr.Z0,
                CorrZ1 = corr.Z1,
                C40Columns = c40.GetProperty("cols").GetInt32(),
                C40Tiers = c40.GetProperty("tiers").GetInt32(),
            };
        }
    }

    private sealed class Comp
    {
        public string? Id { get; init; }
        public int? DeckNum { get; init; }
        public string? DeckTag { get; init; }
        public double Z0 { get; init; }
        public double Z1 { get; init; }
        public double Y0 { get; init; }
        public double Y1 { get; init; }
        public double Up0 { get; init; }
        public double Up1 { get; init; }
        public List<(double Y, double Z)>? PlanRing { get; init; }

        public static Comp From(JsonElement c)
        {
            int? deckNum = null;
            string? deckTag = null;
            var deck = c.GetProperty("deck");
            if (deck.ValueKind == JsonValueKind.Number)
                deckNum = deck.GetInt32();
            else
                deckTag = deck.GetString();

            List<(double, double)>? ring = null;
            if (c.TryGetProperty("planRing", out var pr) && pr.ValueKind == JsonValueKind.Array)
            {
                ring = [];
                foreach (var pt in pr.EnumerateArray())
                {
                    var arr = pt.EnumerateArray().ToArray();
                    if (arr.Length >= 2)
                        ring.Add((arr[0].GetDouble(), arr[1].GetDouble()));
                }
            }

            return new Comp
            {
                Id = c.GetProperty("id").GetString(),
                DeckNum = deckNum,
                DeckTag = deckTag,
                Z0 = c.GetProperty("z0").GetDouble(),
                Z1 = c.GetProperty("z1").GetDouble(),
                Y0 = c.GetProperty("y0").GetDouble(),
                Y1 = c.GetProperty("y1").GetDouble(),
                Up0 = c.GetProperty("up0").GetDouble(),
                Up1 = c.GetProperty("up1").GetDouble(),
                PlanRing = ring,
            };
        }

        public static Comp FromAirlock(JsonElement a) => new()
        {
            Id = a.GetProperty("id").GetString(),
            DeckNum = 0,
            Z0 = a.GetProperty("z0").GetDouble(),
            Z1 = a.GetProperty("z1").GetDouble(),
            Y0 = a.GetProperty("y0").GetDouble(),
            Y1 = a.GetProperty("y1").GetDouble(),
            Up0 = a.GetProperty("up0").GetDouble(),
            Up1 = a.GetProperty("up1").GetDouble(),
        };
    }

    private sealed class Hatch
    {
        public string? Id { get; init; }
        public int Deck { get; init; }
        public double ClearW { get; init; }
        public double ClearH { get; init; }
        public double Y { get; init; }
        public double Z { get; init; }
        public string? From { get; init; }
        public string? To { get; init; }
        public string? Faces { get; init; }
        public string? Normal { get; init; }

        public static Hatch Parse(JsonElement h) => new()
        {
            Id = h.GetProperty("id").GetString(),
            Deck = h.GetProperty("deck").GetInt32(),
            ClearW = h.GetProperty("clearW").GetDouble(),
            ClearH = h.GetProperty("clearH").GetDouble(),
            Y = h.GetProperty("y").GetDouble(),
            Z = h.GetProperty("z").GetDouble(),
            From = h.TryGetProperty("from", out var f) ? f.GetString() : null,
            To = h.TryGetProperty("to", out var t) ? t.GetString() : null,
            Faces = h.TryGetProperty("faces", out var fa) ? fa.GetString() : null,
            Normal = h.TryGetProperty("normal", out var n) ? n.GetString() : null,
        };
    }

    private sealed class HoldPack
    {
        public double HoldL { get; init; }
        public double DoorW { get; init; }
        public double DoorH { get; init; }
        public double ApronD { get; init; }
        public double C40L { get; init; }
        public double C40W { get; init; }
        public double Cell { get; init; }
        public double RampGap { get; init; }

        public static HoldPack From(JsonElement h) => new()
        {
            HoldL = h.GetProperty("HOLD_L").GetDouble(),
            DoorW = h.GetProperty("DOOR_W").GetDouble(),
            DoorH = h.GetProperty("DOOR_H").GetDouble(),
            ApronD = h.TryGetProperty("APRON_D",out var apron) ? apron.GetDouble() : h.GetProperty("DOOR_H").GetDouble()+2*h.GetProperty("SEAT_WIDTH").GetDouble(),
            C40L = h.GetProperty("C40_L").GetDouble(),
            C40W = h.GetProperty("C40_W").GetDouble(),
            Cell = h.GetProperty("CELL").GetDouble(),
            RampGap = h.GetProperty("RAMP_GAP").GetDouble(),
        };
    }
}
