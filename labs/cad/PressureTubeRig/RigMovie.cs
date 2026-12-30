using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace PressureTubeRig;

internal static class RigMovie
{
    private const int Frames = 48;
    private const int Fps = 24;
    private const int Width = 768;
    private const int Height = 432;

    public static IReadOnlyList<string> Render(string folder, CadSession session)
    {
        Directory.CreateDirectory(folder);
        CadStills.Release();
        try
        {
            return
            [
                SlamShut(folder, session),
                IrisForces(folder, session),
                SlidingForces(folder, session),
            ];
        }
        finally
        {
            CadStills.Release();
        }
    }

    private static string SlamShut(string folder, CadSession session)
    {
        var document = session.Document;
        var snapshots = SlamShutPose.Capture(document);
        var camera = new CadRenderView("frame", new(3.55f, 3.85f, -3.45f), new(0f, RigSpec.AxisY, 0f), 28, 2);
        try
        {
            var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the slam-shut movie.");
            var recorded = SampleTrace(lab.Hinged.Protocol.Samples, Frames);
            return Capture(folder, "slam-shut.mp4", session, camera, "hinged", recorded, sample =>
            {
                SlamShutPose.Apply(document, snapshots, sample.Slam);
            });
        }
        finally
        {
            SlamShutPose.Restore(document, snapshots);
        }
    }

    private static string IrisForces(string folder, CadSession session)
    {
        var camera = new CadRenderView("frame", new(RigSpec.IrisOriginX + 0.85f, RigSpec.AxisY + 0.45f, RigSpec.IrisStationZ - 2.55f), new(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ), 32, 2);
        var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the iris movie.");
        var recorded = SampleTrace(lab.Iris.Protocol.Samples, Frames);
        return Capture(folder, "iris-forces.mp4", session, camera, "iris", recorded, _ => { });
    }

    private static string SlidingForces(string folder, CadSession session)
    {
        var camera = new CadRenderView("frame", new(RigSpec.SlidingOriginX + 0.85f, RigSpec.WalkwayTop + 1.25f, 3.15f), new(RigSpec.SlidingOriginX, RigSpec.WalkwayTop + 1.00f, 0.22f), 30, 2);
        var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the sliding movie.");
        var recorded = SampleTrace(lab.Sliding.Protocol.Samples, Frames);
        return Capture(folder, "sliding-forces.mp4", session, camera, "sliding", recorded, _ => { });
    }

    private static string Capture(
        string folder,
        string fileName,
        CadSession session,
        CadRenderView camera,
        string tube,
        IReadOnlyList<LabSample> recorded,
        Action<LabSample> pose)
    {
        var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before movie capture.");
        var classification = Classification(tube);
        var volumes = Volumes();
        var output = Path.Combine(folder, fileName);
        CadGpuRenderer? renderer = null;
        IDisposable? skin = null;
        try
        {
            pose(recorded[0]);
            skin = SimSkin.Apply(session, lab, new SimFrame(SimKind.Sample, SimStudy.DeformScale, recorded[0], tube, Gas: true, Forces: true));
            var first = Prepare(session.Document, classification, volumes);
            renderer = new CadGpuRenderer(first.Resources, first.Lights, folder, Width, Height, first.Volumes, scale: 1);
            CadVideo.Encode(
                renderer,
                output,
                Fps,
                recorded.Count,
                i =>
                {
                    skin?.Dispose();
                    pose(recorded[i]);
                    skin = SimSkin.Apply(session, lab, new SimFrame(SimKind.Sample, SimStudy.DeformScale, recorded[i], tube, Gas: true, Forces: true));
                    var prepared = Prepare(session.Document, classification, volumes);
                    renderer.Reload(prepared.Resources, prepared.Lights, folder, prepared.Volumes);
                    return camera;
                });
            return output;
        }
        finally
        {
            skin?.Dispose();
            renderer?.Dispose();
        }
    }

    private static (CadCyclesResources Resources, CadAreaLight[] Lights, AmbientVolume[] Volumes) Prepare(
        CadDocument document,
        CadClassificationFilter classification,
        AmbientVolume[] volumes)
    {
        var solids = CadTourSolids.Remaining(document, classification: classification);
        if (solids.Count == 0)
            throw new InvalidOperationException("Movie capture found no drawable mesh.");
        var resources = CadCyclesResources.Translate(document, solids);
        var lights = resources.Lights.Where(light => light.Watts > 0).ToArray();
        if (lights.Length == 0)
            lights = CadStillRig.DefaultLights(resources.Solids);
        return (resources, lights, volumes);
    }

    private static CadClassificationFilter Classification(string tube) => new()
    {
        ExcludeTags = ["shell-starboard"],
        IncludeTags = tube == "hinged"
            ? ["hinged", "slam-shut"]
            : tube == "sliding"
                ? ["sliding", "double-sliding"]
                : ["iris"],
    };

    private static AmbientVolume[] Volumes() =>
    [
        new(new(RigSpec.HingedOriginX, RigSpec.AxisY, RigSpec.SlamStationZ), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
        new(new(RigSpec.SlidingOriginX, RigSpec.AxisY, RigSpec.SlidingStationZ), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
        new(new(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
    ];

    private static IReadOnlyList<LabSample> SampleTrace(IReadOnlyList<LabSample> samples, int count)
    {
        if (samples.Count <= count)
            return samples;
        var picked = new List<LabSample>(count);
        for (var i = 0; i < count; i++)
        {
            var index = (int)Math.Round(i * (samples.Count - 1) / (double)(count - 1));
            picked.Add(samples[index]);
        }

        return picked;
    }
}
