using System.Numerics;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace PressureTubeRig;

/// <summary>
/// Three self-closing ball-bearing hinges on the slam-shut leaf.
/// Each hinge has a pin, inner and outer races, balls, a barrel, a torsion spring, and frame and door leaves.
/// </summary>
internal static class SlamHinge
{
    public static readonly string[] Stations = ["upper", "mid", "lower"];

    public static IEnumerable<string> DoorLeaves => Stations.Select(station => Name(station, "door"));

    public static string Name(string station, string part) => "slam-hinge-" + station + "-" + part;

    public static string Ball(string station, int index) => Name(station, "ball-" + index.ToString("00"));

    public static string SpringBead(string station, int index) => Name(station, "spring-" + index.ToString("00"));

    public static float StationY(string station)
    {
        var mid = RigSpec.WalkwayTop + RigSpec.SlamClearH * 0.5f;
        return station switch
        {
            "upper" => mid + 0.72f,
            "lower" => mid - 0.72f,
            _ => mid,
        };
    }

    public static void Add(CadSession session)
    {
        foreach (var station in Stations)
            AddStation(session, station, StationY(station));
    }

    private static void AddStation(CadSession session, string station, float y)
    {
        var x = RigSpec.SlamHingeX;
        var z = RigSpec.SlamLeafZ;
        AddSteel(session, Name(station, "pin"),
            Body.Cylinder(RigSpec.SlamHingePinD, RigSpec.SlamHingeBarrelH + 0.020f, Name(station, "pin"), [0.62f, 0.64f, 0.66f])
                .Move(x, y, z),
            "hinge");
        AddSteel(session, Name(station, "race-inner"),
            Body.Tube(RigSpec.SlamHingeInnerRaceOd, RigSpec.SlamHingePinD, RigSpec.SlamHingeBarrelH - 0.016f, Name(station, "race-inner"), [0.70f, 0.71f, 0.73f])
                .Move(x, y, z),
            "hinge", "bearing");
        AddSteel(session, Name(station, "race-outer"),
            Body.Tube(RigSpec.SlamHingeOuterRaceOd, RigSpec.SlamHingeOuterRaceId, RigSpec.SlamHingeBarrelH - 0.016f, Name(station, "race-outer"), [0.70f, 0.71f, 0.73f])
                .Move(x, y, z),
            "hinge", "bearing");
        AddSteel(session, Name(station, "barrel"),
            Body.Tube(RigSpec.SlamHingeBarrelOd, RigSpec.SlamHingeOuterRaceOd, RigSpec.SlamHingeBarrelH, Name(station, "barrel"), [0.28f, 0.30f, 0.32f])
                .Move(x, y, z),
            "hinge");

        var pitchR = (RigSpec.SlamHingeInnerRaceOd + RigSpec.SlamHingeOuterRaceId) * 0.25f;
        for (var i = 0; i < RigSpec.SlamHingeBalls; i++)
        {
            var angle = i * MathF.PI * 2f / RigSpec.SlamHingeBalls;
            var name = Ball(station, i);
            AddSteel(session, name,
                Body.Sphere(RigSpec.SlamHingeBallD, name, [0.82f, 0.83f, 0.85f])
                    .Move(x + pitchR * MathF.Cos(angle), y, z + pitchR * MathF.Sin(angle)),
                "hinge", "bearing");
        }

        var beads = RigSpec.SlamHingeSpringCoils * RigSpec.SlamHingeSpringBeadsPerCoil;
        var meanR = RigSpec.SlamHingeSpringMeanD * 0.5f;
        var springY0 = y + RigSpec.SlamHingeBarrelH * 0.5f + 0.010f;
        for (var i = 0; i < beads; i++)
        {
            var angle = i * MathF.PI * 2f / RigSpec.SlamHingeSpringBeadsPerCoil;
            var name = SpringBead(station, i);
            session.Add(Body.Sphere(RigSpec.SlamHingeSpringWire, name, [0.78f, 0.62f, 0.18f])
                .Move(
                    x + meanR * MathF.Cos(angle),
                    springY0 + i * RigSpec.SlamHingeSpringPitch / RigSpec.SlamHingeSpringBeadsPerCoil,
                    z + meanR * MathF.Sin(angle)), name);
            session.Material(name, "steel");
            session.Tag(name, "slam-shut", "hinge", "spring");
        }

        AddSteel(session, Name(station, "frame"),
            Body.Box(0.070f, 0.100f, 0.008f, Name(station, "frame"), [0.40f, 0.42f, 0.44f])
                .Move(x - 0.028f, y, RigSpec.SlamStationZ - RigSpec.BulkheadT * 0.5f - 0.004f),
            "hinge");
        AddSteel(session, Name(station, "door"),
            Body.Box(0.070f, 0.100f, 0.008f, Name(station, "door"), [0.40f, 0.42f, 0.44f])
                .Move(x + 0.048f, y, z + RigSpec.SlamLeafT * 0.5f + 0.004f),
            "hinge");
    }

    private static void AddSteel(CadSession session, string name, Body body, params string[] tags)
    {
        session.Add(body, name);
        session.Material(name, "steel");
        session.Tag(name, tags.Prepend("slam-shut").ToArray());
    }
}
