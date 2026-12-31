#!/usr/bin/env dotnet
// Run after --generate-only, --blueprints and --fab-release. UsesArr002 is true for accepted I/J/K.
// Static dimensional checks on emitted entities. No payload or pressure certification.
#:property TargetFramework=net11.0
#:property PublishAot=false
#:include ../Session/CalypsoInputs.cs
#:include ../Session/AccessInterlock.cs
#:include ../Session/GoodsMotion.cs
#:include ../Session/LockCycle.cs
#:include SternMotionFigure.cs
#:include CrownSheets.cs
#:include ../Session/RampAssembly.cs
#:include RampChecks.cs
#:include ../Session/BarrierState.cs
#:include ../Session/PassiveBarrier.cs
using System.Numerics;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CalypsoCad.Session;

if (!CalypsoInputs.UsesArr002)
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
static int DeckOf(JsonElement e) => e.TryGetProperty("level", out var level) ? level.GetInt32()
    : e.TryGetProperty("deck", out var deck) ? deck.GetInt32() : 0;
static Vector3 Point(JsonElement p) => new(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle());
bool HasMotionEnvelope(JsonElement e)=>e.TryGetProperty("properties",out var props) &&
    props.ValueKind==JsonValueKind.Object && props.TryGetProperty("motionEnvelope",out var motion) && motion.GetBoolean();
var boxes = entities.Where(e => e.GetProperty("kind").GetString() == "box" || HasMotionEnvelope(e)).Select(e =>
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
var crown=CalypsoInputs.Crown;
var finish = loa + hold.GetProperty(crown ? "C40_L" : "APRON_D").GetSingle();
var kRamp=CalypsoInputs.Ramp;
var sleds = boxes.Where(b => kRamp ? b.Name.StartsWith("hold-rigging-sled-") : b.Name.StartsWith("transfer-sled-")).ToArray();
var top = cargo.Max(c => c.Max.Y);
var floor = sleds.Min(s => s.Min.Y);
var aftLeaf = Part("ext-access-leaf-CARGO-AFT");
var ramp = crown ? new Box("roller deck",new(0,floor-aftLeaf.H.Z,-loa/2-aftLeaf.H.Y),
    new(aftLeaf.H.X,aftLeaf.H.Z,aftLeaf.H.Y)) : Part("ramp-aft");
var coamingHead = Part("coaming-aft-head").Min.Y;
var threshold = Part("coaming-aft-sill").Max.Y;
var gap = Part("coaming-aft-stbd").Min.X - Part("coaming-aft-port").Max.X;
Check(Math.Abs(gap - 14) < .001f && Math.Abs(coamingHead - threshold - 8.5f) < .001f,
    "finished cargo opening between coaming faces");
if(kRamp)
{
    var skin=Part("hold-rigging-sled-top-wear");
    Check(sleds.Length==3 && Math.Abs(skin.H.X*2-13.4f)<.001f && Math.Abs(skin.H.Z*2-12.192f)<.001f &&
        cargo.Count(c=>Math.Abs(c.Min.Y-skin.Max.Y)<.001f && c.Min.X>=skin.Min.X && c.Max.X<=skin.Max.X && Math.Abs(c.C.Z-skin.C.Z)<.001f)==5,
        "Common sled carries the five bottom containers");
}
else Check(sleds.Length == 5 && sleds.All(s => cargo.Count(c => Math.Abs(c.C.X - s.C.X) < .001f &&
    Math.Abs(c.Min.Y - s.Max.Y) < .001f && Math.Abs(c.C.Z - s.C.Z) < .001f && c.H.Z <= s.H.Z) == 1)
    && (crown ? ramp.H.Z*2 < finish-loa : ramp.H.Z * 2 >= hold.GetProperty("APRON_D").GetSingle() - .001f)
    && ramp.H.X * 2 >= width && sleds.All(s => s.H.Z <= (crown ? (finish-loa)/2+.001f : ramp.H.Z)), "five sleds and supported transfer span",
    $"{ramp.H.Z * 2:F3} m, {coamingHead - top:F3} m overhead");
var sweep = new Box("transfer", new(0, (floor + top) / 2, (loa - start - finish) / 2),
    new(kRamp ? sleds[0].H.X : width / 2, (top - floor) / 2, (finish - start) / 2));
bool Withdrawn(Box b) => crown && b.Name.StartsWith("aft-bearing-");
bool OnLeaf(Box b) => kRamp ? b.Name.StartsWith("ramp-foot-") || b.Name.StartsWith("ramp-jack-") || b.Name=="ramp-leaf-core" || b.Name.EndsWith("-sled-fore-lug") : crown && (b.Name.StartsWith("aft-distal-support") || b.Name.StartsWith("aft-rigging-eye"));
var obstacles = boxes.Where(b=>!OnLeaf(b)).Except(cargo).Except(sleds).Where(b => b.Name != "ext-access-leaf-CARGO-AFT" && b.Intersects(sweep));
var walls = entities.Where(e => e.GetProperty("kind").GetString() == "wall").Select(e =>
{
    var a = Point(e.GetProperty("a"));
    var b = Point(e.GetProperty("b"));
    var h = e.TryGetProperty("height", out var wallH) ? wallH.GetSingle() : 0f;
    var thickness = e.GetProperty("thickness").GetSingle();
    var normal = Vector3.Normalize(Vector3.Cross(b - a, Vector3.UnitY));
    return new Box(Name(e), (a + b + h * Vector3.UnitY) / 2,
        (Vector3.Abs(a - b) + h * Vector3.UnitY + thickness * Vector3.Abs(normal)) / 2);
}).ToArray();
var meshes = entities.Where(e => e.GetProperty("kind").GetString() == "mesh" && !HasMotionEnvelope(e)).Select(e =>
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
    "straight loaded sled sweep to receiving deck with aft leaf open, boxes, walls and triangles", string.Join(", ", hits));
Check(!entities.Any(e => Name(e).Contains("DOCK-FWD") || Name(e).Contains("collar-forward")) &&
    meshes.Where(m => m.Name is "ext-oml-hull" or "int-iml-hull").Count(m =>
        MeshHits(new Box("stem", new(0, 6.2f, loa / 2), new(.03f, .03f, .1f))).Contains(m.Name)) == 2,
    "closed bow and no bridge docking port");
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
    var hw=id.StartsWith("D") ? .60f : .50f;
    var hh=id.StartsWith("D") ? .9925f : id.StartsWith("STAIR") ? .95f : 1.05f;
    var clear = new Box(id, center + Vector3.UnitY * hh, across ? new(hw,hh,.2f) : new(.28f,hh,hw));
    var blocked = walls.Where(w => w.Intersects(clear)).Select(w => w.Name).Concat(MeshHits(clear)).ToArray();
    Check(blocked.Length == 0 && Math.Abs(Math.Max(size.X,size.Z) - 2*hw) < .001f &&
        Math.Abs(door.GetProperty("height").GetSingle() - 2*hh) < .001f, id + " liner and mesh aperture", string.Join(", ",blocked));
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
    var crossing = entities.Single(e => Name(e) == "CROSSING" && DeckOf(e) == deck);
    var z = crossing.GetProperty("points").EnumerateArray().Select(p => Point(p).Z).ToArray();
    var length = z.Max() - z.Min() - .15f;
    Check(Math.Abs(length - 2) < .001f, $"crossing between partition faces D{deck}", $"{length:F3} m");
}
foreach (var side in new[] { "P", "S" })
{
    var name = "D3-" + side;
    var a = Part(name + "-pressure-leaf-1");
    var b = Part(name + "-pressure-leaf--1");
    var leaf = new Box(name,(a.C+b.C)/2,a.H+Vector3.UnitZ*b.H.Z);
    var corners = Enumerable.Range(0, 4).Select(i => vertices[$"OML.{name}.{i}"]).ToArray();
    var aperture = entities.Single(e => Name(e) == name).GetProperty("footprint").EnumerateArray().Select(Point).ToArray();
    Check(corners.All(p => Math.Abs(p.Y - axis - aperture.Average(a => a.X)) < .001f
        && Math.Abs(leaf.C.Y + leaf.H.Y - (corners.Max(c => c.Z) - pad + .010f)) < .001f
        && Math.Abs((leaf.C.Y - leaf.H.Y) - (4.4f - .010f)) < .001f
        && Math.Abs(Math.Abs(p.X - pad - loa / 2 - leaf.C.Z) - leaf.H.Z) < .001f)
        && Math.Abs(Math.Abs(leaf.C.X) + .40f - Math.Abs(corners[0].Y - axis)) < .001f,
        name + " opening and OML aligned with 10 mm head lap and 10 mm deck rebate");
}
var steps = boxes.Where(b => b.Name.Contains("-tread-") && b.Name.Contains("STAIRS_P")).ToArray();
var headroom = steps.Min(step => boxes.Where(b => b.Min.Y > step.Max.Y + .01f &&
    Math.Abs(step.C.X - b.C.X) < b.H.X && Math.Abs(step.C.Z - b.C.Z) < b.H.Z)
    .Select(b => b.Min.Y - step.Max.Y).DefaultIfEmpty(12.9f - step.Max.Y).Min());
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
bool Grating(Box b)=>b.Name.StartsWith("pallet-lift-grate-") && !b.Name.EndsWith("-pinion");
var pallet = Part("pallet-lift-platform");
var shaft = new Box("pallet", new(pallet.C.X, 4.25f, pallet.C.Z), new(pallet.H.X, 3.75f, pallet.H.Z));
var plates = boxes.Where(b => b.Name.StartsWith("cargo-catwalk-") && b.H.Y > .059f && b.H.Y < .061f).ToArray();
Check(plates.Length == 8 && plates.All(b => !b.Intersects(shaft)) && (kRamp ? Math.Abs(pallet.H.X-.43f)<.001f && Math.Abs(pallet.H.Z-.83f)<.001f : pallet.H.X >= .55f && pallet.H.Z >= 1),
    "pallet platform clears both split floors", $"{pallet.H.X * 2:F2} x {pallet.H.Z * 2:F2} m");
bool HatchPart(Box b) =>
    b.Name.StartsWith("outfit-hatch-", StringComparison.Ordinal) ||
    b.Name.Contains("-gasket") || b.Name.Contains("-handle") || b.Name.Contains("-hinge-") ||
    b.Name.Contains("-dog-") || b.Name.Contains("-magnet") || b.Name.Contains("-accelerator-") ||
    b.Name.Contains("-sill") || b.Name.Contains("-lintel") || b.Name.Contains("-jamb-") ||
    b.Name.Contains("-rebate") || b.Name.Contains("-guide") || b.Name.Contains("-seat-") ||
    b.Name.EndsWith("-gate");
string[] Hits(Box volume, Func<Box,bool>? ignore = null, bool wallsToo = true) =>
    boxes.Where(b => !HatchPart(b) && !(ignore?.Invoke(b) ?? false) && b.Intersects(volume))
        .Concat(wallsToo ? walls.Where(w => w.Intersects(volume)) : [])
        .Select(b => b.Name).Concat(MeshHits(volume).Where(n => wallsToo || !(n.StartsWith("bh-") || n.StartsWith("w-")))).Distinct().ToArray();
void Clearance(Box volume, Func<Box,bool>? ignore = null)
{
    var obstructions = Hits(volume, ignore);
    Check(obstructions.Length == 0, volume.Name, string.Join(", ",obstructions.Take(8)));
}
var sillElevation = threshold;
var deployed = ramp with { C = new(0,floor-ramp.H.Y,-loa/2-ramp.H.Z) };
var slot = new Box("apron slide below the cargo deck",
    new(0,ramp.C.Y,(deployed.Min.Z+ramp.Max.Z)/2),new(ramp.H.X,ramp.H.Y,(ramp.Max.Z-deployed.Min.Z)/2));
bool Mechanism(Box b) => b == ramp || b == aftLeaf;
if (!crown)
{
Clearance(slot, Mechanism);
Clearance(new Box("apron lift to deck elevation", new(0,(floor+ramp.Min.Y)/2,deployed.C.Z),
    new(ramp.H.X,(floor-ramp.Min.Y)/2,ramp.H.Z)),Mechanism);
}
// The seated leaf first withdraws axially. The lower inboard edge then
// pivots aft. The complete sweep fits within the circumscribed prism.
var leafProperties = entities.Single(e => Name(e)==aftLeaf.Name).GetProperty("properties");
Check(leafProperties.GetProperty("releaseInhibit").GetString()!.Contains("mechanical") &&
      Enumerable.Range(0,32).All(f=>AccessInterlock.CanReleaseStern((f&1)!=0,(f&2)!=0,(f&4)!=0,
          (f&8)!=0,(f&16)!=0)==(f is 15 or 23 or 31)),
      "stern differential latch inhibits both manual and powered dog release");
var travel = hold.GetProperty("UNSEAT_TRAVEL").GetSingle();
var seat = hold.GetProperty("SEAT_WIDTH").GetSingle();
var gasket = boxes.Where(b=>b.Name.StartsWith("aft-seat-")).ToArray();
if(!kRamp) Check(gasket.Length==4 && gasket.All(b=>Math.Abs(b.Min.Z-aftLeaf.Max.Z)<.001f &&
    Math.Abs(b.Max.Z+loa/2)<.001f) && Math.Abs(gasket.Sum(b=>4*b.H.X*b.H.Y)-
    (4*aftLeaf.H.X*aftLeaf.H.Y-gap*(coamingHead-threshold)))<.001f &&
    boxes.Count(b=>b.Name.StartsWith(crown ? "aft-side-catch-" : "aft-draw-dog-"))==8 &&
    boxes.Count(b=>b.Name.StartsWith("aft-hinge-slide-"))==2,
    "continuous seated perimeter, draw dogs and bottom hinge slides");
if(!kRamp) Clearance(new Box("axial unseating",aftLeaf.C-Vector3.UnitZ*travel/2,aftLeaf.H+Vector3.UnitZ*travel/2),b=>b==aftLeaf || OnLeaf(b) || Withdrawn(b));
var liftStroke=crown ? hold.GetProperty("GUIDE_LIFT").GetSingle() : 0;
var pivot = new Vector3(0,aftLeaf.Min.Y+liftStroke,aftLeaf.Max.Z-travel);
var reach = 2 * MathF.Sqrt(aftLeaf.H.Y*aftLeaf.H.Y + aftLeaf.H.Z*aftLeaf.H.Z);
var doorArc = new Box("bottom hinge swing through 90 degrees",
    pivot + new Vector3(0, aftLeaf.H.Y-aftLeaf.H.Z, -reach/2),
    new(aftLeaf.H.X,aftLeaf.H.Y+aftLeaf.H.Z,reach/2));
if(!kRamp) Clearance(doorArc, b => b == aftLeaf || Withdrawn(b) || (crown && (b.Name.StartsWith("aft-distal-support") || b.Name.StartsWith("aft-rigging-eye"))));
var opened = new Box("lowered hatch",pivot - new Vector3(0,aftLeaf.H.Z,aftLeaf.H.Y),
    new(aftLeaf.H.X,aftLeaf.H.Z,aftLeaf.H.Y));
if (!crown) Check(leafProperties.GetProperty("hingeAxis").GetString()=="bottom-transverse" &&
    leafProperties.GetProperty("travelDegrees").GetInt32()==90 && pivot.Z < -loa/2 &&
    leafProperties.GetProperty("unseatTravelM").GetSingle()==travel &&
    Math.Abs(aftLeaf.Min.Y+seat-sillElevation)<.001f && !opened.Intersects(sweep) &&
    opened.Max.Y < slot.Min.Y && !opened.Intersects(deployed)
    && Math.Abs(deployed.Max.Y-floor)<.001f && Math.Abs(deployed.Max.Z+loa/2)<.001f,
    "apron passes above lowered hatch then lifts flush",$"{slot.Min.Y-opened.Max.Y:F3} m slide clearance");
foreach (var side in new[] {"P","S"})
{
    var port = openings["D3-"+side];
    var mate = port.GetProperty("properties").GetProperty("dockedTo").GetString();
    var collars = boxes.Where(b=>b.Name.StartsWith("sys-dock-D3-"+side+"-")).ToArray();
    Check(mate=="SEALED-TUNNEL" && collars.Length==4 &&
        collars.All(b=>Math.Abs(Math.Abs(b.C.X)-b.H.X-10.4f)<.001f),
        side+" mating seal on OML");
    var failuresForSide = 0;
    for (int flags=0;flags<512;flags++)
    {
        var docked = (flags&1)!=0;
        var seal = (flags&2)!=0;
        var equalized = (flags&4)!=0;
        var available = (flags&8)!=0;
        var sensors = (flags&16)!=0;
        var crewPressure = (flags&32)!=0;
        var pumpedDown = (flags&64)!=0;
        var peerConfirmed = (flags&128)!=0;
        var authorized = (flags&256)!=0;
        foreach(var request in Enumerable.Range(1,7))
        {
            var state = AccessInterlock.Command(request,docked,seal,equalized,available,sensors,crewPressure,pumpedDown,peerConfirmed,authorized:authorized);
            if ((state==1 && !authorized) || state is not (0 or 1 or 2 or 4) || (state!=0 && (!available || !sensors || state!=request))
                || (state==4 && (docked ? !seal || !equalized || !peerConfirmed : !pumpedDown))
                || (state is 1 or 2 && !crewPressure) || (state==2 && pumpedDown)) failuresForSide++;
        }
    }
    Check(failuresForSide==0,side+" airlock command safety over 3584 request and fault combinations");
}
Check(AccessInterlock.Command(1,false,false,true,true,true,true,false,false,authorized:true)==1 &&
      AccessInterlock.Command(2,false,false,true,true,true,true,false,false)==2 &&
      AccessInterlock.Command(4,true,true,true,true,true,false,false,true)==4 &&
      AccessInterlock.Command(4,false,false,true,true,true,false,true,false)==4,
      "normal inner, transfer, dock and EVA cycles enabled");
Check(Enumerable.Range(0,32).All(f=>
    AccessInterlock.CanCyclePressure(f&7,(f&8)!=0,(f&16)!=0)==(f==24) &&
    AccessInterlock.CanPressurizeHold((f&1)!=0,(f&2)!=0,(f&4)!=0,(f&8)!=0,(f&16)!=0)==(f==31)),
    "pressure changes inhibited on open, unproven or unpowered transitions");
if(kRamp)
{
    Check(!boxes.Any(b=>b.Name.EndsWith("lift-gate")||b.Name.EndsWith("lift-rail")||b.Name.StartsWith("pallet-chock-")) &&
        Math.Abs(pallet.Max.Y-floor)<.001f &&
        Enumerable.Range(0,16).All(f=>AccessInterlock.FlatGoodsTravel((f&1)!=0,(f&2)!=0,(f&4)!=0,(f&8)!=0)==(f==11)),
        "Flat flush goods platform, load secured, sweep clear and no riders");
    bool cycleOK=true;
    foreach(var phase in Enum.GetValues<AccessInterlock.Phase>())
    for(int flags=0;flags<32768;flags++)
    {
        bool Bit(int bit)=>(flags & (1<<bit))!=0;
        var state=AccessInterlock.GoodsCycle(phase,flags&7,(flags>>3)&7,Bit(6),Bit(7),Bit(8),
            Bit(9),Bit(10),!Bit(11),Bit(12),Bit(13),Bit(14));
        bool off=Bit(14) && phase is AccessInterlock.Phase.Idle or AccessInterlock.Phase.Arrived;
        bool ready=(flags&16383)==16383;
        cycleOK &= state.AmberMask==(off?0:7) && state.Sound==(phase==AccessInterlock.Phase.Warn)
            && state.Bed==(ready && phase==AccessInterlock.Phase.Bed)
            && state.Grating==(ready && phase==AccessInterlock.Phase.Grating);
    }
    Check(cycleOK,"Three-level warnings, obstruction and fault holds, drive exclusion and final lock feedback");
    Clearance(pallet,b=>b==pallet);
    Check(boxes.Count(b=>b.Name=="pallet-lift-mast")==1 && boxes.All(b=>!b.Name.StartsWith("pallet-guide-")),
        "Single mast on long edge");
    bool Travelling(Box b)=>b.Name is "pallet-lift-platform" or "pallet-lift-yoke" or "pallet-lift-carriage";
    var travelling=boxes.Where(Travelling).ToArray();
    var post=Part("pallet-lift-mast");
    Check(travelling.Length==3 && post.Max.X<pallet.Min.X && Math.Abs(post.C.Z-pallet.C.Z)<.001f &&
        post.Max.Y>8 && Math.Abs(pallet.Max.Y+7.5f-8)<.001f,"Outboard post and loaded travel to D+1");
    var web=Part("pallet-lift-yoke");
    Check(Math.Abs(web.C.Z-pallet.C.Z)<.001f && web.H.Z<=.0201f &&
        boxes.Where(Grating).All(b=>Math.Abs(b.C.Z-web.C.Z)-b.H.Z-web.H.Z>=.0099f) &&
        boxes.Count(b=>b.Name.StartsWith("pallet-lift-beacon-"))==3 &&
        boxes.Count(b=>b.Name.StartsWith("pallet-lift-sensor-"))==3,
        "40 mm web in 60 mm clear slot and three warning stations");
    foreach(var piece in travelling)
        Clearance(new Box(piece.Name+" full stroke",piece.C+3.75f*Vector3.UnitY,piece.H+3.75f*Vector3.UnitY),
            b=>Travelling(b)||Grating(b));
    float[] stops=[floor,4.4f,8f];
    foreach(int level in new[]{0,1})
    foreach(int side in new[]{-1,1})
    {
        var prefix=$"pallet-lift-grate-{level}-{side}-";
        var drive=$"pallet-lift-drive-{level}-{side}-";
        var hub=Part(drive+"shaft");
        var ledge=Part(drive+"ledge");
        var bars=boxes.Where(b=>Grating(b)&&b.Name.StartsWith(prefix)).ToArray();
        float landing=stops[level+1];
        Check(bars.Length==17 && bars.All(b=>Math.Abs(b.Max.Y-landing)<.001f && Math.Abs(b.Min.Y-ledge.Max.Y)<.001f)
            && Math.Abs(hub.C.Y-landing)<.001f && Math.Abs(hub.C.X-pallet.Min.X+GoodsMotion.Pivot)<.001f &&
            meshes.Count(m=>m.Name.StartsWith(drive))==4,prefix+"flush bars, support ledge and geared screw");
        Clearance(new Box(prefix+"swing",new(hub.C.X+.474f,landing+.45f,pallet.C.Z-side*.46f),new(.474f,.495f,.43f)),
            b=>Travelling(b)||b.Name.StartsWith(prefix));
        // The whole moving crank and pivoted barrel occupy an outboard pocket.
        var pocket=new Box(drive+"stroke",new(hub.C.X+.09f,landing-.195f,pallet.C.Z-side*.958f),new(.14f,.37f,.038f));
        var block=Hits(pocket,b=>b==hub).Where(n=>!n.StartsWith(drive)).ToArray();
        bool valid=true;
        float previous=0;
        for(int i=0;i<=360;i++)
        {
            var (a,b)=GoodsMotion.Drive(i*MathF.PI/720);
            float length=Vector2.Distance(a,b);
            float lever=Math.Abs(a.X*b.Y-a.Y*b.X)/length;
            valid &= length>previous && lever>.097f && length>=.2939f && length<.5281f;
            previous=length;
        }
        Check(valid && block.Length==0,drive+"294 to 528 mm pin distance, positive leverage and clear pocket",string.Join(", ",block));
    }
    foreach(int from in new[]{0,1,2})
    foreach(int to in new[]{0,1,2})
    {
        if(from==to)continue;
        bool clear=true;
        int poses=0;
        GoodsMotion.Pose? last=null;
        foreach(var q in GoodsMotion.Route(from,to))
        {
            if(last is {} prev && prev.Bed!=q.Bed && (prev.Lower!=q.Lower||prev.Upper!=q.Upper))clear=false;
            last=q;poses++;
            foreach(int level in new[]{0,1})
            {
                float landing=stops[level+1],fraction=level==0?q.Lower:q.Upper;
                if(fraction!=1 && q.Bed>landing-GoodsMotion.Below+.0001f && q.Bed<landing+GoodsMotion.Above-.0001f)clear=false;
                float angle=fraction*MathF.PI/2;
                // Conservative bounds of either complete wing in its local
                // hinge plane, including the underside as it rises.
                float wingReach=GoodsMotion.Leaf*MathF.Cos(angle)+.045f*MathF.Sin(angle);
                float wingTop=landing+GoodsMotion.Leaf*MathF.Sin(angle);
                float bottom=landing-.045f*MathF.Cos(angle);
                float hinge=pallet.Min.X-GoodsMotion.Pivot;
                bool HitsWing(float low,float high,float left,float right,float halfZ)=>
                    low<wingTop && high>bottom && left<hinge+wingReach && right>hinge && halfZ>GoodsMotion.Slot/2;
                clear &= wingReach<.95f && !HitsWing(q.Bed,q.Bed+1.95f,pallet.C.X-.4f,pallet.C.X+.4f,.8f) &&
                    travelling.All(part=>!HitsWing(part.Min.Y+q.Bed-floor,part.Max.Y+q.Bed-floor,part.Min.X,part.Max.X,part.H.Z));
            }
        }
        Check(clear && last is {} endPose && Math.Abs(endPose.Bed-stops[to])<.001f &&
            endPose.Lower==(to==1?1:0) && endPose.Upper==(to==2?1:0),
            $"Loaded lift D{from-1} to D{to-1}, bed stopped throughout each screw stroke",$"{poses} poses");
    }
}
else Check(boxes.Count(b=>b.Name.EndsWith("lift-gate"))==3 && boxes.Count(b=>b.Name.StartsWith("pallet-chock-"))==2 &&
      Enumerable.Range(0,64).All(f=>AccessInterlock.GoodsTravel(f&7,(f&8)!=0,(f&16)!=0,(f&32)!=0)==(f==47)),
      "goods travel requires all three gates, restraint, no rider and power");
var elevator = ga.RootElement.GetProperty("circulation").GetProperty("verticalAccess").GetProperty("elevator");
var payload = elevator.GetProperty("testLoad");
var moverLength = payload.GetProperty("moverLength").GetSingle();
var loadWidth = payload.GetProperty("pallet")[1].GetSingle();
var occupied = payload.GetProperty("standingSquare").GetSingle();
var entryZ = Part("outfit-ELEV_S-door-sill-d0").C.Z;
var leaves=boxes.Where(b=>b.Name.StartsWith("outfit-ELEV_S-") && b.Name.Contains("door-leaf")).ToArray();
var parked=leaves.Select(b=>b with {C=new(b.C.X,b.C.Y,entryZ-.76f)}).ToArray();
Check(leaves.Length==8 && parked.All(b=>b.Max.Z<entryZ-.5f && parked.Count(p=>p.Intersects(b))==1),
    "landing and car doors telescope aft on separate tracks");
foreach(var leaf in leaves)
{
    var distance=leaf.C.Z-entryZ+.76f;
    Clearance(new Box(leaf.Name+" travel",leaf.C-Vector3.UnitZ*distance/2,leaf.H+Vector3.UnitZ*distance/2),b=>b==leaf);
}
var passengerZ = car.C.Z - car.H.Z + .10f + occupied/2;
var freight = new Box("pallet and parked tiller",new(car.C.X,car.Max.Y+.95f,entryZ),new(moverLength/2,.95f,loadWidth/2));
var occupants = new[] {-.4f,.4f}.Select(x => new Box("occupant",new(car.C.X+x,car.Max.Y+.95f,passengerZ),
    new(occupied/2,.95f,occupied/2))).ToArray();
var carParts = boxes.Where(b=>b.Name.StartsWith("outfit-ELEV_S-car-")).ToArray();
Check(occupants.All(p=>!p.Intersects(freight)) && !occupants[0].Intersects(occupants[1])
    && occupants.Append(freight).All(p=>carParts.All(b=>!b.Intersects(p)) &&
        p.Min.X>=car.Min.X && p.Max.X<=car.Max.X && p.Min.Z>=car.Min.Z && p.Max.Z<=car.Max.Z)
    && moverLength>=1.2f && loadWidth>=.8f && occupied>=.55f && payload.GetProperty("people").GetInt32()==2,
    "EUR pallet, mover with upright handle, two standing positions inside closed car");
foreach(var deck in new[]{-1,0,1})
{
    var landing = Part("outfit-ELEV_S-door-sill-d"+deck);
    var approach = new Box($"lift approach D{deck}",new((freight.Max.X-.65f)/2,landing.Max.Y+1f,entryZ),
        new((freight.Max.X+.65f)/2,.94f,loadWidth/2));
    Clearance(approach,b=>b.Name.Contains("ELEV_S") && b.Name.Contains("door-leaf"));
    Check(Math.Abs(landing.C.Z-entryZ)<.001f && landing.H.Z*2>=loadWidth,"lift landing alignment D"+deck);
}
foreach(var side in new[]{"port","stbd"})
foreach(var level in new[]{0,1})
foreach(var prefix in new[]{"eng-"+side+"-"+level+"-ladder","cargo-catwalk-"+(level==0?"d0":"dp1")+"-ladder-"+side})
{
    var rungs=boxes.Where(b=>b.Name.StartsWith(prefix+"-rung-")).OrderBy(b=>b.C.Y).ToArray();
    Check(rungs.Length>=11 && rungs.Zip(rungs.Skip(1)).All(p=>p.Second.C.Y-p.First.C.Y<=.33f)
        && rungs.All(b=>b.H.X>=.29f),prefix+" rung continuity");
    var r=rungs[0];
    var y0=level==0?.5f:4.4f;
    var y1=level==0?4.4f:8;
    var dz=prefix.StartsWith("eng")?-.26f:.33f;
    Clearance(new Box(prefix+" climb",new(r.C.X,(y0+y1)/2+.85f,r.C.Z+dz),new(.26f,(y1-y0)/2+.75f,.20f)),
        b=>b.Name.Contains("ladder-gate") || b.Name.EndsWith("-gate"));
}
foreach(var level in new[]{0,1})
{
    var bridge=Part($"eng-bridge-{level}");
    Clearance(new Box($"engineering transverse route D{level}",bridge.C+Vector3.UnitY*1.11f,new(4.2f,1.04f,.39f)));
}
var rack = Part("service-rack");
Clearance(new Box("service rack withdrawal",rack.C-new Vector3(.55f,0,0),rack.H+new Vector3(.55f,0,0)),b=>b==rack);

// Cut the inner manufacturer loft at each occupied corner and station seam.
// Manufacturer axes are longitudinal, athwart, up. CAD uses athwart, up, forward.
var loft = rings.GetProperty("IML").EnumerateArray().Select(r =>
    Ring("IML",r.GetProperty("id").GetString()!).Select(p => new Vector3(p.Y-axis,p.Z-pad,p.X-pad-loa/2)).ToArray()).ToArray();
(float bottom,float top) Envelope(float x, float z)
{
    var i=1;
    while (i<loft.Length-1 && z<loft[i][0].Z) i++;
    var a=loft[i-1]; var b=loft[i];
    var t = (z-a[0].Z)/(b[0].Z-a[0].Z);
    if(t<-.002f || t>1.002f) return (100,-100);
    var lo=100f; var hi=-100f;
    for(int k=0;k<a.Length;k++)
    {
        var j=(k+1)%a.Length;
        var p=Vector3.Lerp(a[k],b[k],t);
        var q=Vector3.Lerp(a[j],b[j],t);
        if(x<Math.Min(p.X,q.X)-.001f || x>Math.Max(p.X,q.X)+.001f || Math.Abs(q.X-p.X)<.0001f) continue;
        var y=p.Y+(q.Y-p.Y)*(x-p.X)/(q.X-p.X);
        lo=Math.Min(lo,y);hi=Math.Max(hi,y);
    }
    return (lo,hi);
}
if(crown)
{
    var space=entities.Single(e=>e.GetProperty("kind").GetString()=="space" && Name(e)=="HOLD");
    var profile=space.GetProperty("meshVertices").EnumerateArray().Select(Point).ToArray();
    var triangles=space.GetProperty("meshIndices").EnumerateArray().Select(i=>i.GetInt32()).ToArray();
    double Solid(Vector3[] pts,int[] indices)
    {
        var edges=new Dictionary<(int,int),int>();double sum=0;
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=pts[indices[i]];var b=pts[indices[i+1]];var c=pts[indices[i+2]];
            if(Vector3.Cross(b-a,c-a).Length()<.000001f)return double.NaN;
            sum+=Vector3.Dot(a-pts[0],Vector3.Cross(b-pts[0],c-pts[0]))/6d;
            for(int j=0;j<3;j++)
            {
                var edge=(indices[i+j],indices[i+(j+1)%3]);
                if(!edges.TryAdd(edge,1))return double.NaN;
            }
        }
        return edges.Keys.All(e=>edges.ContainsKey((e.Item2,e.Item1))) ? sum : double.NaN;
    }
    var profiled=entities.Where(HasMotionEnvelope).ToArray();
    Check(profiled.Length==44 && profiled.All(e=>Solid(e.GetProperty("meshVertices").EnumerateArray().Select(Point).ToArray(),
        e.GetProperty("meshIndices").EnumerateArray().Select(i=>i.GetInt32()).ToArray())>0),
        "32 rounded leaves and 12 complementary sliding halves are closed solids");
    bool Fits(Vector3 p)
    {
        var h=Envelope(p.X,p.Z);
        return p.Y>=h.bottom-.001f && p.Y<=h.top+.001f;
    }
    var gross=Solid(profile,triangles);
    Check(profile.All(Fits) && Math.Abs(gross-3707.454278)<.02 && Math.Abs(profile.Max(p=>p.Y)-12.392f)<.001f &&
        Math.Abs(profile.Min(p=>p.Y)-.5f)<.001f && Math.Abs(space.GetProperty("height").GetSingle()-11.892f)<.001f,
        "closed hold vs independent STEP volume",$"{gross:F4} m3");
    var liners=meshes.Where(m=>m.Name.StartsWith("liner-") || m.Name.StartsWith("wc-")).ToArray();
    foreach(var m in liners)
        Check(Solid(m.Vertices,m.Indices)>0 && m.Vertices.All(Fits),m.Name+" oriented solid inside IML");
    var corner=Envelope(7.9f,loa/2-55.25f).top-8;
    Check(Math.Abs(corner-4.289363f)<.001f && Math.Abs(Envelope(0,loa/2-55.25f).top-12.392f)<.001f &&
        liners.Length>=7 && profile.Any(p=>Math.Abs(p.X-7.9f)<.001f && Math.Abs(p.Y-8-corner)<.001f),
        "upper mezzanine crown and edge headroom",$"{corner:F4} m edge");
    var door=Part("wc-sliding-leaf");var step=boxes.Where(b=>b.Name.StartsWith("wc-foot-")).ToArray();
    var pan=Part("wc-pan");var reservoir=Part("brown-water-tank");
    Check(Math.Abs(door.Min.X-7.825f)<.001f && Math.Abs(door.Min.Y-.95f)<.001f &&
        Math.Abs(door.H.Z-.275f)<.001f && Math.Abs(door.H.Y-.9f)<.001f &&
        boxes.Where(b=>b.Name.StartsWith("wc-") && b.Max.Y>floor).All(b=>b.Min.X>=door.Min.X-.001f) &&
        step.Length==2 && step.All(b=>Math.Abs(b.Max.Y-.725f)<.001f && Math.Abs(2*b.H.Z-.225f)<.001f) &&
        Part("wc-handhold").Max.Z<door.Min.Z && reservoir.Max.Y<floor && pan.Min.X>reservoir.Max.X,
        "raised utility recess and flush privacy door");
    Clearance(new Box("WC fore pocket travel",door.C+new Vector3(.035f,0,door.H.Z),door.H+Vector3.UnitZ*door.H.Z),b=>b==door);
    foreach(var item in boxes.Where(b=>b.Name.StartsWith("wc-") || b.Name=="brown-water-tank" || b.Name.StartsWith("recreation-")))
    {
        var clashes=Hits(item,b=>b==item).ToArray();
        Check(clashes.Length==0,item.Name+" installed clearance",string.Join(", ",clashes.Take(6)));
    }
    if(kRamp)
    {
        var motion=new RampAssembly(hold);
        RampChecks.Verify(root,entities,boxes,walls,meshes,motion,loa,Check);
        new CrownSheets().Write(root,loa,boxes,profile,liftStroke,0,0,motion);
    }
    else
    {
    var lips=boxes.Where(Withdrawn).ToArray();
    Check(lips.Length==4 && lips.All(b=>Math.Abs(b.Max.Z-aftLeaf.Min.Z)<.001f) &&
        Math.Abs(lips.Sum(b=>4*b.H.X*b.H.Y)-gasket.Sum(b=>4*b.H.X*b.H.Y))<.001f &&
        boxes.Count(b=>b.Name.StartsWith("aft-manual-drive-"))==2 &&
        boxes.Count(b=>b.Name.StartsWith("aft-rigging-eye-"))==2,
        "four-sided pressure reaction opposite the reverse seat and independent manual drives");
    var supports=boxes.Where(b=>b.Name.StartsWith("aft-distal-support-")).ToArray();
    var incline=hold.GetProperty("INCLINE_DEG").GetSingle()*MathF.PI/180;
    // All four lips unlock after equalization. The head stop clears
    // the support pockets before lift. Side retainers clear the loaded
    // edge before the outward stroke. Check every attached sweep as a
    // conservative prism about the moving bottom trunnion.
    var gear=boxes.Where(OnLeaf).Append(aftLeaf).ToArray();
    var swingRadius=gear.Max(b=>MathF.Sqrt(MathF.Pow(b.Max.Y-aftLeaf.Min.Y,2)+MathF.Pow(aftLeaf.Max.Z-b.Min.Z,2)));
    var depth=gear.Max(b=>aftLeaf.Max.Z-b.Min.Z);
    var low=floor-depth-swingRadius*MathF.Sin(incline);
    var far=aftLeaf.Max.Z-travel-swingRadius;
    var near=Math.Max(aftLeaf.Max.Z,pivot.Z+depth*MathF.Sin(incline));
    var upper=floor+swingRadius;
    var swept=new Box("complete ramp motion including pocketed supports",
        new(0,(upper+low)/2,(near+far)/2),new(aftLeaf.H.X,(upper-low)/2,(near-far)/2));
    Clearance(swept,b=>OnLeaf(b) || b==aftLeaf || Withdrawn(b));
    var travelChecks=Enumerable.Range(0,96).All(n=>{
        float angle=(MathF.PI/2+incline)*n/95;
        return gear.All(b=>new[]{b.Min.Y,b.Max.Y}.All(y=>new[]{b.Min.Z,b.Max.Z}.All(z=>{
            float rise=y-aftLeaf.Min.Y,normal=aftLeaf.Max.Z-z;
            float vertical=floor+rise*MathF.Cos(angle)-normal*MathF.Sin(angle);
            float station=pivot.Z-rise*MathF.Sin(angle)-normal*MathF.Cos(angle);
            return vertical>=low-.001 && vertical<=upper+.001 && station<=-loa/2 && station>=far-.001;
        })));
    });
    Check(travelChecks && supports.All(b=>b.Max.Y<aftLeaf.Max.Y && b.Min.Y>aftLeaf.C.Y) &&
        Math.Abs(leafProperties.GetProperty("guidedRiseM").GetSingle()-liftStroke)<.001f &&
        boxes.Where(b=>b.Name.StartsWith("aft-side-catch-")).All(b=>Math.Abs(b.C.X)-b.H.X>=aftLeaf.H.X-.001),
        "guided carriage, side pockets and 96 poses through inclined position");
    var unitLength=cargo.Max(b=>b.H.Z);
    var loadGap=2*unitLength-2*deployed.H.Z;

    Check(loadGap>0 && loadGap<deployed.H.Z && supports.All(b=>b.C.Y-aftLeaf.Min.Y>unitLength) &&
        Math.Abs(deployed.Max.Y-floor)<.001f && !deployed.Intersects(sweep),
        "horizontal receiving deck continuous under sled overhang",$"{loadGap:F3} m outboard");    var span=2*ramp.H.Z;
    new CrownSheets().Write(root,loa,boxes,profile,liftStroke,incline,hold.GetProperty("SUPPORT_LENGTH").GetSingle());
    Check(!boxes.Any(b=>b.Name=="ramp-aft") && supports.Length==2 && supports.All(b=>b.Max.Z<=aftLeaf.Min.Z+.001f) &&
        Math.Abs(opened.Max.Y-floor)<.001f && Math.Abs(deployed.Max.Z+loa/2)<.001f &&
        Math.Abs(span-8.58f)<.001f && incline>0 && incline<MathF.PI/2 &&
        !opened.Intersects(sweep) && (finish-loa)>span && leafProperties.GetProperty("hingeAxis").GetString()=="bottom-transverse",
        "supported single-leaf RollerDeck, guided lift to flush and incline",
        $"{span:F3} m leaf, {finish-loa-span:F3} m on receiving deck, {span*Math.Sin(incline):F3} m drop");
}
}
var spaces=entities.Where(e=>e.GetProperty("kind").GetString()=="space").ToArray();
var outside=new List<string>();
foreach(var space in spaces)
{
    var points=space.GetProperty("points").EnumerateArray().Select(Point).ToArray();
    var spaceHeight=space.GetProperty("height").GetSingle();
    var deficit=0f;
    for(int i=0;i<points.Length;i++)
    {
        var a=points[i];var b=points[(i+1)%points.Length];
        var samples=loft.Select(r=>r[0].Z).Where(z=>z>Math.Min(a.Z,b.Z) && z<Math.Max(a.Z,b.Z))
            .Select(z=>(z-a.Z)/(b.Z-a.Z)).Append(0f).Append(.5f);
        foreach(var t in samples)
        {
            var p=Vector3.Lerp(a,b,t);
            var (low,high)=Envelope(p.X,p.Z);
            var required = Name(space)=="LOUNGE" ? 2.1f : crown && Name(space)=="HOLD" ? high-p.Y : spaceHeight;
            deficit=Math.Max(deficit,Math.Max(low-p.Y,p.Y+required-high));
        }
    }
    if(deficit>.002f) outside.Add($"{Name(space)} {deficit:F3}");
}
Check(outside.Count==0,"occupied space plan edges and non-vaulted ceilings vs IML",string.Join(", ",outside));
foreach(var level in new[]{-1,0,1})
{
    var deckUp=new[]{.5f,4.4f,8f}[level+1];
    foreach(var side in new[]{-1,1})
    {
        var x=side*6.2f;
        Clearance(new Box($"corridor transport D{level} side {side}",new(x,deckUp+.88f,-1.65f),new(.35f,.78f,13.65f)));
    }
}
foreach(var id in new[]{"INF-P","GAL-S","UTILITY-P-DKM1","UTILITY-S-DKM1","ENG-S-DK0","ENG-P-DK0","ENG-S-DKP1","ENG-P-DKP1","ENG-S-DKM1","ENG-P-DKM1"})
{
    var points=openings[id].GetProperty("footprint").EnumerateArray().Select(Point).ToArray();
    var center=points.Aggregate(Vector3.Zero,(a,b)=>a+b)/points.Length;
    Clearance(new Box(id+" equipment entry",new(Math.Sign(center.X)*5.05f,center.Y+.88f,center.Z),new(1.1f,.78f,.35f)));
}
Clearance(new Box("loaded pallet lift shaft",new(pallet.C.X,5.225f,pallet.C.Z),new(.4f,4.725f,.8f)),
    b=>Grating(b)||b.Name.StartsWith("pallet-chock-"));
foreach (var level in new[]{-1,0,1})
{
    var y=new[]{.5f,4.4f,8f}[level+1]+.88f;
    Clearance(new Box($"transfer crossing D{level}",new(0,y,12.55f),new(6.54f,.78f,.35f)));
    Clearance(new Box($"lift link D{level}",new(0,y,(12.2f+entryZ)/2),new(.35f,.78f,(entryZ-12.2f)/2+.35f)));
    if(kRamp)
        Clearance(new Box($"Inboard pallet and mover loading D{level} (mats stowed)",new(pallet.C.X+1,y+.06f,pallet.C.Z),new(1.40f,.92f,.80f)),
            b=>level==1 && b.Name=="recreation-interlocking-mats");
    else Clearance(new Box($"goods loading D{level}",new(pallet.C.X,y+.06f,pallet.C.Z+1.05f),new(.40f,.78f,1.85f)),
        b=>b.Name.EndsWith("lift-gate") || b.Name.StartsWith("pallet-chock-"));
}
foreach(var pair in openings.Where(p=>p.Key.StartsWith("CREW") || p.Key.StartsWith("PAX")))
{
    var points=pair.Value.GetProperty("footprint").EnumerateArray().Select(Point).ToArray();
    var center=points.Aggregate(Vector3.Zero,(a,b)=>a+b)/points.Length;
    if(kRamp)
    {
        var roomId=pair.Value.GetProperty("properties").GetProperty("connects")[1].GetString();
        var room=spaces.Single(r=>Name(r)==roomId);
        var xs=room.GetProperty("points").EnumerateArray().Select(p=>Point(p).X).ToArray();
        float cabinMid=(xs.Min()+xs.Max())/2;
        var closed=Point(pair.Value.GetProperty("properties").GetProperty("closedCenter"));
        Check(Math.Abs(center.X-cabinMid)<.001f && Math.Abs(closed.X-cabinMid)<.001f &&
            Math.Abs(points.Max(p=>p.X)-points.Min(p=>p.X)-1)<.001f,
            pair.Key+" opening and closed leaf centered on cabin", $"{cabinMid:F3} m");
    }
    Clearance(new Box(pair.Key+" transfer",new(center.X,center.Y+.88f,11.77f),new(.35f,.78f,.95f)));
}
Clearance(new Box("empty hold yard route",new(kRamp ? 5.55f : 6.2f,1.38f,-24.8f),new(.35f,.78f,9.9f)),
    b=>cargo.Contains(b)||sleds.Contains(b)||b==aftLeaf||OnLeaf(b));
Clearance(new Box("lower engineering crossover",new(0,1.38f,-11.65f),new(4.5f,.78f,.35f)));
foreach (var side in new[]{-1,1})
{
    Clearance(new Box($"suited D1 approach {side}",new(side*7.64f,5.44f,12.91f),new(1.46f,.95f,.38f)),b=>b.Name.StartsWith("D1-") && b.Name.Contains("-pressure-leaf-"));
    Clearance(new Box($"suited D2 transfer {side}",new(side*8.58f,5.44f,11.5f),new(.38f,.95f,1.66f)),b=>b.Name.Contains("-pressure-leaf"));
    Clearance(new Box($"suited D3 transfer {side}",new(side*9.92f,5.44f,10.05f),new(1.20f,.95f,.38f)),
        b=>b.Name.Contains("-pressure-leaf"));
}
foreach(var level in new[]{0,1})
foreach(var side in new[]{-1,1})
{
    var y=(level==0 ? 4.4f : 8f)+1.08f;
    Clearance(new Box($"ENG bridge connection {side} D{level}",new(side*3.96f,y,-11.75f),new(.35f,1.04f,1.05f)));
}
foreach(var (id,opening) in openings)
{
    var properties=opening.GetProperty("properties");
    if(!properties.TryGetProperty("mechanism",out var kind)) continue;
    if(kind.GetString()=="slam-shut")
    {
        var hinge=Point(properties.GetProperty("pivot"));
        var closed=Point(properties.GetProperty("closedCenter"));
        var rest=Point(properties.GetProperty("parkedCenter"));
        var leaf=Part(id+"-swing-leaf");
            var parkedHits = Hits(leaf with { Name = id+" parked" }, b=>b==leaf || HatchPart(b) || b.Name.StartsWith(id+"-") || b.Name.StartsWith("deck-sandwich-") || b.Name.StartsWith("passage-sheet-"), wallsToo:false);
            Check(parkedHits.Length==0, id+" parked", string.Join(", ", parkedHits.Take(8)));
            var swingHits = Hits(new Box(id+" swing",leaf.C,leaf.H+new Vector3(.002f)), b=>b==leaf || HatchPart(b) || b.Name.StartsWith(id+"-") || b.Name.StartsWith("deck-sandwich-") || b.Name.StartsWith("passage-sheet-"), wallsToo:false);
            Check(swingHits.Length==0, id+" swing", string.Join(", ", swingHits.Take(8)));
            var hatchGasket=Part(id+"-gasket");
            var hingePin=Part(id+"-hinge-0-pin");
            var seatOff=properties.GetProperty("seatOffM").GetSingle();
            var openingCenter=opening.GetProperty("footprint").EnumerateArray().Select(Point).Aggregate(Vector3.Zero,(a,b)=>a+b)
                / opening.GetProperty("footprint").GetArrayLength();
            var closedPlan=new Vector3(closed.X-openingCenter.X,0,closed.Z-openingCenter.Z);
            Check(Math.Abs(closedPlan.Length()-seatOff)<.003f && Math.Abs(Vector3.Distance(closed,hatchGasket.C)-(.026f+.002f))<.02f &&
                Math.Abs(hingePin.C.Y-(closed.Y-leaf.H.Y+.18f))<.05f,
                id+" closed leaf seats on the gasket", $"seat {closedPlan.Length():F3} m, gasket gap {Vector3.Distance(closed,hatchGasket.C):F3} m");
    }
    else
    {
        var normal=id.StartsWith("D2-") ? -Vector3.UnitZ : (id.EndsWith("-P") ? 1 : -1)*Vector3.UnitX;
        var along=id.StartsWith("D2-") ? Vector3.UnitX : -Vector3.UnitZ;
        foreach(var sign in new[]{-1,1})
        {
            var panel=Part(id+"-pressure-leaf-"+sign);
            var offset=id.StartsWith("D1-") ? normal*-.020f : normal*.055f;
            var slide=id.StartsWith("D1-") ? -Vector3.UnitZ : sign*along;
            Clearance(new Box(panel.Name+" unseat",panel.C+offset/2,panel.H+Vector3.Abs(offset)/2),
                b=>b==panel || HatchPart(b) || b.Name.Contains("-deck") || b.Name.StartsWith("deck-sandwich-") || b.Name.StartsWith("bh-"));
            var track=id.StartsWith("D1-") ? normal*-.025f : Vector3.Zero;
            var slideBox=new Box(panel.Name+" slide",panel.C+offset+track+slide*.31f,panel.H+Vector3.Abs(track)+Vector3.Abs(slide)*.31f);
            if(id.StartsWith("D1-"))
            {
                var slideHits=Hits(slideBox, b=>b==panel || b.Name.StartsWith(id+"-pressure-leaf-") || HatchPart(b) || b.Name.Contains("-deck") || b.Name.StartsWith("deck-sandwich-") || b.Name.StartsWith("bh-") || b.Name.Contains("-threshold-"), wallsToo:false);
                Check(slideHits.Length==0, slideBox.Name, string.Join(", ", slideHits.Take(8)));
            }
            else Clearance(slideBox, b=>b==panel || HatchPart(b) || b.Name.Contains("-deck") || b.Name.StartsWith("deck-sandwich-") || b.Name.StartsWith("bh-"));
        }
    }
}
// A compact steerable mover with the operator behind the upright tiller.
// Bound every yaw angle by the diagonal of the combined plan rectangle.
var study=ga.RootElement.GetProperty("operations").GetProperty("transportStudy");
var cargoTest=study.GetProperty("freight");
var loaded=cargoTest.GetProperty("palletHeight").GetSingle()+cargoTest.GetProperty("lift").GetSingle();
var wheelbase=moverLength+cargoTest.GetProperty("operatorDepth").GetSingle();
var radius=MathF.Sqrt(wheelbase*wheelbase+loadWidth*loadWidth)/2;
foreach(var side in new[]{"P","S"})
{
    var sign=side=="P" ? -1 : 1;
    var moving=boxes.Where(b=>b.Name.Contains("-pressure-leaf") && b.Name.StartsWith("D") &&
        b.Name.Contains("-"+side+"-")).ToArray();
    var retracted=moving.Select(b=>{
        var dir=b.Name.EndsWith("--1") ? -1 : 1;
        return b with { C=b.C+(b.Name.StartsWith("D2-") ? new Vector3(dir*.62f,0,-.055f) : b.Name.StartsWith("D1-") ? new Vector3(-sign*.025f,0,dir<0 ? -1.22f : -.62f) : new Vector3(-sign*.055f,0,-dir*.62f)) };
    }).ToArray();
    void Freight(string name,float x,float z,float hx,float hz)
    {
        var path=new Box(side+" "+name,new(sign*x,4.42f+loaded/2,z),new(hx,loaded/2,hz));
        var interference=Hits(path,b=>moving.Contains(b) || HatchPart(b))
            .Concat(retracted.Where(b=>path.Intersects(b)).Select(b=>b.Name)).ToArray();
        Check(interference.Length==0,path.Name,string.Join(", ",interference.Take(6)));
    }
    Freight("freight through D1",7.3f,12.91f,2.1f,.40f);
    Freight("A staging",8.35f,12.74f,1.05f,.64f);
    Freight("A turn",8.3925f,12.98f,radius,radius);
    Freight("A alignment",8.465f,12.98f,.515f,1.05f);
    Freight("freight through D2",8.58f,11.515f,.4f,2.515f);
    Freight("B turn",8.58f,10.05f,radius,radius);
    Freight("freight through D3 to tunnel",10.2f,10.05f,2.67f,.4f);
}
var ratedDoors=openings.Where(pair=>pair.Value.GetProperty("properties").TryGetProperty("mechanism",out _)).ToArray();
var protection=study.GetProperty("hatchProtection");
var pressure=protection.GetProperty("differentialKPa").GetSingle();
var schedule=File.ReadAllText(Path.Combine(root,"docs","internals","CAL-INT-SCH-001.html"));
Check(ratedDoors.Length==38 && schedule.Split("slam-shut").Length==33 && schedule.Split("opposed-sliding").Length==5 &&
    schedule.Split("stacked-aft-sliding").Length==3 &&
    ratedDoors.All(pair=>schedule.Contains(pair.Key) && pair.Value.GetProperty("properties").GetProperty("retention")
        .GetString()!.Contains("both directions")), "32 swinging and six sliding pressure boundaries scheduled");
foreach(var group in ratedDoors.GroupBy(d=>d.Value.GetProperty("properties").GetProperty("seatToward").GetString()))
{
    var doorsInZone=group.ToArray();
    var size=group.Key switch {"HOLD"=>6,"CROSSING"=>10,"SPACE"=>2,"STAIRS_P"=>3,"ENG"=>6,"UTILITY_M1"=>2,"STORE_P1"=>2,_=>1};
    var cycles=doorsInZone.All(pair=>{
        var p=pair.Value.GetProperty("properties");
        var initial=BarrierState.HeldOpen;
        var fired=PassiveBarrier.Step(initial,pressureFault:true);
        var inspected=PassiveBarrier.Step(fired,equalized:true,inspect:true);
        return PassiveBarrier.Step(initial)==initial &&
            PassiveBarrier.Step(initial,releaseCatch:true)==BarrierState.SoftClosed &&
            fired==BarrierState.FiredAndDogged &&
            PassiveBarrier.Step(fired,rearm:true,equalized:true)==fired &&
            PassiveBarrier.Step(fired,inspect:true,rearm:true)==fired &&
            PassiveBarrier.Step(inspected,rearm:true,equalized:true)==initial &&
            PassiveBarrier.Step(inspected,rearm:true,equalized:true,pressureFault:true)==fired &&
            p.GetProperty("trip").GetString()!.Contains("spring");
    });
    var peak=group.Max(pair=>pair.Value.GetProperty("properties").GetProperty("clearWidth").GetSingle()*
        pair.Value.GetProperty("height").GetSingle()*pressure);
    Check(cycles && doorsInZone.Length==size,group.Key+" passive trip, dog and reset sequence",
        $"{size} independent units, peak nominal face load {peak:F1} kN at {pressure:F1} kPa, capacity not rated");
}
Check(AccessInterlock.Command(4,false,false,true,false,true,false,true,false,true)==4 &&
      AccessInterlock.Command(4,true,true,true,false,true,false,false,true,true)==4 &&
      AccessInterlock.Command(4,true,true,false,false,true,false,false,true,true)==0 &&
      AccessInterlock.Command(2,false,false,true,false,true,true,false,false,true)==2 &&
      AccessInterlock.Command(2,false,false,true,false,true,true,true,false,true)==0 &&
      PassiveBarrier.Step(BarrierState.HeldOpen)==BarrierState.HeldOpen,
      "manual equalized EVA and docked operation, B isolated during pump-down");
foreach(var side in new[]{"port","stbd"})
{
    var geometry=ga.RootElement.GetProperty("arrangement");
    var bench=Part($"outfit-AIRLOCK_A_{side}-prep-bench");
    var lockers=Part($"outfit-AIRLOCK_A_{side}-suit-lockers");
    var sign=side=="port" ? -1 : 1;
    var cap=Part("B-pressure-ceiling-"+side);
    var volumeB=4*cap.H.X*cap.H.Z*(cap.Min.Y-4.4f);
    var gas=geometry.GetProperty("usableGasM3").GetSingle();
    var tanks=boxes.Where(b=>b.Name.StartsWith("EAC-"+side+"-")).ToArray();
    Check(tanks.Length==2 && tanks.All(t=>t.Max.Y<bench.Min.Y && t.Min.X>=bench.Min.X && t.Max.X<=bench.Max.X &&
        t.Min.Z>=bench.Min.Z && t.Max.Z<=bench.Max.Z && Math.Abs(t.H.Z*2-1.45f)<.001f &&
        Math.Abs(t.H.X*2-.38f)<.001f && Math.Abs(t.H.Y-t.H.X)<.001f) && !tanks[0].Intersects(tanks[1]) &&
        Math.Abs(2*lockers.H.Z-.6f)<.001f && lockers.Min.Z>bench.Max.Z,
        side+" two independent valve-inclusive EAC assemblies below bench");
    foreach(var bottle in tanks)
        Clearance(new Box(bottle.Name+" lateral service pull",bottle.C-Vector3.UnitX*(sign*.45f),
            bottle.H+Vector3.UnitX*.45f),b=>b==bottle);
    Check(volumeB>0 && gas>volumeB && Math.Abs(cap.Min.Y-6.9f)<.001f &&
        Part($"outfit-AIRLOCK_B_{side}-overhead-light-1").Max.Y<cap.Min.Y,
        side+" one EAC restores full A and evacuated B",$"B upper bound {volumeB:F3} m3, margin {gas-volumeB:F3} m3");
    var letter=side=="port" ? "P" : "S";
    var spaceA=ga.RootElement.GetProperty("airlocks").EnumerateArray()
        .Single(a=>a.GetProperty("id").GetString()=="AIRLOCK_A_"+side);
    double Extent(string axisName)=>spaceA.GetProperty(axisName+"1").GetDouble()-spaceA.GetProperty(axisName+"0").GetDouble();
    var volumeA=Extent("z")*Extent("up")*Extent("y");
    var total=volumeA+volumeB;
    var standby=new LockCycle(1,geometry.GetProperty("standbyFraction").GetDouble());
    var ventState=standby.VentOutside(false);
    var outerOpen=ventState.ShutVent().Drive(4);
    var sealedB=outerOpen.Secure();
    var balanced=sealedB.Balance(volumeA,volumeB);
    var restored=balanced.Restore(1,gas,total);
    var refuge=restored.Drive(2);
    var entry=refuge.Secure();
    Check(standby.B==.5 && standby.Drive(2)==standby && standby.Drive(4)==standby &&
        standby.Pump(0,false)==standby && standby.VentOutside(true)==standby &&
        ventState.Venting && ventState.Drive(4)==ventState && ventState.Balance(volumeA,volumeB)==ventState &&
        outerOpen.Open==4 && outerOpen.B==0 && outerOpen.Balance(volumeA,volumeB)==outerOpen &&
        outerOpen.Drive(2)==outerOpen && outerOpen.VentOutside(false)==outerOpen,
        side+" exterior crank and vent exclude simultaneous operation without power");
    Check(Math.Abs(balanced.A-volumeA/total)<1e-6 && balanced.A==balanced.B &&
        balanced.Drive(2)==balanced && restored.Spent==1 && refuge.Open==2 &&
        entry.Drive(1)==entry && entry.Drive(1,authorized:true).Open==1 &&
        balanced.Drive(1,authorized:true)==balanced && entry.Drive(1,power:true)==entry,
        side+" single-person dead-ship ingress to A and authorized D1 only",
        $"gross equalization {balanced.A:F3} P");
    var next=entry.VentOutside(false).ShutVent().Balance(volumeA,volumeB);
    Check(next.Restore(1,gas,total)==next && next.Restore(2,gas,total).Spent==3 &&
        balanced.Restore(2,gas,total).A==1 && balanced.Restore(1,volumeB-.1,total)==balanced &&
        new LockCycle(0,0).Restore(1,gas,total).A==0,
        side+" independent backup, no reuse and no credit for depleted A");
    var normal=standby.Drive(1,true,true).Secure().Pump(1,true);
    var inB=normal.Drive(2,power:true);
    var eva=inB.Secure().Pump(0,true).Drive(4,power:true);
    var dock=normal.Drive(4,power:true,docked:true,seal:true,peer:true);
    Check(inB.Open==2 && inB.Pump(0,true)==inB && eva.Open==4 && !eva.Tripped &&
        eva.Secure().Pump(.5,true)==standby && dock.Open==4 && dock.B==1 &&
        normal.Drive(4,power:true,docked:true,seal:false,peer:true)==normal,
        side+" powered EVA, return to standby and sealed docking");
    Check(new[]{standby.Drive(1,true),inB,eva,dock,ventState}.All(s=>{
        var fault=s.Fault();
        return fault.Tripped && !fault.Venting && fault.Open==0 && fault.Drive(1,true)==fault &&
            fault.Drive(2)==fault && fault.Drive(4)==fault && fault.Pump(1,true)==fault;
    }),side+" independent trip blocks manual and powered reopening");
    var crank=Part("D3-"+letter+"-manual-vent-crank");
    Check(Math.Abs(Math.Abs(crank.C.X)+crank.H.X-10.38f)<.001f &&
        Enumerable.Range(1,3).All(i=>openings[$"D{i}-{letter}"].GetProperty("properties")
            .GetProperty("securityLock").GetBoolean()==(i==1)),
        side+" recessed external vent control and D1-only security");

    var sills=boxes.Where(b=>b.Name.StartsWith("outfit-AIRLOCK_") && b.Name.Contains(side+"-threshold-")).ToArray();
    var sillHeight=protection.GetProperty("sill").GetSingle();
    var clearances=ratedDoors.Where(k=>k.Key.StartsWith("D") && k.Key.EndsWith(side=="port" ? "-P":"-S")).ToArray();
    Check(sills.Length==4 && sills.All(b=>Math.Abs(b.Max.Y-4.4f-sillHeight)<.001f) && clearances.Length==3 &&
        clearances.All(d=>Math.Abs(d.Value.GetProperty("height").GetSingle()+sillHeight-2)<.001f &&
        Math.Abs(d.Value.GetProperty("properties").GetProperty("sillHeight").GetSingle()-sillHeight)<.001f) &&
        2-sillHeight-loaded>.1f,side+" threshold elevations and lifted load",$"{2-sillHeight-loaded:F3} m overhead");
}
var landings=boxes.Where(b=>b.Name.StartsWith("outfit-STAIRS_P-landing-")).ToArray();
Check(landings.Length==5 && landings.All(b=>b.H.Z>=.5999f && b.H.X>=1.25f),"five shared 1.2 m stair landings");
foreach (var group in steps.GroupBy(b=>b.Name.Split("-tread-")[0]))
{
    var flight=group.OrderBy(b=>b.C.Y).ToArray();
    var finishLanding = landings.Min(b=>Math.Abs(b.Max.Y-flight[^1].Max.Y)<(kRamp?.001f:.051f) ?
        Math.Abs(Math.Abs(b.C.Z-flight[^1].C.Z)-b.H.Z-flight[^1].H.Z) : 100);
    Check(finishLanding<.001f,group.Key+" flush termination", $"{finishLanding:F3} m gap");
    var riser=flight[1].C.Y-flight[0].C.Y;
    var headHits=flight.SelectMany(b=>Hits(new Box("head",b.C+Vector3.UnitY*(b.H.Y+1.05f),
        new(.30f,1.05f,.1f)))).Distinct();
    Check(flight.Length==10 && riser>=.179f && riser<=.196f && !headHits.Any() &&
        flight.Zip(flight.Skip(1),(a,b)=>Math.Abs(b.C.Y-a.C.Y-riser)<.001f && Math.Abs(Math.Abs(a.C.Z-b.C.Z)-.28f)<.001f).All(ok=>ok),
        group.Key+" rise and 2.1 m head clearance",string.Join(", ",headHits.Take(5)));
}
foreach(var landing in landings)
    Clearance(new Box(landing.Name+" approach",landing.C+Vector3.UnitY*(landing.H.Y+1.05f),new(1.14f,1.05f,.37f)));
if(kRamp)
{
    var ids=new[]{"P2","P1","S1","S2"};
    float lastX=float.MinValue;
    var frontWeb=entities.Single(e=>Name(e)=="bh-CROSS-FORE-plate").GetProperty("meshVertices").EnumerateArray().Min(p=>Point(p).Z);
    foreach(var code in ids)
    {
        var prefix="armory-"+code+"-";
        var back=Part(prefix+"case");
        var lower=Part(prefix+"armor-door");
        var upper=Part(prefix+"stunners-door");
        var hinge=Part(prefix+"armor-hinge");
        var topHinge=Part(prefix+"stunners-hinge");
        Check(back.C.X>lastX && Math.Sign(back.C.X)==(code[0]=='P'?-1:1) &&
            Math.Abs(frontWeb-lower.Min.Z)<.001f && Math.Abs(lower.Min.Z-upper.Min.Z)<.001f &&
            Math.Abs(lower.C.X-upper.C.X)<.001f && Math.Abs(hinge.C.X-topHinge.C.X)<.001f &&
            lower.Max.Y<upper.Min.Y && boxes.Count(b=>b.Name.StartsWith(prefix))==14,
            prefix+"stacked aft-facing leaves flush with forward bulkhead");
        lastX=back.C.X;
        foreach(var item in boxes.Where(b=>b.Name.StartsWith(prefix)))
            Clearance(item,b=>b==item);
        // A rigid leaf rotates aft from the outside jamb. The enclosing
        // quarter-circle box covers every angle from closed to 90 degrees.
        float swingRadius=MathF.Sqrt(MathF.Pow(Math.Abs(hinge.C.X-lower.C.X)+lower.H.X,2)+.04f*.04f);
        Clearance(new Box(prefix+"paired door sweep", new(hinge.C.X-Math.Sign(hinge.C.X)*swingRadius/2,
            back.C.Y,lower.Min.Z-swingRadius/2),new(swingRadius/2,back.H.Y,swingRadius/2)),b=>b.Name.StartsWith(prefix));
    }
}
foreach(var part in boxes.Where(b=>b.Name.StartsWith("armory-") && b.Name.EndsWith("-case")))
    Clearance(part with {Name=part.Name+" recess"}, b=>b==part);
if(!crown)
{
var drain=Part("wc-drain");var pan=Part("wc-pan");var tank=Part("brown-water-tank");
var vent=Part("wc-vent");var pocket=Part("wc-pocket");var wcDoor=Part("wc-sliding-leaf");
Check(Math.Abs(drain.Min.Y-tank.Max.Y)<.001f && Math.Abs(drain.Max.Y-pan.Min.Y)<.001f &&
    drain.Max.X<=tank.Max.X+.001f && drain.Min.X>=tank.Min.X && drain.Min.Z>=tank.Min.Z && drain.Max.Z<=tank.Max.Z &&
    vent.Min.Y>=wcDoor.Max.Y-.001f && pocket.H.Z>=wcDoor.H.Z && wcDoor.Min.X>sweep.Max.X,
    "WC pan to tank, overhead vent and door pocket clear of cargo");
Clearance(new Box("WC approach with stack loaded",new(6.99f,1.5f,wcDoor.C.Z),new(.45f,.91f,.33f)),b=>b==wcDoor);
}
Clearance(new Box("rack service crawlway",rack.C+Vector3.UnitX*.94f,new(.70f,.37f,.35f)),b=>b==rack || b.Name=="service-rack-fire-shutter");
var outsideFitout=boxes.Where(b=>b.Name.StartsWith("outfit-") || b.Name.StartsWith("wc-") ||
    b.Name.StartsWith("eng-") || b.Name.StartsWith("cargo-catwalk-") || b.Name.StartsWith("pallet-") ||
    b.Name.StartsWith("armory-") || b.Name=="brown-water-tank").Where(b=>
    new[]{b.Min.Z,b.Max.Z}.Concat(loft.Select(r=>r[0].Z).Where(z=>z>b.Min.Z && z<b.Max.Z)).Any(z=>
        new[]{b.Min.X,b.Max.X}.Any(x=>{var limits=Envelope(x,z);return b.Min.Y<limits.bottom-.002f || b.Max.Y>limits.top+.002f;}))).ToArray();
Check(outsideFitout.Length==0,"interior fitout corners and station seams vs inner shell",string.Join(", ",outsideFitout.Take(8).Select(b=>b.Name)));
// Read back the delivered SVG paths, independently of the drawing emitter.
static float Number(string s) => float.Parse(s,CultureInfo.InvariantCulture);
static Vector2[] PathPoints(string path) => Regex.Matches(path,@"(-?[\d.]+),(-?[\d.]+)")
    .Select(m=>new Vector2(Number(m.Groups[1].Value),Number(m.Groups[2].Value))).ToArray();
var drawings = Path.Combine(root,"docs","internals");
var outlines = rings.GetProperty("OML").EnumerateArray().Select(r=>
    Ring("OML",r.GetProperty("id").GetString()!).Select(p=>new Vector3(loa+pad-p.X,p.Y-axis,p.Z-pad)).ToArray()).ToArray();
Vector3[] Section(float station)
{
    var index=1;
    while(index<outlines.Length-1 && station>outlines[index][0].X) index++;
    var a=outlines[index-1]; var b=outlines[index];
    return a.Zip(b,(u,v)=>Vector3.Lerp(u,v,(station-u.X)/(v.X-u.X))).ToArray();
}
var sections=Regex.Matches(File.ReadAllText(Path.Combine(drawings,"CAL-INT-SEC-001.html")),
    "data-station='([^']+)' d='([^']+)'");
Check(sections.Count==6 && sections.All(m=>{
    var ring=Section(Number(m.Groups[1].Value));
    var plotted=PathPoints(m.Groups[2].Value);
    var scale=(plotted[0].X-plotted[1].X)/(ring[1].Y-ring[0].Y);
    return scale>0 && plotted.Length==ring.Length && ring.Select((p,i)=>
        Vector2.Distance(plotted[i]-plotted[0],scale*new Vector2(ring[0].Y-p.Y,ring[0].Z-p.Z))<.005f).All(ok=>ok);
}),"six transverse outlines projected from manufacturer stations");
Vector3? datum=null;
foreach(var (deck,tag,up) in new[]{(-1,"M1",.5f),(0,"0",4.4f),(1,"P1",8f)})
{
    var html=File.ReadAllText(Path.Combine(drawings,$"CAL-INT-DK{tag}-001.html"));
    var paths=Regex.Matches(html,"<path d=\"M ([^\"]+)\"").Take(3).Select(m=>PathPoints(m.Groups[1].Value)).ToArray();
    var path=paths[0];
    var scale=(path[0].X-path[path.Length/2-1].X)/(.25f*(path.Length/2-1));
    var ox=path.Min(p=>p.X);
    var oy=(path.Min(p=>p.Y)+path.Max(p=>p.Y))/2;
    datum??=new(ox,oy,scale);
    Check(Vector3.Distance(datum.Value,new(ox,oy,scale))<.002f && paths.Length==3,
        $"common plan datum, scale and three contours D{deck}");
    var deviations = new List<float>();
    foreach(var (curve,elevation) in paths.Zip(new[]{up,up+2.1f,up+3.2f}))
    foreach(var point in curve)
    {
        var station=loa-(point.X-ox)/scale;
        var ring=Section(station);
        var half=0f;
        for(int i=0;i<ring.Length;i++)
        {
            var a=ring[i]; var b=ring[(i+1)%ring.Length];
            if(elevation<Math.Min(a.Z,b.Z)-.001f || elevation>Math.Max(a.Z,b.Z)+.001f || Math.Abs(a.Z-b.Z)<.00001f) continue;
            half=Math.Max(half,a.Y+(b.Y-a.Y)*(elevation-a.Z)/(b.Z-a.Z));
        }
        deviations.Add(Math.Abs(Math.Abs(point.Y-oy)/scale-half));
    }
    Check(deviations.Max()<.003f,$"floor, headroom and ceiling vs OML D{deck}",$"max {deviations.Max():F5} m");
    var drawn=Regex.Matches(html,"<path d=\"M ([^\"]+)\" class=\"hatch\"").Select(m=>PathPoints(m.Groups[1].Value)).ToArray();
    var actual=entities.Where(e=>e.GetProperty("kind").GetString()=="opening" && DeckOf(e)==deck &&
        e.TryGetProperty("height", out var oh) && oh.GetSingle()>0 && e.TryGetProperty("footprint",out var fp) && fp.GetArrayLength()>=3)
        .Select(e=>e.GetProperty("footprint").EnumerateArray().Select(Point).ToArray()).ToArray();
    Check(drawn.Length==actual.Length && drawn.Length>0 && actual.All(r=>drawn.Any(p=>p.Length==r.Length &&
        p.Zip(r,(a,b)=>Vector2.Distance(a,new Vector2(ox+(loa/2+b.Z)*scale,oy-b.X*scale))<.005f).All(ok=>ok))),
        $"{actual.Length} projected opening footprints D{deck}",$"drawn {drawn.Length}");
}
// Publish one aligned service overlay from the checked model. Outboard
// reservations in early concept sketches are not installed equipment.
if (failures==0)
{
    if(!crown) SternMotionFigure.Write(Path.Combine(root,"stern-motion.svg"),loa,aftLeaf,opened,ramp,deployed,
        coamingHead,top,travel,seat,cargo);
    var exteriorNames=entities.Where(e=>e.TryGetProperty("properties",out var p) && p.TryGetProperty("exterior",out var ex) && ex.ValueKind==JsonValueKind.True).Select(Name).ToHashSet();
    var svg=new System.Text.StringBuilder();
    void Draw(FormattableString s)=>svg.AppendLine(FormattableString.Invariant(s));
    Draw($"<svg xmlns='http://www.w3.org/2000/svg' width='1440' height='1550' viewBox='0 0 1440 1550' font-family='Arial,sans-serif' fill='#163247'>");
    Draw($"<rect width='1440' height='1550' fill='#f6f5ee'/><path d='M0 0H1440V96H0Z' fill='#143346'/>");
    Draw($"<text x='42' y='44' fill='white' font-size='31' font-weight='bold'>Calypso   /   Service access and pressure boundaries</text>");
    Draw($"<text x='43' y='75' fill='#b3e4dd' font-size='18'>ARR-002   ·   {loa:0} m pressure hull   ·   Bow up   ·   Port left   ·   Stations measured from the bow in metres</text>");
    var legend=new[]{("Passage","#b6d9ed"),("Pressure locks","#f2ae72"),("Installed services","#228779"),("Sliding rack","#ecb638"),("Hatch or gate","#a23c3f"),("Vertical access","#8c79af")};
    for(int i=0;i<legend.Length;i++)
        Draw($"<rect x='{42+i*232}' y='119' width='18' height='18' fill='{legend[i].Item2}'/><text x='{68+i*232}' y='134' font-size='17'>{legend[i].Item1}</text>");
    foreach (var deck in new[]{-1,0,1})
    {
        float X(float x)=>250+deck*460+460+x*18;
        float Y(float z)=>207+(loa/2-z)*18;
        var title=deck switch {-1=>"Lower utilities",0=>"Crew and operations",_=>"Passenger deck"};
        Draw($"<text x='{X(0)}' y='181' text-anchor='middle' font-weight='bold' font-size='21'>Deck {deck:+0;-0;0}   /   {title}</text>");
        var shell=outlines.SelectMany((r,i)=>i==outlines.Length-1 ? new[]{r} : Enumerable.Range(0,30)
            .Select(k=>Section(r[0].X+(outlines[i+1][0].X-r[0].X)*k/30))).ToArray();
        string XY(float x,float z)=>FormattableString.Invariant($"{X(x):F2},{Y(z):F2}");
        var path=shell.Select(r=>XY(r.Max(p=>p.Y),loa/2-r[0].X)).Concat(shell.Reverse().Select(r=>XY(r.Min(p=>p.Y),loa/2-r[0].X)));
        Draw($"<polygon points='{string.Join(" ",path)}' fill='#e1e6e6' stroke='#263f4f' stroke-width='2.2'/>");
        for(int station=0;station<=69;station+=5)
            Draw($"<text x='{X(-11.1f)}' y='{211+station*18}' text-anchor='end' font-size='13' fill='#537081'>{station}</text>");
        foreach(var room in spaces.Where(e=>DeckOf(e)==deck || Name(e) is "ENG" or "HOLD"))
        {
            var n=Name(room);
            var fill=n.StartsWith("AIRLOCK") ? "#f2ae72" : n.StartsWith("CORR") || n is "CROSSING" or "ACCESS" ?
                "#b6d9ed" : n is "STAIRS_P" or "ELEV_S" ? "#c7b8db" : "#fffcf5";
            var pts=room.GetProperty("points").EnumerateArray().Select(Point).Select(p=>XY(p.X,p.Z));
            Draw($"<polygon points='{string.Join(" ",pts)}' stroke='#4d6671' stroke-width='1.2' fill='{fill}'><title>{n}</title></polygon>");
        }
        void Mark(Box b,string fill,string stroke)
        {
            Draw($"<rect x='{X(b.Min.X):F2}' y='{Y(b.Max.Z):F2}' width='{Math.Max(1,b.H.X*36):F2}' height='{Math.Max(1,b.H.Z*36):F2}' fill='{fill}' stroke='{stroke}' stroke-width='.55'><title>{b.Name}</title></rect>");
        }
        foreach(var b in boxes)
        {
            var n=b.Name;
            var level=b.C.Y<4.4 ? -1 : b.C.Y<8 ? 0 : 1;
            if(kRamp && deck==0 && n.StartsWith("armory-") && n.EndsWith("-armor-door"))
            {
                var id=n.Split('-')[1];
                var rear=Part("armory-"+id+"-case");
                Draw($"<rect x='{X(rear.Min.X):F2}' y='{Y(rear.Max.Z):F2}' width='{rear.H.X*36:F2}' height='{Y(b.Min.Z)-Y(rear.Max.Z):F2}' fill='#e2a348' stroke='#724012'><title>Armoury {id}</title></rect>");
                Draw($"<path d='M {XY(b.Min.X,b.Min.Z)} L {XY(b.Max.X,b.Min.Z)}' stroke='#753922' stroke-width='2'/>");
                float labelX=X(b.C.X)+(id[1]=='1'? -1:1)*Math.Sign(b.C.X)*6;
                Draw($"<text x='{labelX:F2}' y='{Y(rear.Max.Z)-4:F2}' text-anchor='middle' font-size='12' font-weight='bold' fill='#6c3b14'>{id}</text>");
            }
            if(n=="pallet-lift-platform") Mark(b,"#8c79af","#584e78");
            if(level!=deck) continue;
            if(n.StartsWith("sys-") && !exteriorNames.Contains(n) && Math.Abs(b.C.X)<10.4f && b.C.Z>=-loa/2 && b.C.Z<=loa/2 ||
                n.StartsWith("wc-") || n=="brown-water-tank" || n.Contains("suit-lockers") || n.EndsWith("prep-bench") ||
                n.StartsWith("laundry-") || n.StartsWith("workshop-")) Mark(b,"#228779","#196d66");
            if(n.StartsWith("recreation-")) Mark(b,n.Contains("mats")?"#bad9cb":"#8a4418","#146455");
            if(n.StartsWith("service-rack")) Mark(b,"#ecb638","#815717");
            if(n.Contains("-ladder-") && n.Contains("rung-")) Mark(b,"#8c79af","#584e78");
            if(kRamp && (n.StartsWith("CREW") || n.StartsWith("PAX")) && n.EndsWith("-swing-leaf"))
            {
                var opening=openings[n[..^"-swing-leaf".Length]];
                var footprint=opening.GetProperty("footprint").EnumerateArray().Select(Point).ToArray();
                float x0=footprint.Min(p=>p.X),x1=footprint.Max(p=>p.X);
                float station=footprint.Average(p=>p.Z);
                Draw($"<path d='M {XY(x0,station)} L {XY(x1,station)}' stroke='#a23c3f' stroke-width='3'><title>{Name(opening)} centered opening</title></path>");
                continue;
            }
            if(n.EndsWith("-swing-leaf") || n.Contains("-pressure-leaf-") || n.EndsWith("-gate")) Mark(b,"#a23c3f","#a23c3f");
        }
        void Label(float x,float z,string text,int size=15) =>
            Draw($"<text x='{X(x)}' y='{207+18*z}' text-anchor='middle' font-size='{size}' font-weight='bold' stroke='#fffcf5' stroke-width='3' paint-order='stroke'>{text}</text>");
        Label(0,10,deck switch {-1=>"Fuel",0=>"Bridge",_=>"Lounge"});
        Label(0,22.25f,"Crossing",13);
        if(deck==0)
        {
            foreach(var side in new[]{-1,1}) { Label(side*8.5f,21.5f,"A"); Label(side*8.58f,24.7f,"B"); }
            Label(-2.5f,36,"Infirmary",13); Label(2.5f,36,"Galley",13);
            var service=Part("service-rack");
            Draw($"<path d='M {XY(service.C.X,service.C.Z)} h -20 l 5 -4 m -5 4 l 5 4' stroke='#754e14' stroke-width='2' fill='none'/>");
        }
        if(deck==-1) { Label(-3,36,"Laundry",12); Label(3,36,"Workshop",11); }
        if(deck==1) Label(0,38,"Stores");
        if(deck>=0) for(int i=0;i<5;i++) Label(-4+2*i,27,(deck==0?"C":"P")+(i+1),13);
        Label(0,43,"Engineering");
        Label(0,52,deck==-1 ? "Hold floor" : "Mezzanine");
        foreach(var unit in cargo.Where(b=>b.Min.Y<1)) Mark(unit,"#e0e5e7","#8c9ca7");
        Label(0,62,"15 C40 positions");
        if(deck==-1) Label(7.5f,65.95f,"WC",11);
    }
    Draw($"<text x='43' y='1491' font-size='17'>A   EVA dressing room      B   Freight cycling chamber      C   Crew      P   Passenger      Arrow   Service rack withdrawal      Cabin doors shown closed      P2 / P1 / S1 / S2   Armoury</text>");
    Draw($"<text x='43' y='1522' font-size='16'>Hull shown at maximum breadth by station. See the numbered deck drawings for floor, headroom and ceiling cuts.</text></svg>");
    File.WriteAllText(Path.Combine(root,"service-access.svg"),svg.ToString());
}
var blueprintDir = Path.Combine(root, "docs", "blueprints");
using var register = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(blueprintDir, "drawing-list.json")));
var sheets = register.RootElement.GetProperty("drawings").EnumerateArray().ToArray();
Check(sheets.Length == 51 && sheets.Select(s => s.GetProperty("DrawingNumber").GetString()).Distinct().Count() == sheets.Length
    && sheets.All(s => File.Exists(Path.Combine(blueprintDir, s.GetProperty("RelativePath").GetString()!))),
    $"{sheets.Length} unique indexed drawings");
var indexedPages=sheets.Select(s=>Path.Combine(blueprintDir,s.GetProperty("RelativePath").GetString()!)).ToArray();
Check(indexedPages.All(path=>!File.ReadAllText(path).Contains("no drawable geometry",StringComparison.OrdinalIgnoreCase)) &&
    indexedPages.Count(path=>Path.GetFileName(path).StartsWith("CAL-210-") &&
        File.ReadAllText(path).Contains("Subject: bh-"))==6,"Registered views resolve all six bulkhead assemblies");
if(kRamp)
{
    var liveIds=entities.Select(e=>e.GetProperty("id").GetGuid()).ToHashSet();
    var registered=model.RootElement.GetProperty("properties").GetProperty("semanticRegistry")
        .GetProperty("parts").EnumerateArray().ToArray();
    Check(registered.All(p=>!p.TryGetProperty("entityId",out var eid)||eid.ValueKind==JsonValueKind.Null||
        liveIds.Contains(eid.GetGuid())) &&
        registered.Count(p=>p.GetProperty("id").GetString()!.StartsWith("passage-sheet-"))==12 &&
        indexedPages.All(path=>!File.ReadAllText(path).Contains("Missing entity ")),
        "Registered deck parts resolve to installed solids after trimming");
    foreach(var family in new[]{"outfit-STAIRS_P-","outfit-ELEV_S-","outfit-AIRLOCK_A_","outfit-AIRLOCK_B_"})
    {
        var items=boxes.Where(b=>b.Name.StartsWith(family)).ToArray();
        var conflicts=items.SelectMany(b=>Hits(b,x=>x==b || x.Name.Contains("-pressure-leaf-") || x.Name.Contains("-rebate")).Select(hit=>b.Name+" / "+hit)).Distinct().ToArray();
        Check(items.Length>0 && conflicts.Length==0,family+" installed parts clear boxes, walls and meshes",
            $"{items.Length} pieces "+string.Join(", ",conflicts.Take(8)));
    }
    var guideRuns=boxes.Where(b=>b.Name.StartsWith("outfit-ELEV_S-guide-")).GroupBy(b=>b.Name[..b.Name.LastIndexOf("-d",StringComparison.Ordinal)]);
    Check(guideRuns.Count()==4 && guideRuns.All(g=>{
        var run=g.OrderBy(p=>p.C.Y).ToArray();
        return run.Length==3 && run.Zip(run.Skip(1),(a,b)=>Math.Abs(a.Max.Y-b.Min.Y)<.001f &&
            Math.Abs(a.C.X-b.C.X)<.001f && Math.Abs(a.C.Z-b.C.Z)<.001f).All(ok=>ok);
    }),"Four continuous guide runs at both deck joints");
    foreach(var subject in new[]{"STAIRS_P","ELEV_S","AIRLOCK_A_port","AIRLOCK_A_stbd","AIRLOCK_B_port","AIRLOCK_B_stbd"})
    {
        string page=File.ReadAllText(indexedPages.Single(path=>path.EndsWith("-"+subject+".html")));
        var side=subject.EndsWith("_port")?"P":"S";
        var features=subject switch
        {
            "STAIRS_P"=>steps.Concat(landings).Select(b=>b.Name),
            "ELEV_S"=>carParts.Where(b=>!b.Name.EndsWith("ceiling")).Select(b=>b.Name)
                .Concat(boxes.Where(b=>b.Name.StartsWith("outfit-ELEV_S-door-sill")).Select(b=>b.Name)),
            _=>Enumerable.Range(1,3).SelectMany(i=>new[]{-1,1}.Select(sign=>$"D{i}-{side}-pressure-leaf-{sign}"))
                .Concat(boxes.Where(b=>b.Name.StartsWith("outfit-"+subject+"-control-")).Select(b=>b.Name))
        };
        Check(page.Contains("Installed detail "+subject) && features.Any() &&
            features.All(name=>page.Contains("<title>"+name+"</title>")),subject+" installed parts on registered detail");
    }
    foreach(var landing in landings)
    {
        Clearance(landing with {Name=landing.Name+" installed"},b=>b==landing);
        var adjacent=steps.Where(b=>Math.Abs(Math.Abs(b.C.Z-landing.C.Z)-landing.H.Z-b.H.Z)<.001f);
        Check(adjacent.Any(b=>Math.Abs(landing.Max.Y-b.Max.Y)<.001f ||
            Math.Abs(landing.Max.Y+.195f-b.Max.Y)<.001f || Math.Abs(landing.Max.Y+.18f-b.Max.Y)<.001f),
            landing.Name+" meets a flight at the walking datum");
    }
    foreach(var tread in steps)
    {
        var face=Part(tread.Name.Replace("-tread-","-riser-"));
        if(Math.Abs(face.Max.Y-tread.Min.Y)>.001f || Math.Abs(face.H.X-tread.H.X)>.001f ||
            Math.Abs(Math.Abs(face.C.Z-tread.C.Z)+face.H.Z-tread.H.Z)>.001f)
            throw new InvalidDataException("Riser fit "+face.Name);
    }
    Check(steps.Length==40,"All 40 closed risers meet the underside of the corresponding tread");
}
var fab = Path.Combine(root, "CAL-MFG-002");
var manifestPath = Path.Combine(fab, "calypso-fab-manifest.json");
using var manifest = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
var parts = manifest.RootElement.GetProperty("Parts").EnumerateArray().ToDictionary(p => p.GetProperty("PartId").GetString()!);
var cuts = manifest.RootElement.GetProperty("Cuts").EnumerateArray().Select(c => c.GetProperty("PartId").GetString()!).ToArray();
var cutMap=manifest.RootElement.GetProperty("Cuts").EnumerateArray().ToDictionary(c=>c.GetProperty("PartId").GetString()!);
Check(cutMap.Values.All(c=>c.GetProperty("OuterLoop").GetArrayLength()>=3 &&
    c.GetProperty("Holes").EnumerateArray().Append(c.GetProperty("OuterLoop")).All(loop=>
        loop.EnumerateArray().All(p=>float.IsFinite(p.GetProperty("Item1").GetSingle()) &&
        float.IsFinite(p.GetProperty("Item2").GetSingle())))), "all cut contours retain numeric coordinate pairs");
var mismatch=new List<string>();
var checkedPlates=0;
foreach(var mesh in meshes)
{
    var entity=entities.First(e=>Name(e)==mesh.Name);
    if(!entity.TryGetProperty("properties",out var props) || !props.TryGetProperty("fabPartId",out var id)) continue;
    var key=id.GetString()!;
    if(!key.EndsWith("-WEB")) continue;
    checkedPlates++;
    var dz=mesh.Vertices.Max(v=>v.Z)-mesh.Vertices.Min(v=>v.Z);
    double area=0;
    for(int i=0;i<mesh.Indices.Length;i+=3)
    {
        var a=mesh.Vertices[mesh.Indices[i]];
        var b=mesh.Vertices[mesh.Indices[i+1]];
        var c=mesh.Vertices[mesh.Indices[i+2]];
        area+=Math.Abs(Vector3.Cross(b-a,c-a).Z)*.25;
    }
    if(!cutMap.TryGetValue(key,out var cut) || Math.Abs(area-cut.GetProperty("AreaM2").GetDouble())>.005 ||
        Math.Abs(dz-parts[key].GetProperty("ThicknessM").GetDouble())>.0001)
        mismatch.Add($"{key} {area:F3} vs {cutMap[key].GetProperty("AreaM2")}");
}
Check(checkedPlates>=6 && mismatch.Count==0,$"{checkedPlates} web plate face areas and gauges match cuts",string.Join(", ",mismatch.Take(4)));
if(crown)
{
    var panels=meshes.Where(m=>m.Name.StartsWith("liner-")).ToArray();
    Check(panels.Length>=4 && panels.All(p=>{
        var id="P-WALL-"+p.Name;
        if(!cutMap.TryGetValue(id,out var cut) || !parts.ContainsKey(id))return false;
        var loop=cut.GetProperty("OuterLoop").EnumerateArray()
            .Select(v=>new Vector2(v.GetProperty("Item1").GetSingle(),v.GetProperty("Item2").GetSingle())).ToArray();
        float area=Math.Abs(loop.Select((a,i)=>a.X*loop[(i+1)%loop.Length].Y-a.Y*loop[(i+1)%loop.Length].X).Sum())/2;
        return area>0 && Math.Abs(area-cut.GetProperty("AreaM2").GetSingle())<.001f &&
            File.Exists(Path.Combine(fab,parts[id].GetProperty("CutFileRelative").GetString()!));
    }),"all clipped liners have closed, area-matched DXF profiles",$"{panels.Length} faces");
    Check(!parts.ContainsKey("P-STRUCT-ramp-aft") &&
        new[]{"brown-water-tank","wc-sliding-leaf","recreation-interlocking-mats","ext-access-leaf-CARGO-AFT"}
            .All(n=>parts.ContainsKey("P-FIT-"+n)), "installed fittings, single ramp and no apron in release");
    var profileHtml=File.ReadAllText(Path.Combine(drawings,"CAL-INT-PRF-001.html"));
    Check(profileHtml.Contains("HOLD / 11.89") &&
        File.ReadAllText(Path.Combine(drawings,"CAL-INT-SEC-001.html")).Contains("data-iml='hold'") &&
        File.ReadAllText(Path.Combine(drawings,"CAL-INT-HTC-001.html")).Contains("HORIZONTAL CUT / CENTRE JOINT"),
        "crown elevation, fitted section and profile joint in drawing package");
}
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