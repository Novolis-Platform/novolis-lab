using System;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;

namespace CalypsoCad.Session;

/// <summary>One immutable selection per process. Outputs never double as input search paths.</summary>
internal static class CalypsoInputs
{
    private static readonly Lazy<Selection> Current = new(Resolve);
    private sealed record Selection(string Arrangement, string Hull, bool UsesArr002, string Output, string Vessel, bool Crown, bool Rigging, bool Ramp);
    public static bool Ramp => Current.Value.Ramp;
    public static bool Crown => Current.Value.Crown;
    public static string Arrangement => Current.Value.Arrangement;
    public static string Hull => Current.Value.Hull;
    public static bool UsesArr002 => Current.Value.UsesArr002;
    public static string Output => Current.Value.Output;
    public static string Preview => Path.Combine(Current.Value.Vessel, "engineering", "checks",
        Current.Value.Rigging ? "rigging-review" : UsesArr002 ? "arr-002" : "accepted");
    public static string Project => ProjectFromSource();
    private static string ProjectFromSource([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, ".."));
    public static string Documents => Path.Combine(Output, "docs");
    public static string Internals => Path.Combine(Documents, "internals");

    private static Selection Resolve()
    {
        var books = Environment.GetEnvironmentVariable("CALYPSO_BOOKS_ROOT");
        var bundle = Environment.GetEnvironmentVariable("CALYPSO_BUNDLE");
        if (string.IsNullOrWhiteSpace(books) == string.IsNullOrWhiteSpace(bundle))
            throw new InvalidOperationException("Set exactly one of CALYPSO_BOOKS_ROOT (Books checkout) or CALYPSO_BUNDLE (versioned vessel directory).");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(!string.IsNullOrWhiteSpace(bundle) ? bundle : ResolveBooksVessel(books!)));
        var manifest = Path.Combine(root, "vessel.json");
        if (!File.Exists(manifest))
            throw new FileNotFoundException($"Check CALYPSO_BOOKS_ROOT or CALYPSO_BUNDLE. Missing {manifest}");
        using var json = JsonDocument.Parse(File.ReadAllBytes(manifest));
        var m = json.RootElement;
        if (m.GetProperty("schema").GetString() != "calypso-vessel-v1")
            throw new InvalidDataException("Expected calypso-vessel-v1.");
        var accepted = m.GetProperty("accepted").GetString();
        var variant = Environment.GetEnvironmentVariable("CALYPSO_VARIANT");
        var rigging = variant == "rigging";
        if (rigging && accepted != "J")
            throw new InvalidDataException("Rigging review requires Rev J.");
        var candidate = variant switch
        {
            null or "" or "accepted" or "rigging" => false,
            "arr-002" => accepted is not ("I" or "J" or "K"),
            "rev-j" => accepted != "J",
            "rev-k" => accepted != "K",
            _ => throw new InvalidOperationException("CALYPSO_VARIANT must be accepted, arr-002, rev-j, rev-k or rigging.")
        };
        var source = Path.Combine(root, m.GetProperty("source").GetString()!);
        if (candidate)
            source = Path.Combine(source, m.GetProperty("candidate").GetProperty("directory").GetString()!);
        string Input(string field, string id)
        {
            var name = rigging && field == "arrangement"
                ? m.GetProperty("riggingCandidate").GetProperty("arrangement").GetString()!
                : m.GetProperty(field).GetString()!;
            var path = Path.GetFullPath(Path.Combine(source, name));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Input outside vessel directory.");
            using var file = JsonDocument.Parse(File.ReadAllBytes(path));
            if (file.RootElement.GetProperty("drawing").GetString() != id)
                throw new InvalidDataException($"Expected {id} at {path}");
            if (field == "arrangement" && file.RootElement.GetProperty("rev").GetString() !=
                (candidate ? m.GetProperty("candidate").GetProperty("revision") : m.GetProperty("accepted")).GetString())
                throw new InvalidDataException($"Revision mismatch at {path}");
            return path;
        }
        var revision = candidate ? m.GetProperty("candidate").GetProperty("revision").GetString() : accepted;
        if (candidate && variant != "rev-" + revision?.ToLowerInvariant() && variant != "arr-002")
            throw new InvalidDataException("Candidate revision does not match requested variant.");
        var ga = Input("arrangement", "CAL-INT-GA-001");
        var hull = Input("hull", "CAL-HULL-CAD-001");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(File.ReadAllBytes(ga));
        hash.AppendData(File.ReadAllBytes(hull));
        var key = Convert.ToHexString(hash.GetHashAndReset());
        var output = Environment.GetEnvironmentVariable("CALYPSO_GENERATED_DIRECTORY") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Novolis", "CalypsoCad");
        return new(ga, hull, candidate || accepted is "I" or "J" or "K", Path.Combine(Path.GetFullPath(output),
            rigging ? "rigging-review" : candidate ? "arr-002-review" : "accepted", key[..16]), root, revision is "J" or "K", rigging, revision == "K");
    }

    private static string ResolveBooksVessel(string books)
    {
        var series = Path.Combine(books, "src/Fiction/galactic-confederation/the-calypso-cycle");
        var cad = Path.Combine(series, "Cad/calypso");
        if (File.Exists(Path.Combine(cad, "vessel.json")))
            return cad;
        var assets = Path.Combine(series, "Assets/ships/calypso");
        if (File.Exists(Path.Combine(assets, "vessel.json")))
            return assets;
        return Path.Combine(series, "References/ships/calypso");
    }
}