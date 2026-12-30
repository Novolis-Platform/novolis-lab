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
        var stock = CadWeldment.Grating(
            "steel",
            [0f, y, 0f],
            2,
            RigSpec.WalkwayLength,
            RigSpec.WalkwayWidth,
            RigSpec.GratingDepth,
            RigSpec.GratingWeb,
            RigSpec.GratingBar,
            0.018f,
            RigSpec.GratingPitch);
        var grating = new CadEntity
        {
            Name = "walkway-grating",
            Kind = "mesh",
            Material = "steel",
            Color = [0.35f, 0.37f, 0.34f],
            LayerId = CadVec.EnsureDefaultLayer(session.Document),
            Tags = ["walkway", "grating"],
        };
        CadWeldment.Build(grating, stock);
        session.Document.Entities.Add(grating);

        foreach (var side in new[] { -1f, 1f })
        {
            var rail = Body.Box(0.030f, RigSpec.WalkwayLength, 0.030f, "handrail-" + side, [0.75f, 0.62f, 0.18f])
                .Move(side * (RigSpec.WalkwayWidth * 0.5f + 0.02f), RigSpec.WalkwayTop + 0.95f, 0f);
            session.Add(rail, "handrail-" + (side < 0 ? "port" : "starboard"));
            session.Material("handrail-" + (side < 0 ? "port" : "starboard"), "steel");
            session.Tag("handrail-" + (side < 0 ? "port" : "starboard"), "walkway");
            for (var i = 0; i < 8; i++)
            {
                var z = -4.2f + i * 1.2f;
                var postName = $"stanchion-{(side < 0 ? "p" : "s")}-{i}";
                session.Add(Body.Box(0.024f, 0.024f, 0.95f, postName, [0.70f, 0.58f, 0.16f])
                    .Move(side * (RigSpec.WalkwayWidth * 0.5f + 0.02f), RigSpec.WalkwayTop + 0.475f, z), postName);
                session.Tag(postName, "walkway");
            }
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
        session.Add(Body.Cylinder(0.08f, 1.1f, "vacuum-line", [0.20f, 0.45f, 0.58f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(-1.55f, 0.55f, -5.4f), "vacuum-line");
        session.Tag("vacuum-line", "plant");
        session.Add(Body.Box(0.36f, 0.36f, 0.48f, "overpressure-receiver", [0.55f, 0.22f, 0.18f])
            .Move(2.35f, 0.30f, -5.4f), "overpressure-receiver");
        session.Tag("overpressure-receiver", "plant");
        session.Add(Body.Cylinder(0.16f, 0.04f, "gauge-vacuum", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(-0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, -RigSpec.HalfLength + 0.35f), "gauge-vacuum");
        session.Tag("gauge-vacuum", "instrument");
        session.Add(Body.Cylinder(0.16f, 0.04f, "gauge-pressure", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, -RigSpec.HalfLength + 0.35f), "gauge-pressure");
        session.Tag("gauge-pressure", "instrument");
    }
}
