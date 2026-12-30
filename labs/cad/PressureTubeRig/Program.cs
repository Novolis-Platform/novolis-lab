using System.Globalization;
using System.Text.Json;
using PressureTubeRig;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

var outDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Novolis",
    "PressureTubeRig");
string? iris = null;
string? accelerator = null;
var render = true;
var movies = false;
var moviesOnly = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--out" when i + 1 < args.Length:
            outDir = Path.GetFullPath(args[++i]);
            break;
        case "--iris" when i + 1 < args.Length:
            iris = args[++i];
            break;
        case "--accelerator" when i + 1 < args.Length:
            accelerator = args[++i];
            break;
        case "--no-render":
            render = false;
            movies = false;
            break;
        case "--no-movies":
            movies = false;
            break;
        case "--movies":
            movies = true;
            break;
        case "--movies-only":
            moviesOnly = true;
            render = false;
            movies = true;
            break;
        default:
            Console.Error.WriteLine("Usage: PressureTubeRig [--out DIR] [--iris IRIS.cadjson] [--accelerator ACCEL.cadjson] [--no-render] [--movies] [--no-movies] [--movies-only]");
            return 2;
    }
}

Directory.CreateDirectory(outDir);
var rigPath = Path.Combine(outDir, "pressure-tube-rig.cadjson");
var session = TubeRigBuilder.Build();
AccelImport.Attach(session, rigPath, AccelImport.ResolveSource(accelerator));
ClosureAssemblies.AddHoldStop(session);
var attached = IrisImport.Attach(session, rigPath, IrisImport.ResolveSource(iris), position: 10f);
session = attached.Session;
ClosureAssemblies.AddIrisSeals(session);
IrisRepair.Add(session);
var lab = LabRun.Execute(session);
var witness = LabRun.LastWitness ?? throw new InvalidOperationException("The laboratory witness is required.");
var cases = RigCases.Run(lab);
var proof = AirlockProof.Run(session, lab);
var exports = LabExport.Write(outDir, lab, witness, cases, proof);
var failures = RigChecks.Run(session, attached.Parts).ToList();
failures.AddRange(cases.Where(item => item.Label == "fail").Select(item => item.Id + ": " + item.Detail));
failures.AddRange(proof.Where(item => item.Label == "fail").Select(item => item.Id + ": " + item.Detail));
var stillsDir = Path.Combine(outDir, "stills");
Directory.CreateDirectory(stillsDir);
var stills = render
    ? RigReview.Render(stillsDir, session, lab)
    : Directory.GetFiles(stillsDir, "*.png").OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
var moviesWritten = movies ? RigMovie.Render(stillsDir, session) : [];
var report = new
{
    ok = failures.Count == 0,
    document = rigPath,
    irisParts = attached.Parts,
    cases,
    proof,
    witness,
    exports,
    failures,
    stills,
    movies = moviesWritten,
};
File.WriteAllText(Path.Combine(outDir, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
RigReview.WriteHtml(Path.Combine(stillsDir, "index.html"), cases, proof, stills, moviesWritten, failures);

Console.WriteLine(rigPath);
Console.WriteLine($"irisParts={attached.Parts}");
foreach (var export in exports)
    Console.WriteLine(export);
foreach (var item in cases)
    Console.WriteLine($"{item.Label.ToUpperInvariant()} {item.Id}: {item.Detail}");
foreach (var item in proof)
    Console.WriteLine($"{item.Label.ToUpperInvariant()} {item.Id}: {item.Detail}");
foreach (var failure in failures)
    Console.Error.WriteLine("FAIL " + failure);
foreach (var still in stills)
    Console.WriteLine(still);
foreach (var movie in moviesWritten)
    Console.WriteLine(movie);
_ = moviesOnly;
return failures.Count == 0 ? 0 : 1;
