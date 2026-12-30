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
        var camera = new CadRenderView("frame", new(0.72f, RigSpec.WalkwayTop + 1.62f, -1.28f), new(-0.55f, RigSpec.WalkwayTop + 1.18f, RigSpec.SlamStationZ + 0.05f), 44, 2);
        var frames = Path.Combine(folder, "slam-frames");
        Directory.CreateDirectory(frames);
        try
        {
            var slamProgress = 0f;
            for (var i = 0; i < Frames; i++)
            {
                var t = i / (float)(Frames - 1);
                var aftKPa = SlamAftPressure(t);
                var delta = MathF.Max(0f, RigSpec.CabinPressureKPa - aftKPa);
                if (aftKPa < RigSpec.SlamTripKPa)
                    slamProgress = MathF.Min(1f, slamProgress + 0.07f);
                var state = SlamShutPose.FromPressure(aftKPa, slamProgress);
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
                        SlamCaption(state),
                        RigSpec.CabinPressureKPa,
                        aftKPa,
                        "Cabin side",
                        "Aft side",
                        state.Dogged ? force : null,
                        delta / RigSpec.OverpressureKPa);
                });
            }

            var gif = Path.Combine(folder, "slam-shut.gif");
            CadWalkthrough.Gif(frames, gif, 0, Frames, Fps);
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
            for (var i = 0; i < Frames; i++)
            {
                for (var n = 0; n < leaves.Count; n++)
                    RigPose.Restore(document, snapshots[n]);
                foreach (var leaf in leaves)
                    RigPose.BakeMesh(document, leaf);

                var t = i / (float)(Frames - 1);
                var delta = IrisDelta(t);
                foreach (var leaf in leaves)
                {
                    RigPose.Bow(leaf, delta * 1000f, BowExaggerate, -1f);
                    RigPose.PaintStress(leaf, delta * 1000f, [0.55f, 0.62f, 0.68f]);
                }

                RenderFrame(frames, i, document, camera, cutaway: true);
                Overlay(frames, i, canvas =>
                {
                    RigHud.ForceArrows(canvas, 768, 432, delta / RigSpec.OverpressureKPa);
                    RigHud.Draw(
                        canvas, 768, 432,
                        "Forces on the closed iris",
                        IrisCaption(delta),
                        RigSpec.CabinPressureKPa + MathF.Max(0f, delta - RigSpec.CabinPressureKPa),
                        MathF.Max(0f, RigSpec.CabinPressureKPa - delta),
                        "High-pressure side",
                        "Far side",
                        IrisForceLine(delta),
                        delta / RigSpec.OverpressureKPa);
                });
            }

            var gif = Path.Combine(folder, "iris-forces.gif");
            CadWalkthrough.Gif(frames, gif, 0, Frames, Fps);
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
            for (var i = 0; i < Frames; i++)
            {
                foreach (var snapshot in snapshots)
                    RigPose.Restore(document, snapshot);
                foreach (var part in parts)
                    RigPose.BakeMesh(document, part);

                var t = i / (float)(Frames - 1);
                var delta = IrisDelta(t);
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
                        SlidingCaption(delta),
                        RigSpec.CabinPressureKPa + MathF.Max(0f, delta - RigSpec.CabinPressureKPa),
                        MathF.Max(0f, RigSpec.CabinPressureKPa - delta),
                        "High-pressure side",
                        "Far side",
                        ForceLine(delta, 2.005f, 0.620f, RigSpec.SlidingLeafT),
                        delta / RigSpec.OverpressureKPa);
                });
            }

            var gif = Path.Combine(folder, "sliding-forces.gif");
            CadWalkthrough.Gif(frames, gif, 0, Frames, Fps);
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

    private static float SlamAftPressure(float t)
    {
        if (t < 0.18f)
            return RigSpec.CabinPressureKPa;
        if (t < 0.72f)
            return Lerp(RigSpec.CabinPressureKPa, 18f, (t - 0.18f) / 0.54f);
        return Lerp(18f, RigSpec.VacuumKPa, (t - 0.72f) / 0.28f);
    }

    private static float IrisDelta(float t)
    {
        if (t < 0.12f)
            return 0f;
        if (t < 0.55f)
            return Lerp(0f, RigSpec.DesignDeltaKPa, (t - 0.12f) / 0.43f);
        return Lerp(RigSpec.DesignDeltaKPa, RigSpec.OverpressureKPa, (t - 0.55f) / 0.45f);
    }

    private static string SlamCaption(SlamShutState state)
    {
        if (state.Held)
            return state.AftKPa > 95f
                ? "Both sides hold cabin air. The open leaf is held on the wall by the weak magnet."
                : $"Air is leaving the aft side ({state.AftKPa:0} kPa). The magnet still holds the leaf on the wall.";
        if (state.Release < 1f)
            return "Pressure is now dangerous. The wall bladders swell and push the levers off the cocked spring.";
        if (state.Open > 0.02f)
            return "The levers have released the spring. The cylinder spring drives the leaf off the wall into the frame.";
        if (state.Dogged && state.AftKPa > 5f)
            return "The leaf is seated and the dogs have locked. Cabin air is held on this side.";
        return "Aft side is near vacuum. The closed slam-shut is carrying about 1 atm of push.";
    }

    private static string IrisCaption(float delta)
    {
        if (delta < 8f)
            return "The iris is closed. Almost no pressure difference, so almost no push.";
        if (delta < RigSpec.DesignDeltaKPa - 1f)
            return "Cabin air on one side, falling pressure on the other. The air pushes on every leaf.";
        if (delta < RigSpec.OverpressureKPa - 1f)
            return $"{delta:0.0} kPa across the iris. Colour is plate stress. Bend is the calculated plate deflection.";
        return $"{delta:0.0} kPa across the iris. This is the tightest closure in the rig.";
    }

    private static string SlidingCaption(float delta)
    {
        if (delta < 8f)
            return "The double-sliding doors are closed. Almost no push yet.";
        if (delta < RigSpec.DesignDeltaKPa - 1f)
            return "Pressure is rising. Both leaves take the push and meet in the middle.";
        if (delta < RigSpec.OverpressureKPa - 1f)
            return $"{delta:0.0} kPa on the closed pair. Colour is plate stress. Bend is the calculated plate deflection.";
        return $"{delta:0.0} kPa on the closed pair. The leaves stay shut and carry the load.";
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

    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);
}
