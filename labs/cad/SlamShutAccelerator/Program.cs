using System.Text.Json;
using SlamShutAccelerator;

var outDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Novolis",
    "SlamShutAccelerator");
var render = true;
var movies = true;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--out" when i + 1 < args.Length:
            outDir = Path.GetFullPath(args[++i]);
            break;
        case "--no-render":
            render = false;
            movies = false;
            break;
        case "--no-movies":
            movies = false;
            break;
        default:
            Console.Error.WriteLine("Usage: SlamShutAccelerator [--out DIR] [--no-render] [--no-movies]");
            return 2;
    }
}

Directory.CreateDirectory(outDir);
var cadPath = Path.Combine(outDir, "slam-shut-accelerator.cadjson");
var session = AccelBuilder.Build();
session.Save(cadPath);

var failures = AccelChecks.Run(session).ToList();
var stillsDir = Path.Combine(outDir, "stills");
Directory.CreateDirectory(stillsDir);
var stills = render ? AccelReview.Render(stillsDir, session) : [];
var moviesWritten = movies ? new[] { AccelMovie.Render(stillsDir, session) } : [];
var report = new
{
    ok = failures.Count == 0,
    document = cadPath,
    failures,
    stills,
    movies = moviesWritten,
};
File.WriteAllText(Path.Combine(outDir, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
AccelReview.WriteHtml(Path.Combine(stillsDir, "index.html"), stills, moviesWritten, failures);

Console.WriteLine(cadPath);
foreach (var failure in failures)
    Console.Error.WriteLine("FAIL " + failure);
foreach (var still in stills)
    Console.WriteLine(still);
foreach (var movie in moviesWritten)
    Console.WriteLine(movie);
return failures.Count == 0 ? 0 : 1;
