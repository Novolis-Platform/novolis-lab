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
        AddTube(session, "hinged", RigSpec.HingedOriginX, slamStation: true);
        AddTube(session, "sliding", RigSpec.SlidingOriginX, slamStation: false);
        AddTube(session, "iris", RigSpec.IrisOriginX, slamStation: false);
        ClosureAssemblies.AddSlamShut(session);
        ClosureAssemblies.AddDoubleSliding(session);
        ClosureAssemblies.AddIrisBulkhead(session);
        return session;
    }

    private static void AddTube(CadSession session, string id, float originX, bool slamStation)
    {
        AddShell(session, id, originX);
        AddCaps(session, id, originX);
        AddFrames(session, id, originX);
        AddWalkway(session, id, originX);
        AddSaddles(session, id, originX);
        AddPlant(session, id, originX, slamStation);
    }

    private static void AddShell(CadSession session, string id, float originX)
    {
        RigMeshes.Add(session, id + "-shell-port", RigMeshes.HalfShell(false, RigSpec.ShellSlices, originX),
            [0.55f, 0.58f, 0.62f], "steel", "shell", "shell-port", "pressure-boundary", id);
        RigMeshes.Add(session, id + "-shell-starboard", RigMeshes.HalfShell(true, RigSpec.ShellSlices, originX),
            [0.50f, 0.54f, 0.58f], "steel", "shell", "shell-starboard", "pressure-boundary", id);
    }

    private static void AddCaps(CadSession session, string id, float originX)
    {
        foreach (var (end, z, sign) in new[] { ("aft", -RigSpec.HalfLength - RigSpec.CapThickness * 0.5f, -1f), ("forward", RigSpec.HalfLength + RigSpec.CapThickness * 0.5f, 1f) })
        {
            var name = id + "-cap-" + end;
            var center = new Vector3(originX, RigSpec.AxisY, z);
            RigMeshes.Add(session, name, RigMeshes.Disk(RigSpec.OuterRadius + 0.04f, RigSpec.CapThickness, center, RigSpec.ShellSlices),
                [0.42f, 0.45f, 0.48f], "steel", "cap", "pressure-boundary", id);
            RigMeshes.Add(session, name + "-flange",
                RigMeshes.Ring(RigSpec.FlangeOuter * 0.5f, RigSpec.OuterRadius - 0.01f, RigSpec.FlangeThickness,
                    new Vector3(originX, RigSpec.AxisY, sign * RigSpec.HalfLength), RigSpec.ShellSlices),
                [0.38f, 0.40f, 0.43f], "steel", "flange", id);
            for (var i = 0; i < RigSpec.CapBolts; i++)
            {
                var a = i / (float)RigSpec.CapBolts * MathF.PI * 2f;
                var boltName = name + "-bolt-" + i;
                var bolt = Body.Cylinder(RigSpec.BoltDiameter, RigSpec.CapThickness + RigSpec.FlangeThickness + 0.02f, boltName, [0.22f, 0.23f, 0.24f])
                    .Rotate(Vector3.UnitX, 90f)
                    .Move(originX + RigSpec.BoltCircle * 0.5f * MathF.Cos(a), RigSpec.AxisY + RigSpec.BoltCircle * 0.5f * MathF.Sin(a), z);
                session.Add(bolt, boltName);
                session.Material(boltName, "steel");
                session.Tag(boltName, "fastener", id);
            }
        }
    }

    private static void AddFrames(CadSession session, string id, float originX)
    {
        var z = -RigSpec.HalfLength + RigSpec.FramePitch;
        var n = 0;
        while (z < RigSpec.HalfLength - 0.4f)
        {
            if (MathF.Abs(z) > 0.25f)
            {
                var name = id + "-frame-" + n;
                RigMeshes.Add(session, name,
                    RigMeshes.Ring(RigSpec.InnerRadius + 0.002f, RigSpec.InnerRadius - RigSpec.FrameWeb, 0.012f,
                        new Vector3(originX, RigSpec.AxisY, z), RigSpec.ShellSlices),
                    [0.62f, 0.48f, 0.28f], "steel", "frame", id);
                n++;
            }

            z += RigSpec.FramePitch;
        }
    }

    private static void AddWalkway(CadSession session, string id, float originX)
    {
        var y = RigSpec.WalkwayTop - RigSpec.GratingDepth * 0.5f;
        foreach (var (suffix, z0, z1) in new[] { ("aft", -3.20f, -0.08f), ("forward", 0.08f, 3.20f) })
        {
            var name = id + "-walkway-" + suffix;
            var stock = CadWeldment.Grating(
                "steel",
                [originX, y, (z0 + z1) * 0.5f],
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
                Tags = ["walkway", "grating", id],
            };
            CadWeldment.Build(grating, stock);
            session.Document.Entities.Add(grating);
        }
    }

    private static void AddSaddles(CadSession session, string id, float originX)
    {
        foreach (var (suffix, z) in new[] { ("aft", -2.2f), ("forward", 2.2f) })
        {
            var name = id + "-saddle-" + suffix;
            session.Add(Body.Box(2.4f, 0.28f, 0.18f, name, [0.28f, 0.30f, 0.32f])
                .Move(originX, 0.09f, z), name);
            session.Material(name, "steel");
            session.Tag(name, "support", id);
        }
    }

    private static void AddPlant(CadSession session, string id, float originX, bool slamStation)
    {
        session.Add(Body.Box(0.42f, 0.55f, 0.38f, id + "-vacuum-pump", [0.18f, 0.42f, 0.55f])
            .Move(originX - 2.35f, 0.25f, -2.55f), id + "-vacuum-pump");
        session.Tag(id + "-vacuum-pump", "plant", id);
        session.Add(Body.Cylinder(0.25f, 0.20f, id + "-vacuum-pump-chamber", [0.16f, 0.38f, 0.50f])
            .Move(originX - 2.35f, 0.62f, -2.55f), id + "-vacuum-pump-chamber");
        session.Material(id + "-vacuum-pump-chamber", "steel");
        session.Tag(id + "-vacuum-pump-chamber", "plant", id);
        session.Add(Body.Tube(0.080f, 0.064f, 1.1f, id + "-vacuum-line", [0.20f, 0.45f, 0.58f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(originX - 1.55f, 0.55f, -2.55f), id + "-vacuum-line");
        session.Tag(id + "-vacuum-line", "plant", id);
        session.Add(Body.Cylinder(0.70f, 1.30f, id + "-charge-bottle", [0.55f, 0.22f, 0.18f])
            .Move(originX + 2.35f, 0.70f, -2.55f), id + "-charge-bottle");
        session.Material(id + "-charge-bottle", "steel");
        session.Tag(id + "-charge-bottle", "plant", id);
        session.Add(Body.Tube(0.040f, 0.028f, 0.90f, id + "-charge-line", [0.55f, 0.28f, 0.22f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(originX + 1.55f, 0.70f, 2.20f), id + "-charge-line");
        session.Tag(id + "-charge-line", "plant", id);
        session.Add(Body.Tube(0.012f, 0.008f, 1.20f, id + "-tap-fault", [0.75f, 0.62f, 0.22f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX - 0.62f, RigSpec.SlamHoldY, -1.80f), id + "-tap-fault");
        session.Tag(id + "-tap-fault", "instrument", id);
        session.Add(Body.Tube(0.012f, 0.008f, 1.20f, id + "-tap-protected", [0.75f, 0.62f, 0.22f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX + 0.62f, RigSpec.SlamHoldY, 1.80f), id + "-tap-protected");
        session.Tag(id + "-tap-protected", "instrument", id);
        session.Add(Body.Cylinder(0.018f, 0.080f, id + "-thermometer-fault", [0.82f, 0.78f, 0.42f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX - 0.35f, RigSpec.AxisY + RigSpec.OuterRadius + 0.10f, -2.40f), id + "-thermometer-fault");
        session.Tag(id + "-thermometer-fault", "instrument", id);
        session.Add(Body.Cylinder(0.018f, 0.080f, id + "-thermometer-protected", [0.82f, 0.78f, 0.42f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX + 0.35f, RigSpec.AxisY + RigSpec.OuterRadius + 0.10f, 2.40f), id + "-thermometer-protected");
        session.Tag(id + "-thermometer-protected", "instrument", id);
        session.Add(Body.Cylinder(0.50f, 1.10f, id + "-cabin-supply", [0.22f, 0.42f, 0.38f])
            .Move(originX + 2.35f, 0.60f, 2.55f), id + "-cabin-supply");
        session.Material(id + "-cabin-supply", "steel");
        session.Tag(id + "-cabin-supply", "plant", id);
        session.Add(Body.Tube(0.024f, 0.016f, 0.80f, id + "-cabin-regulator", [0.22f, 0.48f, 0.42f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(originX + 1.55f, 0.60f, 2.55f), id + "-cabin-regulator");
        session.Tag(id + "-cabin-regulator", "plant", id);
        session.Add(Body.Cylinder(0.16f, 0.04f, id + "-gauge-fault", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX - 0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, -2.70f), id + "-gauge-fault");
        session.Tag(id + "-gauge-fault", "instrument", id);
        session.Add(Body.Cylinder(0.16f, 0.04f, id + "-gauge-protected", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX + 0.55f, RigSpec.AxisY + RigSpec.OuterRadius + 0.12f, 2.70f), id + "-gauge-protected");
        session.Tag(id + "-gauge-protected", "instrument", id);
        session.Add(Body.Cylinder(0.16f, 0.04f, id + "-gauge-bottle", [0.85f, 0.85f, 0.82f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(originX + 2.35f, 1.45f, -2.55f), id + "-gauge-bottle");
        session.Tag(id + "-gauge-bottle", "instrument", id);
        _ = slamStation;
    }
}
