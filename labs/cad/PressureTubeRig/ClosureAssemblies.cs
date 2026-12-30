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
        var leafBackZ = RigSpec.SlamLeafZ - RigSpec.SlamLeafT * 0.5f;
        AddRectGasket(session, "slam-gasket", RigSpec.SlamClearW, RigSpec.SlamClearH, y, leafBackZ - RigSpec.SlamGasketThickM * 0.5f + RigSpec.GasketSqueezeM, "slam-shut", 0f, RigSpec.SlamGasketBandM);
        RigMeshes.Add(session, "slam-leaf",
            RigMeshes.CellularLeaf(new Vector3(0f, y, RigSpec.SlamLeafZ), RigSpec.SlamClearW + 0.08f, RigSpec.SlamClearH + 0.08f,
                RigSpec.SlamLeafT, RigSpec.SlamSkinT, RigSpec.SlamCornerR, 6),
            [0.42f, 0.56f, 0.61f], "steel", "slam-shut", "leaf");
        SlamHinge.Add(session);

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
            var dogZ = RigSpec.SlamLeafZ + RigSpec.SlamLeafT * 0.5f + 0.020f;
            session.Add(Body.Box(0.10f, 0.08f, 0.04f, name, [0.30f, 0.32f, 0.34f])
                .Move(dx, y + dy, dogZ), name);
            session.Material(name, "steel");
            session.Tag(name, "slam-shut", "dog");
            var pin = name + "-pin";
            session.Add(Body.Cylinder(RigSpec.SlamDogPinD, 0.070f, pin, [0.62f, 0.64f, 0.66f])
                .Rotate(Vector3.UnitX, 90f)
                .Move(dx, y + dy, dogZ), pin);
            session.Material(pin, "steel");
            session.Tag(pin, "slam-shut", "dog");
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
        AddEmergencySpring(session);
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

    public static void AddEmergencySpring(CadSession session)
    {
        var beads = RigSpec.SlamEmergencySpringCoils * RigSpec.SlamEmergencySpringBeadsPerCoil;
        var meanR = RigSpec.SlamEmergencySpringMeanD * 0.5f;
        var x0 = AccelImport.Placement.SpringSeatX;
        for (var i = 0; i < beads; i++)
        {
            var angle = i * MathF.PI * 2f / RigSpec.SlamEmergencySpringBeadsPerCoil;
            var name = "slam-emergency-spring-" + i.ToString("00");
            session.Add(Body.Sphere(RigSpec.SlamEmergencySpringWire, name, [0.78f, 0.62f, 0.18f])
                .Move(
                    x0 - i * RigSpec.SlamEmergencySpringPitch / RigSpec.SlamEmergencySpringBeadsPerCoil,
                    AccelImport.Placement.AxisY + meanR * MathF.Cos(angle),
                    AccelImport.Placement.AxisZ + meanR * MathF.Sin(angle)), name);
            session.Material(name, "steel");
            session.Tag(name, "slam-shut", "spring", "accelerator");
        }

        session.Add(Body.Cylinder(RigSpec.SlamEmergencyCapsuleD, 0.012f, "slam-emergency-capsule", [0.62f, 0.48f, 0.22f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(AccelImport.Placement.CapsuleSeatX, AccelImport.Placement.AxisY, AccelImport.Placement.AxisZ), "slam-emergency-capsule");
        session.Material("slam-emergency-capsule", "bronze");
        session.Tag("slam-emergency-capsule", "slam-shut", "trip", "accelerator");
        session.Add(Body.Cylinder(0.028f, RigSpec.SlamEmergencyStrokeM, "slam-emergency-plunger", [0.55f, 0.56f, 0.58f])
            .Rotate(Vector3.UnitZ, 90f)
            .Move(AccelImport.Placement.SpringSeatX - RigSpec.SlamEmergencyStrokeM * 0.5f, AccelImport.Placement.AxisY, AccelImport.Placement.AxisZ), "slam-emergency-plunger");
        session.Material("slam-emergency-plunger", "steel");
        session.Tag("slam-emergency-plunger", "slam-shut", "accelerator");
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
        var x = RigSpec.SlidingOriginX;
        var y = RigSpec.WalkwayTop + RigSpec.SlidingClearH * 0.5f;
        AddBulkhead(session, "bulkhead-sliding", z, RigSpec.SlidingClearW, RigSpec.SlidingClearH, y, x);
        session.Add(Body.Box(RigSpec.SlidingClearW * 2f + 0.10f, 0.10f, 0.07f, "slide-guide", [0.32f, 0.34f, 0.36f])
            .Move(x, y + RigSpec.SlidingClearH * 0.5f + 0.035f, RigSpec.SlidingLeafZ), "slide-guide");
        session.Material("slide-guide", "steel");
        session.Tag("slide-guide", "double-sliding", "guide");
        session.Add(Body.Box(RigSpec.SlidingClearW * 2f + 0.10f, 0.10f, 0.07f, "slide-guide-bottom", [0.32f, 0.34f, 0.36f])
            .Move(x, y - RigSpec.SlidingClearH * 0.5f - 0.035f, RigSpec.SlidingLeafZ), "slide-guide-bottom");
        session.Material("slide-guide-bottom", "steel");
        session.Tag("slide-guide-bottom", "double-sliding", "guide");
        AddRectGasket(session, "slide-gasket", RigSpec.SlidingClearW, RigSpec.SlidingClearH, y, RigSpec.SlidingGasketZ, "double-sliding", x);
        session.Add(Body.Box(0.024f, 0.012f, RigSpec.SlidingClearH + 0.04f, "slide-gasket-meeting", [0.18f, 0.18f, 0.16f])
            .Move(x, y, RigSpec.SlidingGasketZ), "slide-gasket-meeting");
        session.Material("slide-gasket-meeting", "elastomer");
        session.Tag("slide-gasket-meeting", "double-sliding", "gasket");
        foreach (var side in new[] { -1, 1 })
        {
            var leaf = side < 0 ? "slide-leaf-port" : "slide-leaf-starboard";
            RigMeshes.Add(session, leaf,
                RigMeshes.SteppedLeaf(new Vector3(x + side * RigSpec.SlidingClearW * 0.25f, y, RigSpec.SlidingLeafZ),
                    RigSpec.SlidingClearW * 0.5f + 0.02f, RigSpec.SlidingClearH + 0.02f, RigSpec.SlidingLeafT, side),
                [0.40f, 0.54f, 0.60f], "steel", "double-sliding", "leaf");
            var seat = side < 0 ? "slide-seat-port" : "slide-seat-starboard";
            session.Add(Body.Box(0.05f, 0.06f, RigSpec.SlidingClearH, seat, [0.20f, 0.20f, 0.18f])
                .Move(x + side * (RigSpec.SlidingClearW * 0.5f + 0.025f), y, RigSpec.SlidingLeafZ - 0.06f), seat);
            session.Material(seat, "elastomer");
            session.Tag(seat, "double-sliding", "gasket");
            var steel = side < 0 ? "slide-seat-steel-port" : "slide-seat-steel-starboard";
            session.Add(Body.Box(0.06f, 0.08f, RigSpec.SlidingClearH + 0.04f, steel, [0.38f, 0.40f, 0.42f])
                .Move(x + side * (RigSpec.SlidingClearW * 0.5f + 0.030f), y, RigSpec.SlidingLeafZ - RigSpec.SlidingLeafT * 0.5f - 0.040f), steel);
            session.Material(steel, "steel");
            session.Tag(steel, "double-sliding", "seat");
            var keeper = side < 0 ? "slide-keeper-steel-port" : "slide-keeper-steel-starboard";
            session.Add(Body.Box(0.06f, 0.08f, RigSpec.SlidingClearH + 0.04f, keeper, [0.38f, 0.40f, 0.42f])
                .Move(x + side * (RigSpec.SlidingClearW * 0.5f + 0.030f), y, RigSpec.SlidingLeafZ + RigSpec.SlidingLeafT * 0.5f + 0.040f), keeper);
            session.Material(keeper, "steel");
            session.Tag(keeper, "double-sliding", "seat");
            foreach (var (dog, dy) in new[]
                     {
                         (side < 0 ? "slide-dog-port" : "slide-dog-starboard", RigSpec.SlidingClearH * 0.5f + 0.035f),
                         (side < 0 ? "slide-dog-port-lower" : "slide-dog-starboard-lower", -(RigSpec.SlidingClearH * 0.5f + 0.035f)),
                     })
            {
                session.Add(Body.Box(0.10f, 0.04f, 0.10f, dog, [0.30f, 0.32f, 0.34f])
                    .Move(x + side * (RigSpec.SlidingClearW * 0.5f + 0.02f), y + MathF.Sign(dy) * (RigSpec.SlidingClearH * 0.5f + 0.010f), RigSpec.SlidingLeafZ + RigSpec.SlidingLeafT * 0.5f + 0.020f), dog);
                session.Material(dog, "steel");
                session.Tag(dog, "double-sliding", "dog");
            }

            var motor = side < 0 ? "slide-motor-port" : "slide-motor-starboard";
            session.Add(Body.Cylinder(0.080f, 0.090f, motor, [0.28f, 0.30f, 0.34f])
                .Rotate(Vector3.UnitX, 90f)
                .Move(x + side * (RigSpec.SlidingClearW + 0.12f), y + RigSpec.SlidingClearH * 0.5f + 0.12f, RigSpec.SlidingLeafZ), motor);
            session.Material(motor, "steel");
            session.Tag(motor, "double-sliding", "drive");
            var pinion = side < 0 ? "slide-pinion-port" : "slide-pinion-starboard";
            session.Add(Body.Cylinder(0.040f, 0.030f, pinion, [0.55f, 0.56f, 0.58f])
                .Rotate(Vector3.UnitX, 90f)
                .Move(x + side * (RigSpec.SlidingClearW * 0.5f + 0.08f), y + RigSpec.SlidingClearH * 0.5f + 0.055f, RigSpec.SlidingLeafZ), pinion);
            session.Material(pinion, "steel");
            session.Tag(pinion, "double-sliding", "drive");
        }

        session.Add(Body.Box(RigSpec.SlidingClearW * 2f + 0.16f, 0.024f, 0.018f, "slide-rack", [0.50f, 0.51f, 0.53f])
            .Move(x, y + RigSpec.SlidingClearH * 0.5f + 0.055f, RigSpec.SlidingLeafZ + 0.028f), "slide-rack");
        session.Material("slide-rack", "steel");
        session.Tag("slide-rack", "double-sliding", "drive");
    }

    public static void AddIrisSeals(CadSession session)
    {
        var solids = CadTourSolids.Remaining(session.Document);
        var leaves = IrisPlate.SortedLeaves(solids);
        if (leaves.Count < 2)
            return;

        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisModuleZ);
        var leafOuter = 0f;
        var z0 = float.PositiveInfinity;
        var z1 = float.NegativeInfinity;
        foreach (var leaf in leaves)
        {
            var box = SealProbe.Bounds(leaf);
            z0 = MathF.Min(z0, box.Min.Z);
            z1 = MathF.Max(z1, box.Max.Z);
            foreach (var vertex in leaf.Vertices)
            {
                var radius = MathF.Sqrt((vertex.X - center.X) * (vertex.X - center.X) + (vertex.Y - center.Y) * (vertex.Y - center.Y));
                leafOuter = MathF.Max(leafOuter, radius);
            }
        }

        var adapter = solids.FirstOrDefault(solid => solid.Name == "iris-adapter");
        var adapterInner = RigSpec.IrisHousingRadius - 0.018f;
        if (adapter is not null)
        {
            var minR = float.PositiveInfinity;
            foreach (var vertex in adapter.Vertices)
            {
                var radius = MathF.Sqrt((vertex.X - center.X) * (vertex.X - center.X) + (vertex.Y - center.Y) * (vertex.Y - center.Y));
                minR = MathF.Min(minR, radius);
            }

            adapterInner = minR;
        }

        var gasketZ0 = z0 - 0.002f;
        var gasketZ1 = z1 + 0.002f;
        RigMeshes.Add(session, "iris-housing-gasket",
            RigMeshes.Ring(adapterInner + 0.004f, MathF.Max(0.20f, leafOuter - 0.020f), gasketZ1 - gasketZ0,
                new Vector3(center.X, center.Y, 0.5f * (gasketZ0 + gasketZ1)), RigSpec.ShellSlices),
            [0.12f, 0.12f, 0.11f], "elastomer", "iris", "gasket");

        for (var i = 0; i < leaves.Count; i++)
        {
            var a = leaves[i];
            var b = leaves[(i + 1) % leaves.Count];
            var gap = SealProbe.MeshGap(a, b);
            if (gap <= RigSpec.GasketSqueezeM)
                continue;

            var aa = MathF.Atan2(Centroid(a).Y - center.Y, Centroid(a).X - center.X);
            var ba = MathF.Atan2(Centroid(b).Y - center.Y, Centroid(b).X - center.X);
            var mid = MathF.Atan2(MathF.Sin(aa) + MathF.Sin(ba), MathF.Cos(aa) + MathF.Cos(ba));
            var aBox = SealProbe.Bounds(a);
            var bBox = SealProbe.Bounds(b);
            var name = "iris-petal-gasket-" + i.ToString("00");
            RigMeshes.Add(session, name,
                RigMeshes.RadialGasket(center, mid, 0.020f, leafOuter + 0.008f, 0.024f,
                    MathF.Min(aBox.Min.Z, bBox.Min.Z) - 0.001f, MathF.Max(aBox.Max.Z, bBox.Max.Z) + 0.001f),
                [0.12f, 0.12f, 0.11f], "elastomer", "iris", "gasket");
        }
    }

    private static Vector3 Centroid(CadTourSolid solid) =>
        solid.Vertices.Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex) / solid.Vertices.Length;

    public static void AddIrisBulkhead(CadSession session)
    {
        var z = RigSpec.IrisStationZ;
        var x = RigSpec.IrisOriginX;
        RigMeshes.Add(session, "bulkhead-iris",
            RigMeshes.Disk(RigSpec.InnerRadius + 0.01f, RigSpec.BulkheadT, new Vector3(x, RigSpec.AxisY, z), RigSpec.ShellSlices),
            [0.48f, 0.50f, 0.46f], "steel", "iris", "bulkhead", "pressure-boundary");
        var bore = Body.Cylinder((RigSpec.IrisHousingRadius + 0.01f) * 2f, RigSpec.BulkheadT + 0.02f, "bulkhead-iris-bore")
            .Rotate(Vector3.UnitX, 90f)
            .Move(x, RigSpec.AxisY, z);
        session.Replace("bulkhead-iris", session.Solid("bulkhead-iris") - bore);
        session.Material("bulkhead-iris", "steel");
        session.Tag("bulkhead-iris", "iris", "bulkhead", "pressure-boundary");
        session.Color("bulkhead-iris", 0.48f, 0.50f, 0.46f);
        RigMeshes.Add(session, "iris-adapter",
            RigMeshes.Ring(RigSpec.IrisHousingRadius + 0.012f, RigSpec.IrisHousingRadius - 0.018f, RigSpec.IrisDepth + 0.04f,
                new Vector3(x, RigSpec.AxisY, z), RigSpec.ShellSlices),
            [0.36f, 0.38f, 0.40f], "steel", "iris", "adapter");
    }

    private static void AddBulkhead(CadSession session, string name, float z, float clearW, float clearH, float openingY, float originX = 0f)
    {
        RigMeshes.Add(session, name,
            RigMeshes.Disk(RigSpec.InnerRadius + 0.008f, RigSpec.BulkheadT, new Vector3(originX, RigSpec.AxisY, z), RigSpec.ShellSlices),
            [0.50f, 0.52f, 0.48f], "steel", "bulkhead", "pressure-boundary");
        var cutter = Body.Box(clearW, RigSpec.BulkheadT + 0.02f, clearH, name + "-opening")
            .Move(originX, openingY, z);
        session.Replace(name, session.Solid(name) - cutter);
        session.Material(name, "steel");
        session.Tag(name, "bulkhead", "pressure-boundary");
        session.Color(name, 0.50f, 0.52f, 0.48f);
    }

    private static void AddRectGasket(CadSession session, string prefix, float clearW, float clearH, float y, float z, string tag, float originX, float band = 0.040f)
    {
        const float thick = 0.012f;
        void Bar(string name, float w, float h, float x, float yy)
        {
            session.Add(Body.Box(w, thick, h, name, [0.18f, 0.18f, 0.16f]).Move(originX + x, yy, z), name);
            session.Material(name, "elastomer");
            session.Tag(name, tag, "gasket");
        }

        Bar(prefix + "-top", clearW + 2f * band, band, 0f, y + clearH * 0.5f + band * 0.5f);
        Bar(prefix + "-bottom", clearW + 2f * band, band, 0f, y - clearH * 0.5f - band * 0.5f);
        Bar(prefix + "-port", band, clearH, -(clearW * 0.5f + band * 0.5f), y);
        Bar(prefix + "-starboard", band, clearH, clearW * 0.5f + band * 0.5f, y);
    }
}
