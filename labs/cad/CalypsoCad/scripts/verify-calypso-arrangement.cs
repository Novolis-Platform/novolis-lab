#!/usr/bin/env dotnet
// Run after --generate-only, --blueprints and --fab-release with CALYPSO_VARIANT=arr-002.
// Static dimensional checks on emitted entities. No payload or pressure certification.
#:property TargetFramework=net11.0
#:property PublishAot=false
#:include ../Session/CalypsoInputs.cs
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using CalypsoCad.Session;

if (!CalypsoInputs.Candidate)
    throw new InvalidOperationException("Set CALYPSO_VARIANT=arr-002 for these checks.");
var root = CalypsoInputs.Output;
using var model = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "calypso.cadjson")));
using var hull = JsonDocument.Parse(File.ReadAllBytes(CalypsoInputs.Hull));
using var ga = JsonDocument.Parse(File.ReadAllBytes(CalypsoInputs.Arrangement));
var entities = model.RootElement.GetProperty("entities").EnumerateArray().ToArray();
var checks = new List<object>();
var failures = 0;
void Check(bool ok, string label, string detail = "")
{
    checks.Add(new { label, ok, detail });
    if (!ok) failures++;
    Console.WriteLine($"{(ok ? "OK" : "FAIL")} {label} {detail}");
}

static string Name(JsonElement e) => e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
static Vector3 Point(JsonElement p) => new(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle());
var boxes = entities.Where(e => e.GetProperty("kind").GetString() == "box").Select(e =>
{
    var p = e.GetProperty("points");
    return new Box(Name(e), Point(p[0]), Point(p[1]));
}).ToArray();
Box Part(string name) => boxes.Single(b => b.Name == name);
var hold = ga.RootElement.GetProperty("hold");
var loa = ga.RootElement.GetProperty("envelope").GetProperty("LOA").GetSingle();
var vertices = hull.RootElement.GetProperty("points").EnumerateArray().ToDictionary(p => p.GetProperty("id").GetString()!,
    p => new Vector3(p.GetProperty("x").GetSingle(), p.GetProperty("y").GetSingle(), p.GetProperty("z").GetSingle()));
var pad = hull.RootElement.GetProperty("envelope").GetProperty("PAD").GetSingle();
var axis = pad + ga.RootElement.GetProperty("envelope").GetProperty("BEAM").GetSingle() / 2;
var rings = hull.RootElement.GetProperty("rings");
Vector3[] Ring(string shell, string station) => rings.GetProperty(shell).EnumerateArray().Single(r => r.GetProperty("id").GetString() == station)
    .GetProperty("vertIds").EnumerateArray().Select(v => vertices[v.GetString()!]).ToArray();
var stern = Ring("OML", "AFT");
var mid = Ring("OML", "MB2");
Check(Math.Abs(stern[2].Y - stern[7].Y - 18.8f) < .001f &&
    Math.Abs(mid[2].X - stern[2].X - 4) < .001f &&
    Math.Abs(mid[2].Y - stern[2].Y - 1) < .001f &&
    Math.Abs(stern[7].Y - mid[7].Y - 1) < .001f, "4 m taper, 1 m each side");
var aft = Ring("IML", "AFT");
var sill = pad + hold.GetProperty("SILL").GetSingle();
var halfDoor = hold.GetProperty("DOOR_W").GetSingle() / 2;
var halfAtSill = aft[4].Y - axis + (sill - aft[4].Z) * (aft[3].Y - aft[4].Y) / (aft[3].Z - aft[4].Z);
Check(halfAtSill > halfDoor && halfDoor == 7 && sill + 8.5f < aft[2].Z,
    "IML clearance at lower hatch corners", $"{halfAtSill - halfDoor:F3} m each side");
var cargo = boxes.Where(b => b.Name.StartsWith("C40-c")).ToArray();
var width = cargo.Max(b => b.Max.X) - cargo.Min(b => b.Min.X);
var height = cargo.Max(b => b.Max.Y) - cargo.Min(b => b.Min.Y);
Check(cargo.Length == 15 && Math.Abs(width - 12.99f) < .001f && Math.Abs(height - 7.773f) < .001f,
    "C40 pack", $"{width:F3} x {height:F3} m");
var start = hold.GetProperty("C40_FORE").GetSingle();
var finish = loa + hold.GetProperty("APRON_D").GetSingle();
var sleds = boxes.Where(b => b.Name.StartsWith("transfer-sled-")).ToArray();
var top = cargo.Max(c => c.Max.Y);
var floor = sleds.Min(s => s.Min.Y);
var ramp = Part("ramp-aft");
var coamingHead = Part("coaming-aft-head").Min.Y;
var threshold = Part("coaming-aft-sill").Max.Y;
var gap = Part("coaming-aft-stbd").Min.X - Part("coaming-aft-port").Max.X;
Check(Math.Abs(gap - 14) < .001f && Math.Abs(coamingHead - threshold - 8.5f) < .001f,
    "finished cargo opening between coaming faces");
Check(sleds.Length == 5 && sleds.All(s => cargo.Count(c => Math.Abs(c.C.X - s.C.X) < .001f &&
    Math.Abs(c.Min.Y - s.Max.Y) < .001f && Math.Abs(c.C.Z - s.C.Z) < .001f && c.H.Z <= s.H.Z) == 1)
    && ramp.H.Z * 2 >= hold.GetProperty("APRON_D").GetSingle() - .001f
    && ramp.H.X * 2 >= width && sleds.All(s => s.H.Z <= ramp.H.Z), "five sleds and deployed ramp span",
    $"{ramp.H.Z * 2:F3} m, {coamingHead - top:F3} m overhead");
var sweep = new Box("transfer", new(0, (floor + top) / 2, (loa - start - finish) / 2),
    new(width / 2, (top - floor) / 2, (finish - start) / 2));
var obstacles = boxes.Except(cargo).Except(sleds).Where(b => b.Name != "ext-access-leaf-CARGO-AFT" && b.Intersects(sweep));
var walls = entities.Where(e => e.GetProperty("kind").GetString() == "wall").Select(e =>
{
    var a = Point(e.GetProperty("a"));
    var b = Point(e.GetProperty("b"));
    var h = e.GetProperty("height").GetSingle();
    var thickness = e.GetProperty("thickness").GetSingle();
    var normal = Vector3.Normalize(Vector3.Cross(b - a, Vector3.UnitY));
    return new Box(Name(e), (a + b + h * Vector3.UnitY) / 2,
        (Vector3.Abs(a - b) + h * Vector3.UnitY + thickness * Vector3.Abs(normal)) / 2);
}).ToArray();
var meshes = entities.Where(e => e.GetProperty("kind").GetString() == "mesh").Select(e =>
    (Name: Name(e), Vertices: e.GetProperty("meshVertices").EnumerateArray().Select(Point).ToArray(),
    Indices: e.GetProperty("meshIndices").EnumerateArray().Select(i => i.GetInt32()).ToArray())).ToArray();
IEnumerable<string> MeshHits(Box volume)
{
    foreach (var m in meshes)
    for (var i = 0; i < m.Indices.Length; i += 3)
    {
        if (!volume.IntersectsTriangle(m.Vertices[m.Indices[i]], m.Vertices[m.Indices[i+1]], m.Vertices[m.Indices[i+2]]))
            continue;
        yield return m.Name;
        break;
    }
}
var hits = obstacles.Concat(walls.Where(w => w.Intersects(sweep))).Select(b => b.Name).Concat(MeshHits(sweep)).ToArray();
Check(hits.Length == 0 && gap >= width && top < coamingHead && floor >= threshold,
    "straight loaded sled sweep to apron with aft leaf open, boxes, walls and triangles", string.Join(", ", hits));
var dockHits = MeshHits(new Box("dock",new(0,6.2f,32.5f),new(1,1,2.1f))).ToArray();
Check(dockHits.Length == 0, "forward dock clear through bow", string.Join(", ", dockHits));
var openings = entities.Where(e => e.GetProperty("kind").GetString() == "opening").ToDictionary(Name);
var doors = openings.Where(kv => kv.Key.StartsWith("STAIR-ACCESS-") || kv.Key.StartsWith("ELEV-S-DOOR-")
    || kv.Key.StartsWith("D1-") || kv.Key.StartsWith("D2-") || kv.Key.StartsWith("D3-")).ToArray();
Check(doors.Length == 12, "six landing and six airlock openings");
foreach (var (id, door) in doors)
{
    var points = door.GetProperty("footprint").EnumerateArray().Select(Point).ToArray();
    var size = points.Aggregate(Vector3.Max) - points.Aggregate(Vector3.Min);
    var across = size.X > size.Z;
    var center = points.Aggregate(Vector3.Zero, (p,q) => p+q) / points.Length;
    var clear = new Box(id, center + Vector3.UnitY * 1.05f, across ? new(.5f,1.05f,.2f) : new(.28f,1.05f,.5f));
    var blocked = walls.Where(w => w.Intersects(clear)).Select(w => w.Name).Concat(MeshHits(clear)).ToArray();
    Check(blocked.Length == 0 && Math.Abs(Math.Max(size.X,size.Z) - 1) < .001f &&
        Math.Abs(door.GetProperty("height").GetSingle() - 2.1f) < .001f, id + " liner and mesh aperture", string.Join(", ",blocked));
}
foreach (var side in new[] { "P", "S" })
{
    var suffix = side == "P" ? "port" : "stbd";
    string[] path = ["CROSSING", "AIRLOCK_A_" + suffix, "AIRLOCK_B_" + suffix, "SPACE"];
    Check(Enumerable.Range(1,3).All(i =>
    {
        var p = openings[$"D{i}-{side}"].GetProperty("properties");
        return p.GetProperty("connects").EnumerateArray().Select(n => n.GetString()).SequenceEqual(path.Skip(i-1).Take(2))
            && p.GetProperty("airtightWhenClosed").GetBoolean() && p.GetProperty("leafState").GetString() == "Closed";
    }), side + " pressure barrier sequence and normal states");
}

foreach (var deck in new[] { -1, 0, 1 })
{
    var crossing = entities.Single(e => Name(e) == "CROSSING" && e.GetProperty("deck").GetInt32() == deck);
    var z = crossing.GetProperty("points").EnumerateArray().Select(p => Point(p).Z).ToArray();
    var length = z.Max() - z.Min() - .15f;
    Check(Math.Abs(length - 2) < .001f, $"crossing between partition faces D{deck}", $"{length:F3} m");
}
foreach (var side in new[] { "P", "S" })
{
    var name = "D3-" + side;
    var leaf = Part(name + "-pressure-leaf");
    var corners = Enumerable.Range(0, 4).Select(i => vertices[$"OML.{name}.{i}"]).ToArray();
    var aperture = entities.Single(e => Name(e) == name).GetProperty("footprint").EnumerateArray().Select(Point).ToArray();
    Check(corners.All(p => Math.Abs(p.Y - axis - aperture.Average(a => a.X)) < .001f
        && Math.Abs(Math.Abs(p.Z - pad - leaf.C.Y) - leaf.H.Y) < .001f
        && Math.Abs(Math.Abs(p.X - pad - loa / 2 - leaf.C.Z) - leaf.H.Z) < .001f)
        && Math.Abs(Math.Abs(leaf.C.X) + leaf.H.X - Math.Abs(corners[0].Y - axis)) < .011f,
        name + " leaf, opening and OML aperture coincide");
}
var steps = boxes.Where(b => b.Name.Contains("-tread-") && b.Name.Contains("STAIRS_P")).ToArray();
var headroom = steps.Min(step => boxes.Where(b => b.Min.Y > step.Max.Y + .01f &&
    Math.Abs(step.C.X - b.C.X) < b.H.X && Math.Abs(step.C.Z - b.C.Z) < b.H.Z)
    .Select(b => b.Min.Y - step.Max.Y).DefaultIfEmpty(12.4f - step.Max.Y).Min());
foreach (var step in steps)
foreach (var obstacle in boxes.Where(b => b.Min.Y > step.Max.Y + .01f && b.Min.Y < step.Max.Y + 2.1f &&
    Math.Abs(step.C.X - b.C.X) < b.H.X && Math.Abs(step.C.Z - b.C.Z) < b.H.Z))
    Console.WriteLine($"{step.Name} blocked by {obstacle.Name} {obstacle.C} {obstacle.H}");
Check(steps.Length == 40 && steps.All(b => Math.Abs(b.H.Z * 2 - .28f) < .001f && b.H.X >= .625f)
    && headroom >= 2.1f, "40 tread centers to overhead box solids", $"{headroom:F3} m minimum");
var car = Part("outfit-ELEV_S-car-floor");
var ceiling = Part("outfit-ELEV_S-car-ceiling");
var carSweep = new Box("lift", new(car.C.X, 5.3425f, car.C.Z), new(car.H.X, 4.9825f, car.H.Z));
var guides = boxes.Where(b => b.Name.StartsWith("outfit-ELEV_S-guide-")).ToArray();
var liftObstacles = boxes.Where(b => !b.Name.StartsWith("outfit-ELEV_S-car-") && b.Intersects(carSweep)).ToArray();
Check(liftObstacles.Length == 0 && !MeshHits(carSweep).Any() && Math.Abs(car.Max.Y - 4.4f) < .001f, "lift travel from lower to upper landing", string.Join(", ", liftObstacles.Select(b => b.Name)));
Check(guides.Length == 12 && guides.All(b => !b.Intersects(carSweep)) && ceiling.Min.Y - car.Max.Y >= 2.1f,
    "lift car clears guides", $"{ceiling.Min.Y - car.Max.Y:F3} m headroom");
var pallet = Part("pallet-lift-platform");
var shaft = new Box("pallet", new(pallet.C.X, 4.25f, pallet.C.Z), new(pallet.H.X, 3.75f, pallet.H.Z));
var plates = boxes.Where(b => b.Name.StartsWith("cargo-catwalk-") && b.H.Y > .059f && b.H.Y < .061f).ToArray();
Check(plates.Length == 8 && plates.All(b => !b.Intersects(shaft)) && pallet.H.X >= .55f && pallet.H.Z >= 1,
    "pallet platform clears both split floors", $"{pallet.H.X * 2:F2} x {pallet.H.Z * 2:F2} m");
var blueprintDir = Path.Combine(root, "docs", "blueprints");
using var register = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(blueprintDir, "drawing-list.json")));
var sheets = register.RootElement.GetProperty("drawings").EnumerateArray().ToArray();
Check(sheets.Length == 51 && sheets.Select(s => s.GetProperty("DrawingNumber").GetString()).Distinct().Count() == sheets.Length
    && sheets.All(s => File.Exists(Path.Combine(blueprintDir, s.GetProperty("RelativePath").GetString()!))),
    "51 unique indexed drawings");
var fab = Path.Combine(root, "CAL-MFG-002");
var manifestPath = Path.Combine(fab, "calypso-fab-manifest.json");
using var manifest = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
var parts = manifest.RootElement.GetProperty("Parts").EnumerateArray().ToDictionary(p => p.GetProperty("PartId").GetString()!);
var cuts = manifest.RootElement.GetProperty("Cuts").EnumerateArray().Select(c => c.GetProperty("PartId").GetString()!).ToArray();
var totals = manifest.RootElement.GetProperty("Totals");
Check(parts.Count == totals.GetProperty("PartCount").GetInt32() &&
    cuts.Distinct().Count() == cuts.Length && cuts.Length == totals.GetProperty("CutPartCount").GetInt32()
    && cuts.All(id => parts.TryGetValue(id, out var part) &&
        File.Exists(Path.Combine(fab, part.GetProperty("CutFileRelative").GetString()!))), "fabrication parts and cut paths",
    $"{parts.Count} parts, {cuts.Length} cuts");
static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
Check(Digest(manifestPath) == File.ReadAllText(manifestPath + ".sha256").Trim().ToLowerInvariant()
    && Digest(Path.Combine(fab,"bom.json")) == manifest.RootElement.GetProperty("ContentHashes").GetProperty("bom.json").GetString(),
    "final manifest and BOM digests");
var stations = ga.RootElement.GetProperty("stations");
var faces = new Dictionary<string,string>
{
    ["BOW-COLLISION"] = "Z_BRIDGE_AFT", ["CROSS-FORE"] = "Z_CROSS_FORE", ["CROSS-AFT"] = "Z_CROSS_AFT",
    ["CREW-AFT"] = "Z_CREW_AFT", ["ENG-FORE"] = "Z_ENG_FORE", ["ENG-AFT"] = "Z_ENG_AFT"
}.Select(kv =>
{
    var part = entities.Single(e => Name(e) == $"bh-{kv.Key}-plate");
    var zs = part.GetProperty("meshVertices").EnumerateArray().Select(v => Point(v).Z).ToArray();
    var zFromStem = (loa - zs.Max() - zs.Min()) / 2;
    var expected = stations.GetProperty(kv.Value).GetSingle();
    return new { bhId = kv.Key, station = kv.Value, zFromStem, expected };
}).ToArray();
Check(faces.All(f => Math.Abs(f.zFromStem - f.expected) < .001f), "bulkhead mesh stations against lock");
var table = new { id = "calypso-sot-bh-stations", sourceLock = Path.GetFileName(CalypsoInputs.Arrangement),
    sourceSha256 = Digest(CalypsoInputs.Arrangement), loaM = loa, faces };
File.WriteAllText(Path.Combine(root, "sot-table.json"), JsonSerializer.Serialize(table, new JsonSerializerOptions { WriteIndented = true }));
File.WriteAllText(Path.Combine(root, "arrangement-checks.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
return failures == 0 ? 0 : 1;

readonly record struct Box(string Name, Vector3 C, Vector3 H)
{
    public Vector3 Min => C - H;
    public Vector3 Max => C + H;
    // Separating-axis test, including the nine triangle edge / box edge axes.
    public bool IntersectsTriangle(Vector3 a, Vector3 b, Vector3 c)
    {
        a -= C; b -= C; c -= C;
        var extent = H - new Vector3(.001f);
        bool Separate(Vector3 axis)
        {
            var radius = Vector3.Dot(extent, Vector3.Abs(axis));
            var x = Vector3.Dot(a, axis);
            var y = Vector3.Dot(b, axis);
            var z = Vector3.Dot(c, axis);
            return Math.Min(x, Math.Min(y,z)) > radius || Math.Max(x,Math.Max(y,z)) < -radius;
        }
        if (Separate(Vector3.UnitX) || Separate(Vector3.UnitY) || Separate(Vector3.UnitZ)
            || Separate(Vector3.Cross(b-a,c-a))) return false;
        foreach (var edge in new[] { b-a, c-b, a-c })
            if (Separate(Vector3.Cross(edge, Vector3.UnitX)) || Separate(Vector3.Cross(edge, Vector3.UnitY))
                || Separate(Vector3.Cross(edge, Vector3.UnitZ))) return false;
        return true;
    }

    public bool Intersects(Box other)
    {
        var overlap = Vector3.Min(Max, other.Max) - Vector3.Max(Min, other.Min);
        return overlap.X > .001f && overlap.Y > .001f && overlap.Z > .001f;
    }
}