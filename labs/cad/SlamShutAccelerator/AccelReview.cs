using System.Text;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace SlamShutAccelerator;

internal static class AccelReview
{
    public static IReadOnlyList<string> Render(string folder, CadSession session)
    {
        Directory.CreateDirectory(folder);
        var cameras = Cameras();
        var volumes = Volumes();
        var written = new List<string>();
        var closed = AccelPose.Capture(session.Document);
        AccelPose.HoldOpen(session.Document, closed);
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, cameras: cameras.Where(view => view.Name.Contains("armed", StringComparison.Ordinal)).ToArray(), volumes: volumes));
        AccelPose.Fire(session.Document, closed);
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, cameras: cameras.Where(view => view.Name.Contains("fired", StringComparison.Ordinal)).ToArray(), volumes: volumes));
        AccelPose.Restore(session.Document, closed);
        return written;
    }

    public static void WriteHtml(string path, IReadOnlyList<string> stills, IReadOnlyList<string> movies, IReadOnlyList<string> failures)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Slam-shut accelerator</title>");
        html.AppendLine("<style>body{font-family:Segoe UI,sans-serif;max-width:980px;margin:2rem auto;line-height:1.45} img{width:100%;border:1px solid #ccc;margin:0.4rem 0 1.2rem} .ok{color:#0a6} .fail{color:#b00}</style></head><body>");
        html.AppendLine("<h1>Slam-shut accelerator</h1>");
        html.AppendLine("<p>Fire-door-magnet sized CAD reference of the Books pressure-triggered spring accelerator. A crossbow-style nut and sear hold the cocked spring; the capsule only pulls the hair trigger.</p>");
        html.AppendLine(failures.Count == 0 ? "<p class=\"ok\">Checks passed.</p>" : "<p class=\"fail\">Checks failed.</p>");
        foreach (var failure in failures)
            html.Append("<p class=\"fail\">").Append(failure).AppendLine("</p>");
        foreach (var movie in movies)
        {
            var name = Path.GetFileNameWithoutExtension(movie);
            html.Append("<h2>").Append(name).Append("</h2><img src=\"")
                .Append(Path.GetFileName(movie)).Append("\" alt=\"").Append(name).AppendLine("\">");
        }

        foreach (var still in stills)
        {
            var name = Path.GetFileNameWithoutExtension(still);
            html.Append("<h2>").Append(name).Append("</h2><img src=\"")
                .Append(Path.GetFileName(still)).Append("\" alt=\"").Append(name).AppendLine("\">");
        }

        html.AppendLine("</body></html>");
        File.WriteAllText(path, html.ToString());
    }

    public static CadRenderView[] Cameras() =>
    [
        new("iso-armed", new(0.112f, 0.092f, 0.128f), new(0.00f, AccelSpec.DoorY, 0.028f), 38, 1.15),
        new("window-armed", new(0.074f, 0.056f, 0.082f), new(AccelSpec.AxisX, AccelSpec.AxisY, 0.050f), 42, 1.0),
        new("door-armed", new(0.092f, 0.058f, 0.032f), new(-0.008f, AccelSpec.DoorY, 0.026f), 40, 1.0),
        new("iso-fired", new(0.112f, 0.092f, 0.118f), new(0.00f, AccelSpec.DoorY, 0.020f), 38, 1.15),
        new("window-fired", new(0.074f, 0.056f, 0.076f), new(AccelSpec.AxisX, AccelSpec.AxisY, 0.044f), 42, 1.0),
        new("door-fired", new(0.072f, 0.066f, 0.084f), new(0.00f, AccelSpec.DoorY, 0.012f), 42, 1.05),
    ];

    public static AmbientVolume[] Volumes() =>
    [
        new(new(0f, AccelSpec.DoorY, 0.024f), new(0.08f, 0.06f, 0.08f), new(0.20f, 0.20f, 0.22f)),
    ];
}
