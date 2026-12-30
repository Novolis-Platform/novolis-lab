using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace PressureTubeRig;

internal static class TubeRigBuilder
{
    public static CadSession Build()
    {
        var session = CadSession.Create("pressure-tube-rig");
        AddShell(session);
        AddCaps(session);
        AddFrames(session);
        AddWalkway(session);
        AddSaddles(session);
        AddPlant(session);
        ClosureAssemblies.AddSlamShut(session);
        ClosureAssemblies.AddDoubleSliding(session);
        ClosureAssemblies.AddIrisBulkhead(session);
        return session;
    }

    private static void AddShell(CadSession session)
    {
        RigMeshes.Add(session, "shell-port", RigMeshes.HalfShell(false, RigSpec.ShellSlices),
            [0.55f, 0.58f, 0.62f], "steel", "shell", "shell-port", "pressure-boundary");
        RigMeshes.Add(session, "shell-starboard", RigMeshes.HalfShell(true, RigSpec.ShellSlices),
            [0.50f, 0.54f, 0.58f], "steel", "shell", "shell-starboard", "pressure-boundary");
    }

    private static void AddCaps(CadSession session)
    {
        foreach (var (name, z, sign) in new[] { ("cap-aft", -RigSpec.HalfLength - RigSpec.CapThickness * 0.5f, -1f), ("cap-forward", RigSpec.HalfLength + RigSpec.CapThickness * 0.5f, 1f) })
        {
            var center = new Vector3(0f, RigSpec.AxisY, z);
            RigMeshes.Add(session, name, RigMeshes.Disk(RigSpec.OuterRadius + 0.04f, RigSpec.CapThickness, center, RigSpec.ShellSlices),
                [0.42f, 0.45f, 0.48f], "steel", "cap", "pressure-boundary");
            RigMeshes.Add(session, name + "-flange",
                RigMeshes.Ring(RigSpec.FlangeOuter * 0.5f, RigSpec.OuterRadius - 0.01f, RigSpec.FlangeThickness,
                    new Vector3(0f, RigSpec.AxisY, sign * RigSpec.HalfLength), RigSpec.ShellSlices),
                [0.38f, 0.40f, 0.43f], "steel", "flange");
            for (var i = 0; i < RigSpec.CapBolts; i++)
            {
                var a = i / (float)RigSpec.CapBolts * MathF.PI * 2f;
                var bolt = Body.Cylinder(RigSpec.BoltDiameter, RigSpec.CapThickness + RigSpec.FlangeThickness + 0.02f, name + "-bolt-" + i, [0.22f, 0.23f, 0.24f])
                    .Rotate(Vector3.UnitX, 90f)
                    .Move(RigSpec.BoltCircle * 0.5f * MathF.Cos(a), RigSpec.AxisY + RigSpec.BoltCircle * 0.5f * MathF.Sin(a), z);
                session.Add(bolt, name + "-bolt-" + i);
                session.Material(name + "-bolt-" + i, "steel");
                session.Tag(name + "-bolt-" + i, "fastener");
            }

            var port = Body.Cylinder(0.080f, 0.12f, name + "-port", [0.70f, 0.55f, 0.18f])
                .Rotate(Vector3.UnitX, 90f)
                .Move(0f, RigSpec.AxisY + 0.55f, z + sign * 0.08f);
            session.Add(port, name + "-port");
            session.Material(name + "-port", "stainless");
            session.Tag(name + "-port", "instrument");
        }
    }

    private static void AddFrames(CadSession session)
    {
        var z = -RigSpec.HalfLength + RigSpec.FramePitch;
        var n = 0;
        while (z < RigSpec.HalfLength - 0.4f)
        {
            if (MathF.Abs(z - RigSpec.SlamStationZ) > 0.25f
                && MathF.Abs(z - RigSpec.SlidingStationZ) > 0.25f
                && MathF.Abs(z - RigSpec.IrisStationZ) > 0.25f)
            {
                var name = "frame-" + n;
                RigMeshes.Add(session, name,
                    RigMeshes.Ring(RigSpec.InnerRadius + 0.002f, RigSpec.InnerRadius - RigSpec.FrameWeb, 0.012f,
                        new Vector3(0f, RigSpec.AxisY, z), RigSpec.ShellSlices),
                    [0.62f, 0.48f, 0.28f], "steel", "frame");
                n++;
            }

            z += RigSpec.FramePitch;
        }
    }

    private static void AddWalkway(CadSession session)
    {
        var y = RigSpec.WalkwayTop - RigSpec.GratingDepth * 0.5f;
        var segments = new[]
        {
            ("walkway-grating", -5.20f, RigSpec.SlamStationZ - 0.08f),
            ("walkway-grating-lock", RigSpec.SlamStationZ + 0.08f, RigSpec.SlidingStationZ - 0.08f),
            ("walkway-grating-iris", RigSpec.SlidingStationZ + 0.08f, RigSpec.IrisStationZ - 0.08f),
            ("walkway-grating-forward", RigSpec.IrisStationZ + 0.08f, 5.20f),
        };
        foreach (var (name, z0, z1) in segments)
        {
            var stock = CadWeldment.Grating(
                "steel",
                [0f, y, (z0 + z1) * 0.5f],
                2,
                z1 - z0,
                RigSpec.WalkwayWidth,
                RigSpec.GratingDepth,
                RigSpec.GratingWeb,
                RigSpec.GratingBar,
                0.018f,
                RigSpec.GratingPitch);
            var grating = new CadEntity
            {
                Name = name,
                Kind = "mesh",
                Material = "steel",
                Color = [0.35f, 0.37f, 0.34f],
                LayerId = CadVec.EnsureDefaultLayer(session.Document),
                Tags = ["walkway", "grating"],
            };
            CadWeldment.Build(grating, stock);
            session.Document.Entities.Add(grating);
        }
    }

    private static void AddSaddles(CadSession session)
    {
        foreach (var (name, z) in new[] { ("saddle-aft", -4.2f), ("saddle-mid", 0f), ("saddle-forward", 4.2f) })
        {
            session.Add(Body.Box(2.4f, 0.28f, 0.18f, name, [0.28f, 0.30f, 0.32f])
                .Move(0f, 0.09f, z), name);
            session.Material(name, "steel");
            session.Tag(name, "support");
            session.Add(Body.Box(2.6f, 0.40f, 0.06f, name + "-foot", [0.22f, 0.23f, 0.24f])
                .Move(0f, 0.03f, z), name + "-foot");
            session.Tag(name + "-foot", "support");
        }
    }

    private static void AddPlant(CadSession session)
    {
        session.Add(Body.Box(0.42f, 0.55f, 0.38f, "vacuum-pump", [0.18f, 0.42f, 0.55f])
            .Move(-2.35f, 0.25f, -5.4f), "vacuum-pump");
        session.Tag("vacuum-pump", "plant");
        session.Add(Body.Cylinder(0.25f, 0.20f, "vacuum-pump-chamber", [0.16f, 0.38f, 0.50f])
            .Move(-2.35f, 0.62f, -5.4f), "vacuum-pump-chamber");
        session.Material("vacuum-pump-chamber", "steel");
        session.Tag("vacuum-pump-chamber", "plant");
        session.Add(Body.Tube(0.080f, 0.064f, 1.1f, "vacuum-line", [0.20f, 0.45f, 0.58f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(-1.55f, 0.55f, -5.4f), "vacuum-line");
        session.Tag("vacuum-line", "plant");
        session.Add(Body.Cylinder(0.70f, 1.30f, "charge-bottle", [0.55f, 0.22f, 0.18f])
            .Move(2.35f, 0.70f, -5.4f), "charge-bottle");
        session.Material("charge-bottle", "steel");
        session.Tag("charge-bottle", "plant");
        session.Add(Body.Tube(0.040f, 0.028f, 0.90f, "charge-line", [0.55f, 0.28f, 0.22f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(1.55f, 0.70f, -5.4f), "charge-line");
        session.Tag("charge-line", "plant");
        session.Add(Body.Tube(0.012f, 0.008f, 1.40f, "tap-aft", [0.75f, 0.62f, 0.22f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(-0.62f, RigSpec.SlamHoldY, -4.10f), "tap-aft");
        session.Tag("tap-aft", "instrument");
        session.Add(Body.Tube(0.012f, 0.008f, 1.10f, "tap-cabin", [0.75f, 0.62f, 0.22f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(0.62f, RigSpec.SlamHoldY, -1.60f), "tap-cabin");
        session.Tag("tap-cabin", "instrument");
        session.Add(Body.Cylinder(0.018f, 0.080f, "thermometer-aft", [0.82f, 0.78f, 0.42f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(-0.35f, RigSpec.AxisY + RigSpec.OuterRadius + 0.10f, -RigSpec.HalfLength + 0.55f), "thermometer-aft");
        session.Tag("thermometer-aft", "instrument");
        session.Add(Body.Cylinder(0.018f, 0.080f, "thermometer-cabin", [0.82f, 0.78f, 0.42f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(0.35f, RigSpec.AxisY + RigSpec.OuterRadius + 0.10f, -1.40f), "thermometer-cabin");
        session.Tag("thermometer-cabin", "instrument");
        session.Add(Body.Cylinder(0.50f, 1.10f, "cabin-supply", [0.22f, 0.42f, 0.38f])
            .Move(2.35f, 0.60f, 5.4f), "cabin-supply");
        session.Material("cabin-supply", "steel");
        session.Tag("cabin-supply", "plant");
        session.Add(Body.Tube(0.024f, 0.016f, 0.80f, "cabin-regulator", [0.22f, 0.48f, 0.42f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(1.55f, 0.60f, 5.4f), "cabin-regulator");
        session.Tag("cabin-regulator", "plant");
        session.Add(Body.Cylinder(0.16f, 0.04f, "gauge-vacuum", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(-0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, -RigSpec.HalfLength + 0.35f), "gauge-vacuum");
        session.Tag("gauge-vacuum", "instrument");
        session.Add(Body.Cylinder(0.16f, 0.04f, "gauge-pressure", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, -RigSpec.HalfLength + 0.35f), "gauge-pressure");
        session.Tag("gauge-pressure", "instrument");
        session.Add(Body.Cylinder(0.16f, 0.04f, "gauge-cabin", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, -1.40f), "gauge-cabin");
        session.Tag("gauge-cabin", "instrument");
        session.Add(Body.Cylinder(0.16f, 0.04f, "gauge-bottle", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(2.35f, 1.45f, -5.4f), "gauge-bottle");
        session.Tag("gauge-bottle", "instrument");
    }
}
