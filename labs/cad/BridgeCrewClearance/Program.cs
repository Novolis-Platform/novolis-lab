using System.Numerics;
using System.Text.Json;
using BridgeCrewClearance;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

var cadPath = Arg("--cad") ?? FindNewestAcceptedCad();
if (string.IsNullOrWhiteSpace(cadPath) || !File.Exists(cadPath))
{
    Console.Error.WriteLine($"Missing Calypso CAD: {cadPath ?? "(no accepted hash output)"}");
    Console.Error.WriteLine("Pass --cad <selected-output>\\calypso.cadjson, or generate CalypsoCad first.");
    return 2;
}

var outDir = Arg("--out") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cadPath))!, "crew");

Directory.CreateDirectory(outDir);
var ship = CadQuery.Load(cadPath);
var study = new CadDocument
{
    Name = "Calypso bridge crew",
    Format = ship.Format,
    SchemaVersion = ship.SchemaVersion,
    UnitScaleMeters = ship.UnitScaleMeters,
    LinearUnit = ship.LinearUnit,
    AngleUnit = ship.AngleUnit,
    CoordinateSystem = ship.CoordinateSystem,
    Layers = ship.Layers,
    Entities = ship.Entities.Where(IsBridge).ToList(),
};

var session = CadSession.FromDocument(study);
var captainChair = RequireBox(study, "outfit-BRIDGE-captain-chair");
var pilotSeat = RequireBox(study, "outfit-BRIDGE-pilot-seat");
var dais = CadQuery.Bounds(study, "outfit-BRIDGE-command-dais-top");
var overhead = RequireBox(study, "outfit-BRIDGE-overhead");
var captainConsole = BoxesNamed(study, "outfit-BRIDGE-console")
    .OrderBy(box => box.Center.Z)
    .First();
var pilotConsole = BoxesNamed(study, "outfit-BRIDGE-console")
    .OrderBy(box => box.Center.Z)
    .Last();

const float bridgeFloor = 4.40f;
var captainFloor = dais.Max.Y;
var captain = Seat(session, "Captain", captainChair, captainFloor);
var pilot = Seat(session, "Pilot", pilotSeat, bridgeFloor);
pilot.Shoulder(CadMannequinSide.Left, 78f)
    .Shoulder(CadMannequinSide.Right, 78f)
    .Elbow(CadMannequinSide.Left, 12f)
    .Elbow(CadMannequinSide.Right, 12f);

session.Mannequin("Watch", CadMannequinPose.Stand, x: 1.55f, y: bridgeFloor, z: 24.10f);

var report = new ClearanceReport(
    Measure("Captain", captain, captainChair, captainConsole, overhead, ceilingY: bridgeFloor + 3.20f),
    Measure("Pilot", pilot, pilotSeat, pilotConsole, overhead, ceilingY: bridgeFloor + 3.20f),
    MeasureStanding(session.Rig("Watch"), ceilingY: bridgeFloor + 3.20f));

var cadOut = Path.Combine(outDir, "bridge-crew.cadjson");
var png = Path.Combine(outDir, "bridge-crew.png");
var sheet = Path.Combine(outDir, "bridge-crew-sheet.png");
var json = Path.Combine(outDir, "clearance.json");
session.Save(cadOut);
session.ExportPng(png, new CadView().Orbit(42f).Elevation(32f).AimAt(0f, 5.3f, 27.0f).Distance(7.2f));
session.Snapshot(sheet);
File.WriteAllText(json, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

Console.WriteLine(CadQuery.Describe(study));
Console.WriteLine($"captain hip gap {report.Captain.HipAboveSeatMeters:0.000} m, console reach {report.Captain.HandToConsoleMeters:0.000} m, knee in console {report.Captain.KneeInsideConsole}");
Console.WriteLine($"pilot hip gap {report.Pilot.HipAboveSeatMeters:0.000} m, console reach {report.Pilot.HandToConsoleMeters:0.000} m, knee in console {report.Pilot.KneeInsideConsole}");
Console.WriteLine($"watch headroom {report.Watch.HeadroomMeters:0.000} m");
Console.WriteLine(png);
Console.WriteLine(sheet);
Console.WriteLine(json);
return 0;

string? Arg(string name)
{
    var index = Array.FindIndex(args, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string? FindNewestAcceptedCad()
{
    var root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Novolis", "CalypsoCad", "accepted");
    if (!Directory.Exists(root))
        return null;

    return Directory.EnumerateDirectories(root)
        .Select(directory => Path.Combine(directory, "calypso.cadjson"))
        .Where(File.Exists)
        .Select(path => new FileInfo(path))
        .OrderByDescending(file => file.LastWriteTimeUtc)
        .Select(file => file.FullName)
        .FirstOrDefault();
}

static bool IsBridge(CadEntity entity)
{
    var name = entity.Name ?? "";
    return name.Contains("BRIDGE", StringComparison.OrdinalIgnoreCase);
}

static CadMannequinRig Seat(CadSession session, string name, BoxPose seat, float floorY)
{
    return session.Mannequin(name, CadMannequinPose.Sit, x: seat.Center.X, y: floorY, z: seat.Center.Z);
}

static CrewClearance Measure(
    string name,
    CadMannequinRig rig,
    BoxPose seat,
    BoxPose console,
    BoxPose overhead,
    float ceilingY)
{
    var world = rig.Entity.SolveMannequin();
    var height = CadMannequin.HeightOf(rig.Entity);
    var headTop = CadMannequinSolver.HeadTop(world, height);
    var hips = world.Position(CadMannequinPart.Hips);
    var leftHand = world.Position(CadMannequinPart.LeftHand);
    var rightHand = world.Position(CadMannequinPart.RightHand);
    var leftKnee = world.Position(CadMannequinPart.LeftShin);
    var rightKnee = world.Position(CadMannequinPart.RightShin);
    return new CrewClearance(
        name,
        hips.Y - seat.Top,
        MathF.Min(DistanceToBox(leftHand, console), DistanceToBox(rightHand, console)),
        MathF.Min(DistanceToBox(leftKnee, console), DistanceToBox(rightKnee, console)),
        overhead.Bottom - headTop,
        ceilingY - headTop,
        Contains(console, leftKnee) || Contains(console, rightKnee));
}

static StandingClearance MeasureStanding(CadMannequinRig rig, float ceilingY)
{
    var world = rig.Entity.SolveMannequin();
    var headTop = CadMannequinSolver.HeadTop(world, CadMannequin.HeightOf(rig.Entity));
    return new StandingClearance(rig.Name, ceilingY - headTop);
}

static BoxPose RequireBox(CadDocument document, string name)
{
    var entity = document.Entities.FirstOrDefault(item =>
        string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"Missing {name}.");
    if (!CadShipGeometry.TryGetBox(entity, out var center, out var half))
        throw new InvalidOperationException($"{name} is not a box.");
    return new BoxPose(name, center, half);
}

static List<BoxPose> BoxesNamed(CadDocument document, string name) =>
    document.Entities
        .Where(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
        .Select(item =>
        {
            if (!CadShipGeometry.TryGetBox(item, out var center, out var half))
                throw new InvalidOperationException($"{name} is not a box.");
            return new BoxPose(name, center, half);
        })
        .ToList();

static float DistanceToBox(Vector3 point, BoxPose box)
{
    var dx = MathF.Max(MathF.Abs(point.X - box.Center.X) - box.Half.X, 0f);
    var dy = MathF.Max(MathF.Abs(point.Y - box.Center.Y) - box.Half.Y, 0f);
    var dz = MathF.Max(MathF.Abs(point.Z - box.Center.Z) - box.Half.Z, 0f);
    return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
}

static bool Contains(BoxPose box, Vector3 point) =>
    MathF.Abs(point.X - box.Center.X) <= box.Half.X
    && MathF.Abs(point.Y - box.Center.Y) <= box.Half.Y
    && MathF.Abs(point.Z - box.Center.Z) <= box.Half.Z;

