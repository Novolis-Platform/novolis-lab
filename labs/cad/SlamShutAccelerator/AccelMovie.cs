using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace SlamShutAccelerator;

internal static class AccelMovie
{
    private const int Frames = 32;
    private const int Fps = 10;

    public static string Render(string folder, CadSession session)
    {
        Directory.CreateDirectory(folder);
        var document = session.Document;
        var snapshots = AccelPose.Capture(document);
        var camera = new CadRenderView("frame", new(0.112f, 0.092f, 0.128f), new(0.00f, AccelSpec.DoorY, 0.028f), 38, 1.15);
        var frames = Path.Combine(folder, "trip-frames");
        Directory.CreateDirectory(frames);
        try
        {
            var progress = 0f;
            for (var i = 0; i < Frames; i++)
            {
                var t = i / (float)(Frames - 1);
                var pressure = PressureAt(t);
                if (pressure < AccelSpec.TripKPa)
                    progress = MathF.Min(1f, progress + 0.08f);
                var state = AccelPose.FromPressure(pressure, progress);
                AccelPose.Apply(document, snapshots, state);
                RenderFrame(frames, i, document, camera);
                CadWalkthrough.Overlay(Path.Combine(frames, $"{i:0000}.png"), canvas => AccelHud.Draw(canvas, 768, 432, state));
            }

            var gif = Path.Combine(folder, "accelerator-trip.gif");
            CadWalkthrough.Gif(frames, gif, 0, Frames, Fps);
            return gif;
        }
        finally
        {
            AccelPose.Restore(document, snapshots);
        }
    }

    private static void RenderFrame(string frames, int index, CadDocument document, CadRenderView camera)
    {
        var view = camera with { Name = $"{index:0000}" };
        CadRaylib.RenderDocument(frames, document, RenderPreset.Preview, cameras: [view], volumes: AccelReview.Volumes());
    }

    private static float PressureAt(float t)
    {
        if (t < 0.16f)
            return AccelSpec.CabinKPa;
        if (t < 0.62f)
            return Lerp(AccelSpec.CabinKPa, 22f, (t - 0.16f) / 0.46f);
        return Lerp(22f, AccelSpec.VacuumKPa, (t - 0.62f) / 0.38f);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);
}
