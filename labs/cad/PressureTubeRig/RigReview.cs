using System.Globalization;
using System.Text;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace PressureTubeRig;

internal static class RigReview
{
    public static IReadOnlyList<string> Render(string folder, CadSession session, LabResult lab)
    {
        Directory.CreateDirectory(folder);
        var cameras = new[]
        {
            new CadRenderView("iso", new(14.5f, 6.2f, -11.5f), new(0f, RigSpec.AxisY, 0f), 28, 2),
            new CadRenderView("cutaway", new(6.8f, 3.4f, -2.4f), new(0f, RigSpec.AxisY, 0.2f), 28, 3),
            new CadRenderView("walkway", new(0.06f, RigSpec.WalkwayTop + 1.42f, -2.15f), new(0f, RigSpec.WalkwayTop + 0.55f, 0.15f), 30, 2),
            new CadRenderView("grating", new(0.42f, RigSpec.WalkwayTop + 0.62f, -1.85f), new(0f, RigSpec.WalkwayTop, -0.35f), 35, 2),
            new CadRenderView("slam-open", new(-0.78f, RigSpec.SlamHoldY + 0.10f, RigSpec.SlamTripZ + 0.37f), new(-0.56f, RigSpec.SlamHoldY, RigSpec.SlamTripZ), 36, 1),
            new CadRenderView("slam-mechanism", new(-0.70f, RigSpec.SlamHoldY + 0.08f, RigSpec.SlamTripZ + 0.30f), new(-0.58f, RigSpec.SlamHoldY, RigSpec.SlamTripZ + 0.07f), 34, 1),
            new CadRenderView("slam-shut", new(1.28f, RigSpec.WalkwayTop + 1.52f, 1.75f), new(0f, RigSpec.WalkwayTop + 1.12f, RigSpec.SlamStationZ), 34, 2),
            new CadRenderView("double-sliding", new(RigSpec.SlidingOriginX - 1.20f, RigSpec.WalkwayTop + 1.38f, -2.55f), new(RigSpec.SlidingOriginX, RigSpec.WalkwayTop + 1.00f, RigSpec.SlidingStationZ), 20, 2),
            new CadRenderView("iris", new(RigSpec.IrisOriginX + 0.2f, RigSpec.AxisY + 0.1f, RigSpec.IrisStationZ - 2.4f), new(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ), 35, 2),
            new CadRenderView("cap-aft", new(3.1f, RigSpec.AxisY + 1.15f, -RigSpec.HalfLength - 4.4f), new(0f, RigSpec.AxisY, -RigSpec.HalfLength), 35, 2),
            new CadRenderView("plant", new(-4.6f, 1.7f, -5.4f), new(-1.4f, 0.45f, -2.55f), 35, 2),
            new CadRenderView("sim-iso", new(14.5f, 6.2f, -11.5f), new(0f, RigSpec.AxisY, 0f), 28, 2),
            new CadRenderView("hinged-stress", new(0.55f, RigSpec.WalkwayTop + 1.20f, 3.15f), new(0f, RigSpec.WalkwayTop + 0.95f, RigSpec.SlamLeafZ), 30, 2),
            new CadRenderView("sliding-stress", new(RigSpec.SlidingOriginX + 0.45f, RigSpec.WalkwayTop + 1.20f, 3.25f), new(RigSpec.SlidingOriginX, RigSpec.WalkwayTop + 1.00f, 0.22f), 30, 2),
            new CadRenderView("iris-stress", new(RigSpec.IrisOriginX + 0.20f, RigSpec.AxisY + 0.10f, RigSpec.IrisStationZ - 2.40f), new(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ), 35, 2),
            new CadRenderView("hinged-gas", new(3.55f, 3.85f, -3.45f), new(0f, RigSpec.AxisY, 0f), 28, 2),
            new CadRenderView("sliding-gas", new(RigSpec.SlidingOriginX + 3.55f, 3.85f, -3.45f), new(RigSpec.SlidingOriginX, RigSpec.AxisY, 0f), 28, 2),
            new CadRenderView("iris-gas", new(RigSpec.IrisOriginX + 3.55f, 3.85f, -3.45f), new(RigSpec.IrisOriginX, RigSpec.AxisY, 0f), 28, 2),
            new CadRenderView("hinged-deformed", new(0.85f, RigSpec.WalkwayTop + 1.25f, 3.05f), new(0f, RigSpec.WalkwayTop + 0.95f, RigSpec.SlamLeafZ), 30, 2),
            new CadRenderView("sliding-deformed", new(RigSpec.SlidingOriginX + 0.85f, RigSpec.WalkwayTop + 1.25f, 3.15f), new(RigSpec.SlidingOriginX, RigSpec.WalkwayTop + 1.00f, 0.22f), 30, 2),
            new CadRenderView("iris-deformed", new(RigSpec.IrisOriginX + 0.85f, RigSpec.AxisY + 0.45f, RigSpec.IrisStationZ - 2.55f), new(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ), 32, 2),
        };
        var volumes = new[]
        {
            new AmbientVolume(new(RigSpec.HingedOriginX, RigSpec.AxisY, 0f), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
            new AmbientVolume(new(RigSpec.SlidingOriginX, RigSpec.AxisY, 0f), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
            new AmbientVolume(new(RigSpec.IrisOriginX, RigSpec.AxisY, 0f), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
        };
        var cutaway = new CadClassificationFilter { ExcludeTags = ["shell-starboard"] };
        var written = new List<string>();
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, cameras: cameras.Where(view => view.Name is "iso" or "cap-aft" or "plant").ToArray(), volumes: volumes));
        var closed = SlamShutPose.Capture(session.Document);
        SlamShutPose.HoldOpen(session.Document, closed);
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, classification: cutaway, cameras: cameras.Where(view => view.Name is "slam-open" or "slam-mechanism").ToArray(), volumes: volumes));
        SlamShutPose.Restore(session.Document, closed);
        written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, classification: cutaway, cameras: cameras.Where(view => view.Name is "cutaway" or "walkway" or "grating" or "slam-shut" or "double-sliding" or "iris").ToArray(), volumes: volumes));
        written.AddRange(RenderSim(folder, session, lab, cameras, volumes, cutaway));
        return written;
    }

    private static IReadOnlyList<string> RenderSim(
        string folder,
        CadSession session,
        LabResult lab,
        CadRenderView[] cameras,
        AmbientVolume[] volumes,
        CadClassificationFilter cutaway)
    {
        var written = new List<string>();
        using (SimSkin.Apply(session, lab, new SimFrame(SimKind.PumpDown, 1f, Gas: true, Forces: false)))
        {
            written.AddRange(CadRaylib.RenderDocument(folder, session.Document, RenderPreset.Preview, classification: cutaway, cameras: cameras.Where(view => view.Name is "sim-iso").ToArray(), volumes: volumes));
        }

        foreach (var tube in new[] { "hinged", "sliding", "iris" })
        {
            using (SimSkin.Apply(session, lab, new SimFrame(SimKind.PumpDown, 1f, TubeId: tube, Gas: true, Forces: false, Caps: false)))
                written.AddRange(RenderTube(folder, session, cameras, volumes, tube + "-gas", tube));
            using (SimSkin.Apply(session, lab, new SimFrame(SimKind.Overpressure, 1f, TubeId: tube, Gas: false, Forces: true)))
                written.AddRange(RenderTube(folder, session, cameras, volumes, tube + "-stress", tube));
            using (SimSkin.Apply(session, lab, new SimFrame(SimKind.Overpressure, SimStudy.DeformScale, TubeId: tube, Gas: false, Forces: true)))
                written.AddRange(RenderTube(folder, session, cameras, volumes, tube + "-deformed", tube));
        }

        return written;
    }

    private static IReadOnlyList<string> RenderTube(
        string folder,
        CadSession session,
        CadRenderView[] cameras,
        AmbientVolume[] volumes,
        string camera,
        string tube)
    {
        var filter = new CadClassificationFilter
        {
            ExcludeTags = ["shell-starboard"],
            IncludeTags = tube == "hinged"
                ? ["hinged", "slam-shut"]
                : tube == "sliding"
                    ? ["sliding", "double-sliding"]
                    : ["iris"],
        };
        return CadRaylib.RenderDocument(
            folder,
            session.Document,
            RenderPreset.Preview,
            classification: filter,
            cameras: cameras.Where(view => view.Name == camera).ToArray(),
            volumes: volumes);
    }

    public static void WriteHtml(string path, IReadOnlyList<RigCaseResult> cases, IReadOnlyList<AirlockFinding> proof, IReadOnlyList<string> stills, IReadOnlyList<string> movies, IReadOnlyList<string> failures)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Pressure tube rig</title>");
        html.AppendLine("<style>body{font-family:Segoe UI,sans-serif;max-width:1100px;margin:2rem auto;line-height:1.45} img{width:100%;border:1px solid #ccc;margin:0.4rem 0 1.2rem} .ok{color:#0a6} .fail{color:#b00} table{border-collapse:collapse;width:100%} td,th{border:1px solid #ccc;padding:.35rem .5rem;text-align:left}</style></head><body>");
        html.AppendLine("<h1>Pressure tube test rig</h1>");
        html.AppendLine("<p>Standalone Novolis CAD fixture. Closures follow Calypso lock sizes and the Books 2 m spine iris. Stress, flex, and gas flow are drawn on the 3D solids. Screening numbers are lab assumptions.</p>");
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
            html.Append("<h2>").Append(name).Append("</h2><video controls src=\"")
                .Append(Path.GetFileName(movie)).Append("\"></video>");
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
