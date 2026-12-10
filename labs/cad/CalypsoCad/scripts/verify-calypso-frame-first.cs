//   dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-frame-first.cs
#:package Novolis.Cad.Primitives@2027.0.*
#:property TargetFramework=net11.0
#:property PublishAot=false
#:property PackAsTool=false
#:property ManagePackageVersionsCentrally=false
#:property ImplicitUsings=enable
#:property Nullable=enable

using System.Text.Json;
using Novolis.Cad.Primitives;

var generated = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Novolis", "CalypsoCad", "generated");
var cadPath = Path.Combine(generated, "calypso.cadjson");
if (!File.Exists(cadPath))
{
    Console.Error.WriteLine($"Missing {cadPath} — run CalypsoCad --generate-only first.");
    Environment.Exit(1);
}

var doc = JsonSerializer.Deserialize<CadDocument>(
    File.ReadAllText(cadPath),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
var failures = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok)
        Console.WriteLine($"  OK  {name}");
    else
    {
        failures++;
        Console.WriteLine($"  FAIL {name}{(detail.Length == 0 ? "" : ": " + detail)}");
    }
}

// Rev I uses connected annulus meshes for the open web frame plates and
// full-athwart chords at deck/hold levels; the old -webplate- token is gone.
// At the aft cargo portal, the floor beam is intentionally replaced by
// coaming-supported side segments so it cannot span the hatch opening.
var annulusPlates = doc.Entities.Count(e => e.Name?.EndsWith("-annulus", StringComparison.OrdinalIgnoreCase) == true);
var frameChords = doc.Entities.Count(e => e.Name?.Contains("-chord-", StringComparison.OrdinalIgnoreCase) == true);
var knees = doc.Entities.Count(e => e.Name?.Contains("-knee-", StringComparison.OrdinalIgnoreCase) == true);
var stringers = doc.Entities.Count(e => e.Name?.StartsWith("stringer-", StringComparison.OrdinalIgnoreCase) == true);
var girders = doc.Entities.Count(e => e.Name?.StartsWith("girder-", StringComparison.OrdinalIgnoreCase) == true);
var deckBeams = doc.Entities.Count(e => e.Name?.Contains("-deckbeam-", StringComparison.OrdinalIgnoreCase) == true);
var frameSteel = doc.Entities.Count(e =>
    e.Name?.StartsWith("frame-", StringComparison.OrdinalIgnoreCase) == true
    && (e.Name.Contains("-annulus", StringComparison.OrdinalIgnoreCase)
        || e.Name.Contains("-chord-", StringComparison.OrdinalIgnoreCase)
        || e.Name.Contains("-web-solid-", StringComparison.OrdinalIgnoreCase)
        || e.Name.Contains("-flange-", StringComparison.OrdinalIgnoreCase)));

Console.WriteLine("Calypso frame-first structure");
Check("transverse web plates", annulusPlates >= 10 && frameChords >= 20,
    $"annulus={annulusPlates} chords={frameChords}");
Check("no portal knees", knees == 0, $"kneeSolids={knees}");
Check("longitudinal girders", stringers + girders >= 24,
    $"stringers={stringers} girders={girders}");
Check("transverse deck beams", deckBeams >= 11, $"count={deckBeams}");
Check("frame annulus/chord steel", frameSteel >= 30, $"count={frameSteel}");

Environment.Exit(failures == 0 ? 0 : 1);
