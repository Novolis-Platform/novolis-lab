using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace PressureTubeRig;

internal static class RigMovie
{
    private const int Frames = 36;
    private const int Fps = 10;
    private const float BowExaggerate = 1f;

    public static IReadOnlyList<string> Render(string folder, CadSession session)
    {
        Directory.CreateDirectory(folder);
        var written = new List<string>
        {
            SlamShut(folder, session),
            IrisForces(folder, session),
            SlidingForces(folder, session),
        };
        return written;
    }

    private static string SlamShut(string folder, CadSession session)
    {
        var document = session.Document;
        var snapshots = SlamShutPose.Capture(document);
        var camera = new CadRenderView("frame", new(-0.78f, RigSpec.SlamHoldY + 0.10f, -1.88f), new(-0.56f, RigSpec.SlamHoldY, RigSpec.SlamTripZ), 36, 1);
        var frames = Path.Combine(folder, "slam-frames");
        Directory.CreateDirectory(frames);
        try
        {
            var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the slam-shut movie.");
            var recorded = SampleTrace(lab.Decompression.Samples, Frames);
            for (var i = 0; i < recorded.Count; i++)
            {
                var sample = recorded[i];
                var state = sample.Slam;
                var aftKPa = (float)(sample.AftPa / 1000.0);
                var cabinKPa = (float)(sample.CabinPa / 1000.0);
                var delta = MathF.Max(0f, cabinKPa - aftKPa);
                SlamShutPose.Apply(document, snapshots, state);

                if (state.Dogged && delta > 1f)
                {
                    var leaf = RigPose.Require(document, "slam-leaf");
                    RigPose.Bow(leaf, delta * 1000f, BowExaggerate, -1f);
                    RigPose.PaintStress(leaf, delta * 1000f, [0.42f, 0.56f, 0.61f]);
                }

                RenderFrame(frames, i, document, camera, cutaway: true);
                var force = ForceLine(delta, 1.980f, 1.080f, RigSpec.SlamLeafT);
                Overlay(frames, i, canvas =>
                {
                    RigHud.Draw(
                        canvas, 768, 432,
                        "Slam-shut as pressure drops",
                        SlamCaption(state, sample.TimeS),
                        cabinKPa,
                        aftKPa,
                        "Cabin side",
                        "Aft side",
                        state.Dogged ? force : null,
                        delta / Math.Max(1f, (float)lab.PeakVacuumDeltaKPa));
                });
            }

            var gif = Path.Combine(folder, "slam-shut.gif");
            CadWalkthrough.Gif(frames, gif, 0, recorded.Count, Fps);
            return gif;
        }
        finally
        {
            SlamShutPose.Restore(document, snapshots);
        }
    }

    private static string IrisForces(string folder, CadSession session)
    {
        var document = session.Document;
        var leaves = RigPose.IrisLeaves(document);
        if (leaves.Count < 24)
            throw new InvalidOperationException("Iris leaves are missing for the force movie.");

        var snapshots = leaves.Select(RigPose.Capture).ToArray();
        foreach (var leaf in leaves)
            RigPose.BakeMesh(document, leaf);

        var camera = new CadRenderView("frame", new(0.15f, RigSpec.AxisY + 0.05f, RigSpec.IrisStationZ - 2.15f), new(0f, RigSpec.AxisY, RigSpec.IrisStationZ), 32, 2);
        var frames = Path.Combine(folder, "iris-frames");
        Directory.CreateDirectory(frames);
        try
        {
            var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the iris movie.");
            var recorded = SampleTrace(lab.Overpressure.Samples, Frames);
            for (var i = 0; i < recorded.Count; i++)
            {
                for (var n = 0; n < leaves.Count; n++)
                    RigPose.Restore(document, snapshots[n]);
                foreach (var leaf in leaves)
                    RigPose.BakeMesh(document, leaf);

                var sample = recorded[i];
                var delta = (float)Math.Max(0.0, (sample.CabinPa - sample.LockPa) / 1000.0);
                foreach (var leaf in leaves)
                {
                    RigPose.Bow(leaf, delta * 1000f, BowExaggerate, -1f);
                    RigPose.PaintStress(leaf, delta * 1000f, [0.55f, 0.62f, 0.68f]);
                }

                RenderFrame(frames, i, document, camera, cutaway: true);
                Overlay(frames, i, canvas =>
                {
                    RigHud.ForceArrows(canvas, 768, 432, delta / Math.Max(1f, (float)lab.PeakOverpressureDeltaKPa));
                    RigHud.Draw(
                        canvas, 768, 432,
                        "Forces on the closed iris",
                        IrisCaption(delta, sample.TimeS),
                        (float)(sample.CabinPa / 1000.0),
                        (float)(sample.LockPa / 1000.0),
                        "Cabin side",
                        "Lock side",
                        IrisForceLine(delta),
                        delta / Math.Max(1f, (float)lab.PeakOverpressureDeltaKPa));
                });
            }

            var gif = Path.Combine(folder, "iris-forces.gif");
            CadWalkthrough.Gif(frames, gif, 0, recorded.Count, Fps);
            return gif;
        }
        finally
        {
            for (var n = 0; n < leaves.Count; n++)
                RigPose.Restore(document, snapshots[n]);
        }
    }

    private static string SlidingForces(string folder, CadSession session)
    {
        var document = session.Document;
        var names = new[] { "slide-leaf-port", "slide-leaf-starboard" };
        var parts = names.Select(name => RigPose.Require(document, name)).ToArray();
        var snapshots = parts.Select(RigPose.Capture).ToArray();
        foreach (var part in parts)
            RigPose.BakeMesh(document, part);

        var camera = new CadRenderView("frame", new(-1.20f, RigSpec.WalkwayTop + 1.38f, -2.55f), new(0f, RigSpec.WalkwayTop + 1.00f, RigSpec.SlidingStationZ), 20, 2);
        var frames = Path.Combine(folder, "sliding-frames");
        Directory.CreateDirectory(frames);
        try
        {
            var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the sliding movie.");
            var recorded = SampleTrace(lab.Overpressure.Samples, Frames);
            for (var i = 0; i < recorded.Count; i++)
            {
                foreach (var snapshot in snapshots)
                    RigPose.Restore(document, snapshot);
                foreach (var part in parts)
                    RigPose.BakeMesh(document, part);

                var sample = recorded[i];
                var delta = (float)Math.Max(0.0, (sample.CabinPa - sample.LockPa) / 1000.0);
                foreach (var part in parts)
                {
                    RigPose.Bow(part, delta * 1000f, BowExaggerate, -1f);
                    RigPose.PaintStress(part, delta * 1000f, snapshots[0].Color ?? [0.40f, 0.54f, 0.60f]);
                }

                RenderFrame(frames, i, document, camera, cutaway: true);
                Overlay(frames, i, canvas =>
                {
                    RigHud.Draw(
                        canvas, 768, 432,
                        "Double-sliding doors under push",
                        SlidingCaption(delta, sample.TimeS),
                        (float)(sample.CabinPa / 1000.0),
                        (float)(sample.LockPa / 1000.0),
                        "Cabin side",
                        "Lock side",
                        ForceLine(delta, 2.005f, 0.620f, RigSpec.SlidingLeafT),
                        delta / Math.Max(1f, (float)lab.PeakOverpressureDeltaKPa));
                });
            }

            var gif = Path.Combine(folder, "sliding-forces.gif");
            CadWalkthrough.Gif(frames, gif, 0, recorded.Count, Fps);
            return gif;
        }
        finally
        {
            foreach (var snapshot in snapshots)
                RigPose.Restore(document, snapshot);
        }
    }

    private static void RenderFrame(string frames, int index, CadDocument document, CadRenderView camera, bool cutaway)
    {
        var name = $"{index:0000}";
        var view = camera with { Name = name };
        var classification = cutaway ? new CadClassificationFilter { ExcludeTags = ["shell-starboard"] } : null;
        var volumes = new[]
        {
            new AmbientVolume(new(0f, RigSpec.AxisY, RigSpec.SlamStationZ), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
            new AmbientVolume(new(0f, RigSpec.AxisY, RigSpec.SlidingStationZ), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
            new AmbientVolume(new(0f, RigSpec.AxisY, RigSpec.IrisStationZ), new(1.6f, 1.6f, 2.4f), new(0.18f, 0.18f, 0.20f)),
        };
        CadRaylib.RenderDocument(frames, document, RenderPreset.Preview, classification: classification, cameras: [view], volumes: volumes);
    }

    private static void Overlay(string frames, int index, Action<SkiaSharp.SKCanvas> draw) =>
        CadWalkthrough.Overlay(Path.Combine(frames, $"{index:0000}.png"), canvas => draw(canvas));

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

    private static string SlamCaption(SlamShutState state, double timeS)
    {
        if (state.Held)
            return state.AftKPa > 95f
                ? $"t={timeS:0.00} s. Both sides hold cabin air. The open leaf is held on the stop by the weak magnet."
                : $"t={timeS:0.00} s. The pump is removing aft air ({state.AftKPa:0.0} kPa). The magnet still holds the leaf on the stop.";
        if (state.Pins < 1f)
            return $"t={timeS:0.00} s. Capsule force is moving the retaining pins.";
        if (state.Open > 0.02f)
            return $"t={timeS:0.00} s. The pins are clear. The spring is driving the plunger into the leaf.";
        if (state.Dogged)
            return $"t={timeS:0.00} s. The leaf is seated and the dogs have locked.";
        return $"t={timeS:0.00} s. Aft gauge {state.AftKPa:0.0} kPa.";
    }

    private static string IrisCaption(float delta, double timeS)
    {
        if (delta < 8f)
            return $"t={timeS:0.00} s. The iris is closed. Almost no pressure difference, so almost no push.";
        return $"t={timeS:0.00} s. {delta:0.0} kPa across the closed doors. Colour is plate stress. Bend is the calculated plate deflection.";
    }

    private static string SlidingCaption(float delta, double timeS)
    {
        if (delta < 8f)
            return $"t={timeS:0.00} s. The double-sliding doors are closed. Almost no push yet.";
        return $"t={timeS:0.00} s. {delta:0.0} kPa on the closed pair. Colour is plate stress. Bend is the calculated plate deflection.";
    }

    private static string ForceLine(float deltaKPa, float spanA, float spanB, float thickness)
    {
        var kilonewtons = deltaKPa * spanA * spanB;
        var plate = PlateStudy.Solve(spanA, spanB, thickness, MathF.Max(deltaKPa, 0.1f) * 1000f);
        return $"Push {kilonewtons:0.0} kN    δ {plate.MaxDeflectionM * 1000f:0.00} mm    σ {plate.MaxStressMPa:0.0} MPa";
    }

    private static string IrisForceLine(float deltaKPa)
    {
        var boreKN = deltaKPa * MathF.PI * RigSpec.IrisBoreRadius * RigSpec.IrisBoreRadius;
        var plate = PlateStudy.Solve(1.500f, 0.378f, 0.0125f, MathF.Max(deltaKPa, 0.1f) * 1000f);
        return $"Bore push {boreKN:0.0} kN    leaf δ {plate.MaxDeflectionM * 1000f:0.00} mm    σ {plate.MaxStressMPa:0.0} MPa";
    }

}
