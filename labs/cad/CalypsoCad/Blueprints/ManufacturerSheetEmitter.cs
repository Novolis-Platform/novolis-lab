using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CalypsoCad.Blueprints;

/// <summary>
/// Writes the manufacturer HTML sheets from CAL-INT-GA-001.json.
/// Point clouds stay in CAL-HULL-CAD-001.json.
/// </summary>
internal static class ManufacturerSheetEmitter
{
    public static string Emit(string? lockJsonPath = null, string? outputDirectory = null)
    {
        var jsonPath = lockJsonPath ?? ResolveLockPath();
        var internDir = CalypsoCad.Session.CalypsoInputs.Internals;
        var outDir = outputDirectory ?? Path.GetFullPath(Path.Combine(internDir, "..", "manufacturer"));
        Directory.CreateDirectory(outDir);

        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        var root = doc.RootElement;
        var env = root.GetProperty("envelope");
        var hold = root.GetProperty("hold");
        var stations = root.GetProperty("hullLoft").GetProperty("stations");
        var decks = root.TryGetProperty("decks", out var d) ? d : default;

        Write(outDir, "CAL-HULL-GA-001.html", GeneralArrangement(env, hold, stations, decks));
        Write(outDir, "CAL-HULL-MESH-001.html", MeshSheet(env, stations));
        Write(outDir, "CAL-HULL-CAD-001.html", CadSheet(env, hold, stations));
        return outDir;
    }

    private static void Write(string dir, string name, string html) =>
        File.WriteAllText(Path.Combine(dir, name), html, Encoding.UTF8);

    private static string GeneralArrangement(JsonElement env, JsonElement hold, JsonElement stations, JsonElement decks)
    {
        var loa = env.GetProperty("LOA").GetDouble();
        var beam = env.GetProperty("BEAM").GetDouble();
        var oah = env.GetProperty("OAH").GetDouble();
        var material = env.TryGetProperty("MATERIAL", out var mat) ? mat.GetString() ?? "AISI 316L" : "AISI 316L";
        var molds = stations.EnumerateArray().Select(Station.Parse).OrderBy(s => s.Z).ToList();
        var loft = SampleLoft(molds, loa);
        var minUp = molds.SelectMany(s => s.Verts).Min(v => v.Up);
        var maxUp = molds.SelectMany(s => s.Verts).Max(v => v.Up);
        var spanUp = Math.Max(oah, maxUp - minUp);
        var mid = molds.OrderBy(s => Math.Abs(s.Z - loa * 0.5)).First();

        const double sheetW = 841, sheetH = 594, frameX = 20, frameY = 10, frameW = 811, frameH = 574;
        const double tbW = 180, tbH = 56;
        var drawX = frameX + 8;
        var drawY = frameY + 8;
        var drawW = frameW - tbW - 16;
        var drawH = frameH - tbH - 92;
        var profileH = drawH * 0.40;
        var planH = drawH * 0.50;

        var sb = new StringBuilder(24_000);
        sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"/>");
        sb.Append("<title>CAL-HULL-GA-001 — general arrangement</title>");
        sb.Append("<style>@page{size:A1 landscape;margin:0}html,body{margin:0;padding:0;background:#2a2a2a}");
        sb.Append("body{display:flex;justify-content:center;padding:12px}");
        sb.Append("svg{background:#f7f4ea;max-width:100%;height:auto;box-shadow:0 2px 16px rgba(0,0,0,.35)}");
        sb.Append(".meta{display:none}");
        sb.Append(".ol{fill:none;stroke:#111;stroke-width:.5}.thin{fill:none;stroke:#333;stroke-width:.18}");
        sb.Append(".cl{fill:none;stroke:#222;stroke-width:.25;stroke-dasharray:8 1.5 1.2 1.5}");
        sb.Append(".dim{fill:none;stroke:#222;stroke-width:.15}.bh{fill:none;stroke:#666;stroke-width:.22;stroke-dasharray:2.5 1.2}");
        sb.Append("text{font-family:Consolas,'Liberation Mono',monospace;fill:#111}");
        sb.Append(".view{font-size:4.2px;font-weight:600}.room{font-size:3.4px}.dimt{font-size:3.3px}.anno{font-size:2.8px;fill:#333}");
        sb.Append(".tb{fill:#f7f4ea;stroke:#111;stroke-width:.35}.frame{fill:none;stroke:#1a1a1a;stroke-width:.7}");
        sb.Append("</style></head><body>");
        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {F(sheetW)} {F(sheetH)}' width='100%' role='img' aria-label='CAL-HULL-GA-001'>");
        sb.Append($"<rect x='0' y='0' width='{F(sheetW)}' height='{F(sheetH)}' fill='#f7f4ea'/>");
        sb.Append($"<rect class='frame' x='{F(frameX)}' y='{F(frameY)}' width='{F(frameW)}' height='{F(frameH)}'/>");

        // Profile
        var pScale = Fit(drawW - 20, profileH - 28, loa, spanUp, 36, 28);
        var pOx = drawX + 10 + (drawW - 20 - loa * pScale) * 0.5;
        var pOy = drawY + 18 + (profileH - 28 + spanUp * pScale) * 0.5 + minUp * pScale;
        sb.Append($"<text class='view' x='{F(drawX)}' y='{F(drawY + 10)}'>A — HULL PROFILE (CL)</text>");
        sb.Append($"<line class='cl' x1='{F(pOx)}' y1='{F(pOy - (minUp + maxUp) * 0.5 * pScale)}' x2='{F(pOx + loa * pScale)}' y2='{F(pOy - (minUp + maxUp) * 0.5 * pScale)}'/>");
        sb.Append($"<path class='ol' d='{ProfilePath(loft, pOx, pOy, pScale, loa)}'/>");
        if (decks.ValueKind == JsonValueKind.Object)
        {
            foreach (var (name, key) in new[] { ("−1", "m1"), ("0", "d0"), ("+1", "d1") })
            {
                if (!decks.TryGetProperty(key, out var upEl))
                    continue;
                var up = upEl.GetDouble();
                var yy = pOy - up * pScale;
                sb.Append($"<line class='thin' x1='{F(pOx)}' y1='{F(yy)}' x2='{F(pOx + loa * pScale)}' y2='{F(yy)}'/>");
                sb.Append($"<text class='anno' text-anchor='end' x='{F(pOx - 3)}' y='{F(yy + 1)}'>DK {name} {Nice(up)}</text>");
            }
        }

        var lastProfLabel = double.PositiveInfinity;
        foreach (var st in molds)
        {
            var sx = ShipX(pOx, pScale, loa, st.Z);
            sb.Append($"<line class='bh' x1='{F(sx)}' y1='{F(pOy - maxUp * pScale)}' x2='{F(sx)}' y2='{F(pOy - minUp * pScale)}'/>");
            if (lastProfLabel - sx < 30)
                continue;
            sb.Append($"<text class='anno' text-anchor='middle' x='{F(sx)}' y='{F(drawY + 16)}'>{Esc(st.Id)} {Nice(st.Z)}</text>");
            lastProfLabel = sx;
        }

        DimH(sb, pOx, pOy - minUp * pScale + 8, pOx + loa * pScale, pOy - minUp * pScale + 8, $"LOA {Nice(loa)}");
        DimV(sb, pOx + loa * pScale + 8, pOy - minUp * pScale, pOx + loa * pScale + 8, pOy - maxUp * pScale, $"OAH {Nice(oah)}");
        sb.Append($"<text class='anno' x='{F(pOx)}' y='{F(drawY + profileH - 8)}'>STERN</text>");
        sb.Append($"<text class='anno' text-anchor='end' x='{F(pOx + loa * pScale)}' y='{F(drawY + profileH - 8)}'>BOW</text>");
        sb.Append($"<text class='anno' x='{F(drawX + 10)}' y='{F(drawY + profileH - 2)}'>PROFILE · 1:{ScaleRatio(pScale)} · {F(pScale)} mm/m</text>");

        // Plan
        var planY = drawY + profileH + 6;
        var nScale = Fit(drawW - 20, planH - 28, loa, beam, 34, 30);
        var nOx = drawX + 10 + (drawW - 20 - loa * nScale) * 0.5;
        var nOy = planY + 16 + (planH - 28) * 0.5;
        sb.Append($"<text class='view' x='{F(drawX)}' y='{F(planY + 10)}'>B — HULL PLAN</text>");
        sb.Append($"<line class='cl' x1='{F(nOx)}' y1='{F(nOy)}' x2='{F(nOx + loa * nScale)}' y2='{F(nOy)}'/>");
        sb.Append($"<path class='ol' d='{PlanPath(loft, nOx, nOy, nScale, loa)}'/>");
        foreach (var st in molds)
        {
            var sx = ShipX(nOx, nScale, loa, st.Z);
            sb.Append($"<line class='bh' x1='{F(sx)}' y1='{F(nOy - st.HalfBeam * nScale)}' x2='{F(sx)}' y2='{F(nOy + st.HalfBeam * nScale)}'/>");
        }

        if (hold.TryGetProperty("HOLD_L", out var holdL) && hold.TryGetProperty("DOOR_W", out var doorW))
        {
            var hz1 = loa;
            var hz0 = loa - holdL.GetDouble();
            var hw = doorW.GetDouble() * 0.5;
            var x0 = ShipX(nOx, nScale, loa, hz1);
            var x1 = ShipX(nOx, nScale, loa, hz0);
            sb.Append($"<rect x='{F(Math.Min(x0, x1))}' y='{F(nOy - hw * nScale)}' width='{F(Math.Abs(x1 - x0))}' height='{F(doorW.GetDouble() * nScale)}' fill='none' stroke='#146455' stroke-width='.4'/>");
            sb.Append($"<text class='room' text-anchor='middle' x='{F((x0 + x1) * 0.5)}' y='{F(nOy)}'>HOLD {Nice(holdL.GetDouble())}</text>");
        }

        DimH(sb, nOx, nOy + beam * 0.5 * nScale + 8, nOx + loa * nScale, nOy + beam * 0.5 * nScale + 8, $"LOA {Nice(loa)}");
        DimV(sb, nOx - 8, nOy + beam * 0.5 * nScale, nOx - 8, nOy - beam * 0.5 * nScale, $"B {Nice(beam)}");
        sb.Append($"<text class='anno' x='{F(nOx)}' y='{F(planY + planH - 8)}'>STERN</text>");
        sb.Append($"<text class='anno' text-anchor='end' x='{F(nOx + loa * nScale)}' y='{F(planY + planH - 8)}'>BOW</text>");
        sb.Append($"<text class='anno' x='{F(nOx + loa * nScale + 4)}' y='{F(nOy - beam * 0.25 * nScale)}'>STBD</text>");
        sb.Append($"<text class='anno' x='{F(nOx + loa * nScale + 4)}' y='{F(nOy + beam * 0.25 * nScale)}'>PORT</text>");
        sb.Append($"<text class='anno' x='{F(drawX + 10)}' y='{F(planY + planH - 2)}'>PLAN · 1:{ScaleRatio(nScale)} · {F(nScale)} mm/m</text>");

        // Midship section in the title-block column
        var secX = frameX + frameW - tbW - 4;
        var secY = frameY + 18;
        var secW = tbW - 8;
        var secH = 168;
        var sScale = Fit(secW, secH, Math.Max(beam, mid.HalfBeam * 2), spanUp, 18, 18);
        var sOx = secX + secW * 0.5;
        var sOy = secY + (secH + spanUp * sScale) * 0.5 + minUp * sScale;
        sb.Append($"<text class='view' x='{F(secX)}' y='{F(secY - 4)}'>C — MIDSHIP {Esc(mid.Id)}</text>");
        sb.Append($"<path class='ol' d='M {string.Join(" L ", mid.Verts.Select(v => $"{F(sOx - v.Y * sScale)},{F(sOy - v.Up * sScale)}"))} Z'/>");
        sb.Append($"<line class='cl' x1='{F(sOx)}' y1='{F(sOy - maxUp * sScale)}' x2='{F(sOx)}' y2='{F(sOy - minUp * sScale)}'/>");
        DimH(sb, sOx - mid.HalfBeam * sScale, sOy - minUp * sScale + 6, sOx + mid.HalfBeam * sScale, sOy - minUp * sScale + 6, $"B {Nice(mid.HalfBeam * 2)}");
        DimV(sb, sOx + mid.HalfBeam * sScale + 6, sOy - minUp * sScale, sOx + mid.HalfBeam * sScale + 6, sOy - maxUp * sScale, $"H {Nice(maxUp - minUp)}");

        // Station schedule
        var tabX = secX;
        var tabY = secY + secH + 16;
        sb.Append($"<text class='view' x='{F(tabX)}' y='{F(tabY)}'>STATIONS FROM STEM</text>");
        sb.Append($"<text class='anno' x='{F(tabX)}' y='{F(tabY + 8)}'>ID     z      1/2 B   1/2 H</text>");
        for (var i = 0; i < molds.Count; i++)
        {
            var st = molds[i];
            sb.Append($"<text class='anno' x='{F(tabX)}' y='{F(tabY + 14 + i * 6)}'>{Esc(st.Id)}   {Nice(st.Z)}   {Nice(st.HalfBeam)}   {Nice(st.HalfHeight)}</text>");
        }

        // Title block
        var tx = frameX + frameW - tbW;
        var ty = frameY + frameH - tbH;
        sb.Append($"<rect class='tb' x='{F(tx)}' y='{F(ty)}' width='{F(tbW)}' height='{F(tbH)}'/>");
        sb.Append($"<text class='anno' x='{F(tx + 3)}' y='{F(ty + 8)}'>NOVOLIS · CALYPSO</text>");
        sb.Append($"<text class='room' x='{F(tx + 3)}' y='{F(ty + 16)}'>HULL GENERAL ARRANGEMENT</text>");
        sb.Append($"<text class='anno' x='{F(tx + 3)}' y='{F(ty + 24)}'>CAL-HULL-GA-001 · OML · {Esc(material)}</text>");
        sb.Append($"<text class='room' x='{F(tx + 3)}' y='{F(ty + 34)}'>LOA {Nice(loa)} · B {Nice(beam)} · OAH {Nice(oah)}</text>");
        sb.Append($"<text class='anno' x='{F(tx + 3)}' y='{F(ty + 44)}'>ISO 128-15 STERN LEFT · UNITS METRES · DO NOT SCALE</text>");
        sb.Append($"<text class='anno' x='{F(tx + 3)}' y='{F(ty + 52)}'>SCALE AS NOTED · FLAT-PLATE PEPAKURA</text>");
        sb.Append($"<text class='anno' x='{F(frameX + 4)}' y='{F(frameY + frameH - 2)}'>INTERPRET PER ISO 128-15 / ISO 5457. OUTER SKIN AUTHORITY. INTERNALS: CAL-INT-GA-001.</text>");
        sb.Append("</svg>");
        sb.Append(Regen("CAL-HULL-GA-001"));
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string MeshSheet(JsonElement env, JsonElement stations)
    {
        var body = new StringBuilder();
        body.Append(Head("CAL-HULL-MESH-001 — mesh"));
        body.Append("<h1>CAL-HULL-MESH-001 — mesh</h1>");
        body.Append(Regen("CAL-HULL-MESH-001"));
        body.Append("<p>Machine mesh: <code>CAL-HULL-CAD-001.json</code>. This sheet does not rewrite those point clouds.</p>");
        body.Append(EnvelopeTable(env));
        body.Append(StationTable(stations));
        body.Append("</body></html>");
        return body.ToString();
    }

    private static string CadSheet(JsonElement env, JsonElement hold, JsonElement stations)
    {
        var body = new StringBuilder();
        body.Append(Head("CAL-HULL-CAD-001 — material"));
        body.Append("<h1>CAL-HULL-CAD-001 — material and mold lines</h1>");
        body.Append(Regen("CAL-HULL-CAD-001"));
        body.Append("<p>AISI 316L, t = 8 mm, flat plate, no press-brake bends. Skin mass stays on the OML area in the hull JSON.</p>");
        body.Append(EnvelopeTable(env));
        body.Append(HoldTable(hold));
        body.Append(StationTable(stations));
        body.Append("<h2>Later revision</h2><ol><li>Unfolded DXF nests</li><li>Flight allowables and GD&amp;T</li><li>STEP AP242</li></ol>");
        body.Append("</body></html>");
        return body.ToString();
    }

    private static string Regen(string drawing) =>
        $"<p class=\"meta\">{drawing}. Regenerate: <code>dotnet run --project d:\\novolis\\novolis-lab\\labs\\cad\\CalypsoCad\\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --blueprints</code>.</p>";

    private static string EnvelopeTable(JsonElement env)
    {
        var sb = new StringBuilder();
        sb.Append("<h2>Envelope</h2><table><tr><th>Item</th><th>Value</th></tr>");
        foreach (var name in new[] { "LOA", "BEAM", "OAH", "L_FORE", "L_MID", "L_AFT", "CHAMFER", "T_SHELL", "MATERIAL" })
        {
            if (!env.TryGetProperty(name, out var value))
                continue;
            sb.Append("<tr><td>").Append(name).Append("</td><td>").Append(value).Append("</td></tr>");
        }

        sb.Append("</table>");
        return sb.ToString();
    }

    private static string HoldTable(JsonElement hold)
    {
        var sb = new StringBuilder();
        sb.Append("<h2>Hold door</h2><table><tr><th>Item</th><th>m</th></tr>");
        foreach (var name in new[] { "DOOR_W", "DOOR_H", "SILL", "APRON_D", "HOLD_L" })
        {
            if (!hold.TryGetProperty(name, out var value))
                continue;
            sb.Append("<tr><td>").Append(name).Append("</td><td>").Append(Fmt(value)).Append("</td></tr>");
        }

        sb.Append("</table>");
        return sb.ToString();
    }

    private static string StationTable(JsonElement stations)
    {
        var sb = new StringBuilder();
        sb.Append("<h2>Stations from the stem</h2><table><tr><th>Id</th><th>z</th><th>half beam</th><th>half height</th></tr>");
        foreach (var station in stations.EnumerateArray())
        {
            sb.Append("<tr><td>").Append(station.GetProperty("id").GetString())
                .Append("</td><td>").Append(Fmt(station.GetProperty("zFromStem")))
                .Append("</td><td>").Append(Fmt(station.GetProperty("halfBeam")))
                .Append("</td><td>").Append(Fmt(station.GetProperty("halfHeight")))
                .Append("</td></tr>");
        }

        sb.Append("</table>");
        return sb.ToString();
    }

    private static List<Station> SampleLoft(List<Station> molds, double loa)
    {
        var samples = new List<Station>();
        for (var z = 0.0; z <= loa + 1e-6; z += 0.5)
        {
            var zz = Math.Min(loa, z);
            samples.Add(LerpStation(molds, zz));
        }

        if (Math.Abs(samples[^1].Z - loa) > 1e-6)
            samples.Add(LerpStation(molds, loa));
        return samples;
    }

    private static Station LerpStation(List<Station> molds, double z)
    {
        if (z <= molds[0].Z)
            return molds[0] with { Z = z };
        if (z >= molds[^1].Z)
            return molds[^1] with { Z = z };
        var i = 1;
        while (i < molds.Count && molds[i].Z < z)
            i++;
        var a = molds[i - 1];
        var b = molds[i];
        var t = (z - a.Z) / Math.Max(1e-9, b.Z - a.Z);
        return new Station("", z, a.HalfBeam + (b.HalfBeam - a.HalfBeam) * t,
            a.HalfHeight + (b.HalfHeight - a.HalfHeight) * t,
            [
                new Vert(0, a.Verts.Max(v => v.Up) + (b.Verts.Max(v => v.Up) - a.Verts.Max(v => v.Up)) * t),
                new Vert(0, a.Verts.Min(v => v.Up) + (b.Verts.Min(v => v.Up) - a.Verts.Min(v => v.Up)) * t),
            ]);
    }

    private static string ProfilePath(List<Station> loft, double ox, double oy, double scale, double loa)
    {
        var top = loft.Select(s => $"{F(ShipX(ox, scale, loa, s.Z))},{F(oy - s.Verts.Max(v => v.Up) * scale)}");
        var bot = loft.AsEnumerable().Reverse().Select(s => $"{F(ShipX(ox, scale, loa, s.Z))},{F(oy - s.Verts.Min(v => v.Up) * scale)}");
        return $"M {string.Join(" L ", top.Concat(bot))} Z";
    }

    private static string PlanPath(List<Station> loft, double ox, double oy, double scale, double loa)
    {
        var stbd = loft.Select(s => $"{F(ShipX(ox, scale, loa, s.Z))},{F(oy - s.HalfBeam * scale)}");
        var port = loft.AsEnumerable().Reverse().Select(s => $"{F(ShipX(ox, scale, loa, s.Z))},{F(oy + s.HalfBeam * scale)}");
        return $"M {string.Join(" L ", stbd.Concat(port))} Z";
    }

    private static void DimH(StringBuilder sb, double x1, double y, double x2, double y2, string label)
    {
        sb.Append($"<line class='dim' x1='{F(x1)}' y1='{F(y)}' x2='{F(x2)}' y2='{F(y2)}'/>");
        sb.Append($"<line class='dim' x1='{F(x1)}' y1='{F(y - 2)}' x2='{F(x1)}' y2='{F(y + 2)}'/>");
        sb.Append($"<line class='dim' x1='{F(x2)}' y1='{F(y2 - 2)}' x2='{F(x2)}' y2='{F(y2 + 2)}'/>");
        sb.Append($"<text class='dimt' text-anchor='middle' x='{F((x1 + x2) * 0.5)}' y='{F(y - 1.5)}'>{Esc(label)}</text>");
    }

    private static void DimV(StringBuilder sb, double x, double y1, double x2, double y2, string label)
    {
        sb.Append($"<line class='dim' x1='{F(x)}' y1='{F(y1)}' x2='{F(x2)}' y2='{F(y2)}'/>");
        sb.Append($"<text class='dimt' x='{F(x + 2)}' y='{F((y1 + y2) * 0.5)}'>{Esc(label)}</text>");
    }

    private static double ShipX(double ox, double scale, double loa, double zFromStem) =>
        ox + (loa - zFromStem) * scale;

    private static double Fit(double viewW, double viewH, double modelW, double modelH, double padX, double padY) =>
        Math.Max(1.5, Math.Min((viewW - padX) / modelW, (viewH - padY) / modelH));

    private static int ScaleRatio(double mmPerM) =>
        mmPerM > 1e-6 ? Math.Max(1, (int)Math.Round(1000.0 / mmPerM)) : 1;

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

    private static string Fmt(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number
            ? value.GetDouble().ToString("0.###", CultureInfo.InvariantCulture)
            : value.ToString();

    private static string Head(string title) =>
        $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"/><title>{title}</title></head><body>";

    private static string ResolveLockPath() => CalypsoCad.Session.CalypsoInputs.Arrangement;

    private sealed record Vert(double Y, double Up);
    private sealed record Station(string Id, double Z, double HalfBeam, double HalfHeight, List<Vert> Verts)
    {
        public static Station Parse(JsonElement s) => new(
            s.GetProperty("id").GetString() ?? "",
            s.GetProperty("zFromStem").GetDouble(),
            s.GetProperty("halfBeam").GetDouble(),
            s.GetProperty("halfHeight").GetDouble(),
            s.GetProperty("verts").EnumerateArray()
                .Select(v => new Vert(v.GetProperty("y").GetDouble(), v.GetProperty("up").GetDouble()))
                .ToList());
    }
}
