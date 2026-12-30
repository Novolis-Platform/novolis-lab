using System.Numerics;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace PressureTubeRig;

internal static class ClosureAssemblies
{
    public static void AddSlamShut(CadSession session)
    {
        var z = RigSpec.SlamStationZ;
        var y = RigSpec.WalkwayTop + RigSpec.SlamClearH * 0.5f;
        AddBulkhead(session, "bulkhead-slam", z, RigSpec.SlamClearW, RigSpec.SlamClearH, y);
        AddRectGasket(session, "slam-gasket", RigSpec.SlamClearW, RigSpec.SlamClearH, y, z + 0.028f, "slam-shut");
        RigMeshes.Add(session, "slam-leaf",
            RigMeshes.RoundedLeaf(new Vector3(0f, y, z + 0.055f), RigSpec.SlamClearW + 0.08f, RigSpec.SlamClearH + 0.08f,
                RigSpec.SlamLeafT, RigSpec.SlamCornerR, 6),
            [0.42f, 0.56f, 0.61f], "steel", "slam-shut", "leaf");
        session.Add(Body.Cylinder(0.040f, RigSpec.SlamClearH + 0.06f, "slam-hinge", [0.25f, 0.26f, 0.28f])
            .Move(RigSpec.SlamHingeX, y, RigSpec.SlamLeafZ), "slam-hinge");
        session.Tag("slam-hinge", "slam-shut", "hinge");
        session.Add(Body.Cylinder(0.070f, 0.22f, "slam-hinge-spring", [0.55f, 0.55f, 0.20f])
            .Move(RigSpec.SlamHingeX, y + 0.72f, RigSpec.SlamLeafZ), "slam-hinge-spring");
        session.Tag("slam-hinge-spring", "slam-shut", "spring");
        session.Add(Body.Box(0.08f, 0.04f, 0.10f, "slam-spring-arm", [0.50f, 0.50f, 0.18f])
            .Move(RigSpec.SlamHingeX + 0.06f, y + 0.72f, RigSpec.SlamLeafZ + 0.04f), "slam-spring-arm");
        session.Tag("slam-spring-arm", "slam-shut", "spring");

        var keeperX = RigSpec.SlamClearW * 0.5f + 0.02f;
        session.Add(Body.Box(0.04f, 0.08f, 0.06f, "slam-keeper", [0.62f, 0.64f, 0.66f])
            .Move(keeperX, RigSpec.SlamHoldY, RigSpec.SlamLeafZ + 0.04f), "slam-keeper");
        session.Material("slam-keeper", "steel");
        session.Tag("slam-keeper", "slam-shut", "hold-open");

        foreach (var (name, dx, dy) in new[]
                 {
                     ("slam-dog-tl", -0.42f, 0.78f), ("slam-dog-tr", 0.42f, 0.78f),
                     ("slam-dog-bl", -0.42f, -0.78f), ("slam-dog-br", 0.42f, -0.78f),
                 })
        {
            session.Add(Body.Box(0.10f, 0.08f, 0.04f, name, [0.30f, 0.32f, 0.34f])
                .Move(dx, y + dy, z + 0.09f), name);
            session.Tag(name, "slam-shut", "dog");
        }
    }

    public static void AddHoldStop(CadSession session)
    {
        var parked = ParkedKeeper();
        var stopX = AccelImport.MountBackX - RigSpec.SlamHoldStopT * 0.5f;
        var stopZ = (RigSpec.SlamTripZ + parked.Z) * 0.5f;
        var bracketZ0 = RigSpec.SlamStationZ + RigSpec.BulkheadT * 0.5f;
        var bracketLen = stopZ - bracketZ0;
        session.Add(Body.Box(0.028f, 0.040f, bracketLen, "slam-hold-bracket", [0.46f, 0.48f, 0.50f])
            .Move(stopX, RigSpec.SlamHoldY, (bracketZ0 + stopZ) * 0.5f), "slam-hold-bracket");
        session.Material("slam-hold-bracket", "steel");
        session.Tag("slam-hold-bracket", "slam-shut", "hold-open");
        session.Add(Body.Box(RigSpec.SlamHoldStopT, RigSpec.SlamHoldStopH, RigSpec.SlamHoldStopD, "slam-hold-stop", [0.46f, 0.48f, 0.50f])
            .Move(stopX, RigSpec.SlamHoldY, stopZ), "slam-hold-stop");
        session.Material("slam-hold-stop", "steel");
        session.Tag("slam-hold-stop", "slam-shut", "hold-open");
        var leafFaceX = RigSpec.SlamHingeX - RigSpec.SlamLeafT * 0.5f;
        var padT = MathF.Max(0.020f, leafFaceX - AccelImport.MountBackX - 0.004f);
        session.Add(Body.Box(padT, 0.050f, 0.070f, "slam-magnet-pad", [0.46f, 0.48f, 0.50f])
            .Move(AccelImport.MountBackX + padT * 0.5f, parked.Y, parked.Z), "slam-magnet-pad");
        session.Material("slam-magnet-pad", "steel");
        session.Tag("slam-magnet-pad", "slam-shut", "hold-open");
        session.Add(Body.Box(0.012f, 0.050f, 0.050f, "slam-magnet", [0.18f, 0.18f, 0.20f])
            .Move(leafFaceX - 0.008f, parked.Y, parked.Z), "slam-magnet");
        session.Tag("slam-magnet", "slam-shut", "hold-open");
    }

    public static Vector3 ParkedKeeper()
    {
        var hinge = new Vector3(RigSpec.SlamHingeX, RigSpec.SlamHoldY, RigSpec.SlamLeafZ);
        var closed = new Vector3(RigSpec.SlamClearW * 0.5f + 0.02f, RigSpec.SlamHoldY, RigSpec.SlamLeafZ + 0.04f);
        return CadRotateY(closed, hinge, RigSpec.SlamOpenYaw);
    }

    private static Vector3 CadRotateY(Vector3 point, Vector3 hinge, float yaw)
    {
        var local = point - hinge;
        var c = MathF.Cos(yaw);
        var s = MathF.Sin(yaw);
        return hinge + new Vector3(local.X * c + local.Z * s, local.Y, -local.X * s + local.Z * c);
    }

    public static void AddDoubleSliding(CadSession session)
    {
        var z = RigSpec.SlidingStationZ;
        var y = RigSpec.WalkwayTop + RigSpec.SlidingClearH * 0.5f;
        AddBulkhead(session, "bulkhead-sliding", z, RigSpec.SlidingClearW, RigSpec.SlidingClearH, y);
        session.Add(Body.Box(RigSpec.SlidingClearW * 2f + 0.10f, 0.10f, 0.07f, "slide-guide", [0.32f, 0.34f, 0.36f])
            .Move(0f, y + RigSpec.SlidingClearH * 0.5f + 0.08f, z + 0.22f), "slide-guide");
        session.Tag("slide-guide", "double-sliding");
        foreach (var side in new[] { -1, 1 })
        {
            var leaf = side < 0 ? "slide-leaf-port" : "slide-leaf-starboard";
            RigMeshes.Add(session, leaf,
                RigMeshes.SteppedLeaf(new Vector3(side * RigSpec.SlidingClearW * 0.25f, y, z + 0.22f),
                    RigSpec.SlidingClearW * 0.5f + 0.02f, RigSpec.SlidingClearH + 0.02f, RigSpec.SlidingLeafT, side),
                [0.40f, 0.54f, 0.60f], "steel", "double-sliding", "leaf");
            var seat = side < 0 ? "slide-seat-port" : "slide-seat-starboard";
            session.Add(Body.Box(0.05f, 0.06f, RigSpec.SlidingClearH, seat, [0.20f, 0.20f, 0.18f])
                .Move(side * (RigSpec.SlidingClearW * 0.5f + 0.025f), y, z + 0.16f), seat);
            session.Material(seat, "elastomer");
            session.Tag(seat, "double-sliding", "gasket");
            var dog = side < 0 ? "slide-dog-port" : "slide-dog-starboard";
            session.Add(Body.Box(0.10f, 0.10f, 0.04f, dog, [0.30f, 0.32f, 0.34f])
                .Move(side * (RigSpec.SlidingClearW * 0.5f + 0.05f), y + RigSpec.SlidingClearH * 0.5f + 0.035f, z + 0.26f), dog);
            session.Tag(dog, "double-sliding", "dog");
        }
    }

    public static void AddIrisBulkhead(CadSession session)
    {
        var z = RigSpec.IrisStationZ;
        RigMeshes.Add(session, "bulkhead-iris",
            RigMeshes.Disk(RigSpec.InnerRadius + 0.01f, RigSpec.BulkheadT, new Vector3(0f, RigSpec.AxisY, z), RigSpec.ShellSlices),
            [0.48f, 0.50f, 0.46f], "steel", "iris", "bulkhead", "pressure-boundary");
        var bore = Body.Cylinder((RigSpec.IrisHousingRadius + 0.01f) * 2f, RigSpec.BulkheadT + 0.02f, "bulkhead-iris-bore")
            .Rotate(Vector3.UnitX, 90f)
            .Move(0f, RigSpec.AxisY, z);
        session.Replace("bulkhead-iris", session.Solid("bulkhead-iris") - bore);
        session.Material("bulkhead-iris", "steel");
        session.Tag("bulkhead-iris", "iris", "bulkhead", "pressure-boundary");
        session.Color("bulkhead-iris", 0.48f, 0.50f, 0.46f);
        RigMeshes.Add(session, "iris-adapter",
            RigMeshes.Ring(RigSpec.IrisHousingRadius + 0.012f, RigSpec.IrisHousingRadius - 0.018f, RigSpec.IrisDepth + 0.04f,
                new Vector3(0f, RigSpec.AxisY, z), RigSpec.ShellSlices),
            [0.36f, 0.38f, 0.40f], "steel", "iris", "adapter");
    }

    private static void AddBulkhead(CadSession session, string name, float z, float clearW, float clearH, float openingY)
    {
        RigMeshes.Add(session, name,
            RigMeshes.Disk(RigSpec.InnerRadius + 0.008f, RigSpec.BulkheadT, new Vector3(0f, RigSpec.AxisY, z), RigSpec.ShellSlices),
            [0.50f, 0.52f, 0.48f], "steel", "bulkhead", "pressure-boundary");
        var cutter = Body.Box(clearW, RigSpec.BulkheadT + 0.02f, clearH, name + "-opening")
            .Move(0f, openingY, z);
        session.Replace(name, session.Solid(name) - cutter);
        session.Material(name, "steel");
        session.Tag(name, "bulkhead", "pressure-boundary");
        session.Color(name, 0.50f, 0.52f, 0.48f);
    }

    private static void AddRectGasket(CadSession session, string prefix, float clearW, float clearH, float y, float z, string tag)
    {
        const float band = 0.040f;
        const float thick = 0.012f;
        void Bar(string name, float w, float h, float x, float yy)
        {
            session.Add(Body.Box(w, thick, h, name, [0.18f, 0.18f, 0.16f]).Move(x, yy, z), name);
            session.Material(name, "elastomer");
            session.Tag(name, tag, "gasket");
        }

        Bar(prefix + "-top", clearW + 2f * band, band, 0f, y + clearH * 0.5f + band * 0.5f);
        Bar(prefix + "-bottom", clearW + 2f * band, band, 0f, y - clearH * 0.5f - band * 0.5f);
        Bar(prefix + "-port", band, clearH, -(clearW * 0.5f + band * 0.5f), y);
        Bar(prefix + "-starboard", band, clearH, clearW * 0.5f + band * 0.5f, y);
    }
}
