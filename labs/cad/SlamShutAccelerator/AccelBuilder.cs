using System.Numerics;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace SlamShutAccelerator;

internal static class AccelBuilder
{
    public static CadSession Build()
    {
        var session = CadSession.Create("Slam-shut accelerator");
        AddBench(session);
        AddDoor(session);
        AddHousing(session);
        AddCapsule(session);
        AddPins(session);
        AddSear(session);
        AddSpring(session);
        AddPlunger(session);
        return session;
    }

    private static void AddBench(CadSession session)
    {
        Add(session, "bench",
            Body.Box(AccelSpec.BenchW, AccelSpec.BenchD, AccelSpec.BenchT, "bench", [0.28f, 0.29f, 0.31f])
                .Move(0f, AccelSpec.BenchT * 0.5f, 0.016f),
            "steel", "datum");
    }

    private static void AddDoor(CadSession session)
    {
        var frameW = AccelSpec.DoorW + 2f * AccelSpec.FrameBorder;
        var frameH = AccelSpec.DoorH + 2f * AccelSpec.FrameBorder;
        var frame = Body.Box(frameW, AccelSpec.FrameT, frameH, "door-frame", [0.40f, 0.42f, 0.44f])
            .Move(0f, AccelSpec.DoorY, 0f);
        var opening = Body.Box(AccelSpec.DoorW, AccelSpec.FrameT + 0.004f, AccelSpec.DoorH, "door-opening")
            .Move(0f, AccelSpec.DoorY, 0f);
        Add(session, "door-frame", frame - opening, "steel", "door", "frame");

        Add(session, "steel-door",
            Body.Box(AccelSpec.DoorW - 0.002f, AccelSpec.DoorT, AccelSpec.DoorH - 0.002f, "steel-door", [0.34f, 0.46f, 0.52f])
                .Move(0f, AccelSpec.DoorY, AccelSpec.DoorT * 0.5f + 0.001f),
            "steel", "door", "leaf");

        Add(session, "door-hinge",
            Body.Cylinder(AccelSpec.HingeD, AccelSpec.DoorH + 0.008f, "door-hinge", [0.24f, 0.25f, 0.27f])
                .Move(AccelSpec.HingeX, AccelSpec.DoorY, AccelSpec.HingeZ),
            "steel", "door", "hinge");
    }

    private static void AddHousing(CadSession session)
    {
        Add(session, "mount-plate",
            Body.Box(AccelSpec.PlateW, AccelSpec.PlateT, AccelSpec.PlateH, "mount-plate", [0.46f, 0.48f, 0.50f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.PlateZ),
            "steel", "housing");

        var tube = AxisTube(AccelSpec.CylinderOd, AccelSpec.CylinderId, AccelSpec.CylinderLen, "cylinder", [0.42f, 0.44f, 0.47f])
            .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.CylinderZ);
        var window = Body.Box(0.011f, AccelSpec.WindowLen, 0.012f, "cylinder-window")
            .Move(AccelSpec.AxisX + AccelSpec.CylinderOd * 0.42f, AccelSpec.AxisY, AccelSpec.WindowZ);
        Add(session, "cylinder", tube - window, "steel", "housing", "cutaway");

        var capsuleTube = AxisTube(AccelSpec.CapsuleHousingOd, AccelSpec.CapsuleHousingId, AccelSpec.CapsuleHousingLen, "capsule-housing", [0.50f, 0.42f, 0.28f])
            .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.CapsuleZ);
        var capsuleWindow = Body.Box(0.009f, AccelSpec.CapsuleHousingLen * 0.70f, 0.009f, "capsule-window")
            .Move(AccelSpec.AxisX + AccelSpec.CapsuleHousingOd * 0.42f, AccelSpec.AxisY, AccelSpec.CapsuleZ);
        Add(session, "capsule-housing", capsuleTube - capsuleWindow, "steel", "housing", "cutaway");

        Add(session, "end-bush",
            AxisTube(AccelSpec.BushOd, AccelSpec.BushId, AccelSpec.BushT, "end-bush", [0.38f, 0.40f, 0.42f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.BushZ),
            "steel", "housing");
    }

    private static void AddCapsule(CadSession session)
    {
        Body? capsule = null;
        for (var i = 0; i < 5; i++)
        {
            var diameter = i % 2 == 0 ? AccelSpec.CapsuleOd : AccelSpec.CapsuleOd * 0.62f;
            var slice = Body.Cylinder(diameter, AccelSpec.CapsuleLen / 5.2f, i == 0 ? "capsule" : "capsule-corrugation", [0.72f, 0.48f, 0.22f])
                .Rotate(Vector3.UnitX, 90f)
                .Move(
                    AccelSpec.AxisX,
                    AccelSpec.AxisY,
                    AccelSpec.CapsuleZ + AccelSpec.CapsuleLen * 0.5f - (i + 0.5f) * AccelSpec.CapsuleLen / 5f);
            capsule = capsule is null ? slice : capsule + slice;
        }

        Add(session, "capsule", capsule!, "bronze", "capsule", "trip");
        Add(session, "capsule-stem",
            AxisCylinder(AccelSpec.StemD, AccelSpec.StemLen, "capsule-stem", [0.62f, 0.50f, 0.24f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.CapsuleZ - AccelSpec.CapsuleLen * 0.5f - AccelSpec.StemLen * 0.5f),
            "steel", "trip");
        Add(session, "pin-yoke",
            Body.Box(0.006f, 0.005f, 0.011f, "pin-yoke", [0.58f, 0.50f, 0.22f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.YokeZ),
            "steel", "trip");
    }

    private static void AddPins(CadSession session)
    {
        foreach (var side in new[] { -1f, 1f })
        {
            var suffix = side < 0 ? "lower" : "upper";
            Add(session, "pin-guide-" + suffix,
                Body.Tube(AccelSpec.GuideOd, AccelSpec.GuideId, AccelSpec.GuideLen, "pin-guide-" + suffix, [0.36f, 0.38f, 0.40f])
                    .Move(AccelSpec.AxisX, AccelSpec.AxisY + side * (AccelSpec.CylinderOd * 0.5f + AccelSpec.GuideLen * 0.35f), AccelSpec.PinStationZ),
                "steel", "trip");
            Add(session, "pin-" + suffix,
                Body.Cylinder(AccelSpec.PinD, AccelSpec.PinLen, "pin-" + suffix, [0.22f, 0.23f, 0.25f])
                    .Move(AccelSpec.AxisX, AccelSpec.AxisY + side * AccelSpec.PinEngageY, AccelSpec.PinStationZ),
                "steel", "trip", "pin");
        }
    }

    private static void AddSear(CadSession session)
    {
        var nutX = AccelSpec.AxisX + AccelSpec.NutX;
        var searX = nutX + AccelSpec.NutSearArm + AccelSpec.SearW * 0.5f;
        var nut = Body.Cylinder(AccelSpec.NutD, AccelSpec.NutT, "sear-nut", [0.50f, 0.42f, 0.22f])
            .Move(nutX, AccelSpec.AxisY, AccelSpec.PinStationZ);
        var tail = Body.Box(AccelSpec.NutSearArm, AccelSpec.NutT, 0.0032f, "sear-nut-tail", [0.50f, 0.42f, 0.22f])
            .Move(nutX + AccelSpec.NutSearArm * 0.5f, AccelSpec.AxisY, AccelSpec.PinStationZ);
        Add(session, "sear-nut", nut + tail, "steel", "trip", "sear");
        Add(session, "sear-nut-pin",
            Body.Cylinder(0.0024f, AccelSpec.NutT + 0.004f, "sear-nut-pin", [0.28f, 0.29f, 0.31f])
                .Move(nutX, AccelSpec.AxisY, AccelSpec.PinStationZ),
            "steel", "trip", "sear");
        Add(session, "sear",
            Body.Box(AccelSpec.SearW, AccelSpec.SearH, AccelSpec.SearL, "sear", [0.62f, 0.50f, 0.22f])
                .Move(searX, AccelSpec.AxisY, AccelSpec.PinStationZ),
            "steel", "trip", "sear");
        Add(session, "trigger",
            Body.Box(AccelSpec.TriggerPullArm, AccelSpec.TriggerT, AccelSpec.TriggerT, "trigger", [0.70f, 0.58f, 0.22f])
                .Move(AccelSpec.AxisX + AccelSpec.TriggerPullArm * 0.5f, AccelSpec.AxisY + AccelSpec.SearH * 0.5f + AccelSpec.TriggerT * 0.5f, AccelSpec.PinStationZ),
            "steel", "trip", "trigger");
        Add(session, "trigger-pin",
            Body.Cylinder(0.0022f, 0.008f, "trigger-pin", [0.28f, 0.29f, 0.31f])
                .Move(searX, AccelSpec.AxisY + AccelSpec.SearH * 0.5f + AccelSpec.TriggerT * 0.5f, AccelSpec.PinStationZ),
            "steel", "trip", "trigger");
    }

    private static void AddSpring(CadSession session)
    {
        Add(session, "spring-seat",
            AxisTube(AccelSpec.SpringOd + 0.002f, AccelSpec.PlungerD + 0.001f, 0.003f, "spring-seat", [0.55f, 0.56f, 0.58f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.SpringSeatZ),
            "steel", "spring");

        for (var i = 0; i < AccelSpec.SpringCoils; i++)
        {
            var angle = i * 0.95f;
            var name = AccelSpec.SpringCoil(i);
            Add(session, name,
                AxisTube(AccelSpec.SpringOd, AccelSpec.SpringId, AccelSpec.SpringRingT, name, [0.78f, 0.62f, 0.18f])
                    .Move(
                        AccelSpec.AxisX + 0.0007f * MathF.Cos(angle),
                        AccelSpec.AxisY + 0.0007f * MathF.Sin(angle),
                        AccelSpec.SpringSeatZ - AccelSpec.SpringLead - i * AccelSpec.SpringPitchArmed),
                "steel", "spring");
        }
    }

    private static void AddPlunger(CadSession session)
    {
        Add(session, "collar",
            AxisTube(AccelSpec.CollarOd, AccelSpec.CollarId, AccelSpec.CollarT, "collar", [0.58f, 0.60f, 0.62f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.CollarZ),
            "steel", "plunger");
        Add(session, "plunger",
            AxisCylinder(AccelSpec.PlungerD, AccelSpec.PlungerLen, "plunger", [0.64f, 0.66f, 0.68f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.PlungerZ),
            "steel", "plunger");
        Add(session, "plunger-head",
            AxisCylinder(AccelSpec.HeadD, AccelSpec.HeadT, "plunger-head", [0.70f, 0.58f, 0.22f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.PlungerZ - AccelSpec.PlungerLen * 0.5f - AccelSpec.HeadT * 0.5f),
            "steel", "plunger");
        Add(session, "cocking-lug",
            AxisCylinder(AccelSpec.CockD, AccelSpec.CockT, "cocking-lug", [0.34f, 0.35f, 0.37f])
                .Move(AccelSpec.AxisX, AccelSpec.AxisY, AccelSpec.CollarZ + AccelSpec.CollarT * 0.5f + AccelSpec.CockT * 0.5f),
            "steel", "plunger");
    }

    private static Body AxisTube(float outer, float inner, float length, string name, float[] color) =>
        Body.Tube(outer, inner, length, name, color).Rotate(Vector3.UnitX, 90f);

    private static Body AxisCylinder(float diameter, float length, string name, float[] color) =>
        Body.Cylinder(diameter, length, name, color).Rotate(Vector3.UnitX, 90f);

    private static void Add(CadSession session, string name, Body body, string material, params string[] tags)
    {
        session.Add(body, name);
        session.Material(name, material);
        session.Tag(name, tags);
    }
}
