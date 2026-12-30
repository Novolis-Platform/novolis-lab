using System.Globalization;
using System.Text;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace PressureTubeRig;

internal static class RigReview
{
    public static IReadOnlyList<string> Render(string folder, CadSession session)
    {
        Directory.CreateDirectory(folder);
        var cameras = new[]
        {
            new CadRenderView("iso", new(8.2f, 4.8f, -9.4f), new(0f, RigSpec.AxisY, -0.4f), 32, 2),
            new CadRenderView("cutaway", new(6.8f, 3.4f, -1.2f), new(0f, RigSpec.AxisY, 0.2f), 28, 3),
            new CadRenderView("walkway", new(0.06f, RigSpec.WalkwayTop + 1.42f, -2.55f), new(0f, RigSpec.WalkwayTop + 0.55f, -0.15f), 30, 2),
            new CadRenderView("grating", new(0.42f, RigSpec.WalkwayTop + 0.62f, -2.15f), new(0f, RigSpec.WalkwayTop, -1.35f), 35, 2),
            new CadRenderView("slam-open", new(0.72f, RigSpec.WalkwayTop + 1.62f, -1.28f), new(-0.55f, RigSpec.WalkwayTop + 1.18f, RigSpec.SlamStationZ + 0.05f), 44, 2),
            new CadRenderView("slam-mechanism", new(RigSpec.SlamHoldX + 0.55f, RigSpec.SlamHoldY + 0.12f, RigSpec.SlamStationZ + 0.58f), new(RigSpec.SlamCylinderX, RigSpec.SlamHoldY, RigSpec.SlamTripZ), 34, 2),
            new CadRenderView("slam-shut", new(1.35f, RigSpec.WalkwayTop + 1.55f, -1.55f), new(0f, RigSpec.WalkwayTop + 1.15f, RigSpec.SlamStationZ), 34, 2),
            new CadRenderView("double-sliding", new(-1.20f, RigSpec.WalkwayTop + 1.38f, -2.55f), new(0f, RigSpec.WalkwayTop + 1.00f, RigSpec.SlidingStationZ), 20, 2),
            new CadRenderView("iris", new(0.2f, RigSpec.AxisY + 0.1f, RigSpec.IrisStationZ - 2.4f), new(0f, RigSpec.AxisY, RigSpec.IrisStationZ), 35, 2),
            new CadRenderView("cap-aft", new(3.1f, RigSpec.AxisY + 1.15f, -RigSpec.HalfLength - 4.4f), new(0f, RigSpec.AxisY, -RigSpec.HalfLength), 35, 2),
            new CadRenderView("plant", new(-4.6f, 1.7f, -7.4f), new(-1.4f, 0.45f, -5.4f), 35, 2),
        };
        var volumes = new[]
        {
            new AmbientVolume(new(0f, RigSpec.AxisY, -3.2f), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
            new AmbientVolume(new(0f, RigSpec.AxisY, 0f), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
            new AmbientVolume(new(0f, RigSpec.AxisY, 3.2f), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
        };
        var cutaway = new CadClassificationFilter { ExcludeTags = ["shell-starboard"] };
        var written = new List<string>();
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, cameras: cameras.Where(view => view.Name is "iso" or "cap-aft" or "plant").ToArray(), volumes: volumes));
        var closed = SlamShutPose.Capture(session.Document);
        SlamShutPose.HoldOpen(session.Document, closed);
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, classification: cutaway, cameras: cameras.Where(view => view.Name is "slam-open" or "slam-mechanism").ToArray(), volumes: volumes));
        SlamShutPose.Restore(session.Document, closed);
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, classification: cutaway, cameras: cameras.Where(view => view.Name is not ("iso" or "cap-aft" or "plant" or "slam-open" or "slam-mechanism")).ToArray(), volumes: volumes));
        return written;
    }

    public static void WriteHtml(string path, IReadOnlyList<RigCaseResult> cases, IReadOnlyList<AirlockFinding> proof, IReadOnlyList<string> stills, IReadOnlyList<string> movies, IReadOnlyList<string> failures)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Pressure tube rig</title>");
        html.AppendLine("<style>body{font-family:Segoe UI,sans-serif;max-width:1100px;margin:2rem auto;line-height:1.45} img{width:100%;border:1px solid #ccc;margin:0.4rem 0 1.2rem} .ok{color:#0a6} .fail{color:#b00} table{border-collapse:collapse;width:100%} td,th{border:1px solid #ccc;padding:.35rem .5rem;text-align:left}</style></head><body>");
        html.AppendLine("<h1>Pressure tube test rig</h1>");
        html.AppendLine("<p>Standalone Novolis CAD fixture. Closures follow Calypso lock sizes and the Books 2 m spine iris. Screening numbers are lab assumptions.</p>");
        html.AppendLine(failures.Count == 0 ? "<p class=\"ok\">Checks passed.</p>" : "<p class=\"fail\">Checks failed.</p>");
        html.AppendLine("<table><tr><th>Case</th><th>Result</th><th>Detail</th></tr>");
        foreach (var item in cases)
        {
            html.Append("<tr><td>").Append(item.Title).Append("</td><td>")
                .Append(item.Ok ? "pass" : "fail").Append("</td><td>")
                .Append(item.Detail).AppendLine("</td></tr>");
        }

        html.AppendLine("</table>");
        html.AppendLine("<h2>Airlock proof</h2>");
        html.AppendLine("<table><tr><th>Closure</th><th>Check</th><th>Result</th><th>Detail</th></tr>");
        foreach (var item in proof)
        {
            html.Append("<tr><td>").Append(item.Closure).Append("</td><td>").Append(item.Title).Append("</td><td>")
                .Append(item.Ok ? "pass" : "fail").Append("</td><td>")
                .Append(item.Detail).AppendLine("</td></tr>");
        }

        html.AppendLine("</table>");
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
        _ = CultureInfo.InvariantCulture;
    }
}
