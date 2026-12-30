using System.Text.Json;
using PressureTubeRig;

var outDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Novolis",
    "PressureTubeRig");
string? iris = null;
var render = true;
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
        case "--no-render":
            render = false;
            break;
        default:
            Console.Error.WriteLine("Usage: PressureTubeRig [--out DIR] [--iris IRIS.cadjson] [--no-render]");
            return 2;
    }
}

Directory.CreateDirectory(outDir);
var rigPath = Path.Combine(outDir, "pressure-tube-rig.cadjson");
var session = TubeRigBuilder.Build();
var attached = IrisImport.Attach(session, rigPath, IrisImport.ResolveSource(iris), position: 0f);
session = attached.Session;

var cases = RigCases.Run();
var proof = AirlockProof.Run(session);
var failures = RigChecks.Run(session, attached.Parts).ToList();
failures.AddRange(proof.Where(item => !item.Ok).Select(item => item.Id + ": " + item.Detail));
var stills = render ? RigReview.Render(Path.Combine(outDir, "stills"), session) : [];
var report = new
{
    ok = failures.Count == 0,
    document = rigPath,
    irisParts = attached.Parts,
    cases,
    proof,
    failures,
    stills,
};
File.WriteAllText(Path.Combine(outDir, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
var stillsDir = Path.Combine(outDir, "stills");
Directory.CreateDirectory(stillsDir);
RigReview.WriteHtml(Path.Combine(stillsDir, "index.html"), cases, proof, stills, failures);

Console.WriteLine(rigPath);
Console.WriteLine($"irisParts={attached.Parts}");
foreach (var item in cases)
    Console.WriteLine($"{(item.Ok ? "PASS" : "FAIL")} {item.Id}: {item.Detail}");
foreach (var item in proof)
    Console.WriteLine($"{(item.Ok ? "PASS" : "FAIL")} {item.Id}: {item.Detail}");
foreach (var failure in failures)
    Console.Error.WriteLine("FAIL " + failure);
foreach (var still in stills)
    Console.WriteLine(still);
return failures.Count == 0 ? 0 : 1;
