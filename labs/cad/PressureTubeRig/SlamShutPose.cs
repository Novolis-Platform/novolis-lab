using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class SlamShutPose
{
    public static readonly string[] MovingParts =
    [
        "slam-leaf", "slam-keeper", "slam-spring-arm",
        "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br",
        "slam-bladder-lower", "slam-bladder-upper",
        "slam-lever-lower", "slam-lever-upper",
        "slam-spring", "slam-collar", "slam-plunger",
    ];

    public static Vector3 Hinge =>
        new(RigSpec.SlamHingeX, RigSpec.WalkwayTop + RigSpec.SlamClearH * 0.5f, RigSpec.SlamLeafZ);

    public static IReadOnlyList<MeshSnapshot> Capture(CadDocument document)
    {
        foreach (var name in MovingParts)
            RigPose.BakeMesh(document, RigPose.Require(document, name));
        return MovingParts.Select(name => RigPose.Capture(RigPose.Require(document, name))).ToArray();
    }

    public static void Restore(CadDocument document, IReadOnlyList<MeshSnapshot> snapshots)
    {
        foreach (var snapshot in snapshots)
            RigPose.Restore(document, snapshot);
    }

    public static SlamShutState FromPressure(float aftKPa, float slamProgress)
    {
        var tripped = aftKPa < RigSpec.SlamTripKPa;
        if (!tripped)
            return new SlamShutState(1f, true, false, false, aftKPa, 0f, 0f);

        var progress = Math.Clamp(slamProgress, 0f, 1f);
        var release = Math.Clamp(progress / 0.28f, 0f, 1f);
        var spring = Math.Clamp((progress - 0.22f) / 0.28f, 0f, 1f);
        var open = 1f - Math.Clamp((progress - 0.42f) / 0.58f, 0f, 1f);
        var dogged = progress >= 1f;
        return new SlamShutState(open, false, true, dogged, aftKPa, release, spring);
    }

    public static void Apply(CadDocument document, IReadOnlyList<MeshSnapshot> closed, SlamShutState state)
    {
        Restore(document, closed);
        foreach (var name in MovingParts)
            RigPose.BakeMesh(document, RigPose.Require(document, name));

        var yaw = state.Open * RigSpec.SlamOpenYaw;
        foreach (var name in new[] { "slam-leaf", "slam-keeper", "slam-spring-arm", "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br" })
            RigPose.RotateY(RigPose.Require(document, name), Hinge, yaw);

        if (state.Dogged)
        {
            RigPose.Translate(RigPose.Require(document, "slam-dog-tl"), new Vector3(-0.04f, 0.03f, 0f));
            RigPose.Translate(RigPose.Require(document, "slam-dog-tr"), new Vector3(0.04f, 0.03f, 0f));
            RigPose.Translate(RigPose.Require(document, "slam-dog-bl"), new Vector3(-0.04f, -0.03f, 0f));
            RigPose.Translate(RigPose.Require(document, "slam-dog-br"), new Vector3(0.04f, -0.03f, 0f));
        }

        if (!state.Tripped)
            return;

        var bladderScale = 1f + 0.38f * state.Release;
        RigPose.ScaleFrom(
            RigPose.Require(document, "slam-bladder-lower"),
            new Vector3(RigSpec.SlamBladderX + 0.04f, RigSpec.SlamHoldY - 0.11f, RigSpec.SlamTripZ + 0.03f),
            bladderScale);
        RigPose.ScaleFrom(
            RigPose.Require(document, "slam-bladder-upper"),
            new Vector3(RigSpec.SlamBladderX + 0.04f, RigSpec.SlamHoldY + 0.11f, RigSpec.SlamTripZ + 0.03f),
            bladderScale);

        var leverTurn = 0.42f * state.Release;
        RigPose.Rotate(
            RigPose.Require(document, "slam-lever-lower"),
            new Vector3(RigSpec.SlamCylinderX, RigSpec.SlamHoldY - 0.055f, RigSpec.SlamTripZ),
            Vector3.UnitZ,
            -leverTurn);
        RigPose.Rotate(
            RigPose.Require(document, "slam-lever-upper"),
            new Vector3(RigSpec.SlamCylinderX, RigSpec.SlamHoldY + 0.055f, RigSpec.SlamTripZ),
            Vector3.UnitZ,
            leverTurn);

        if (state.Spring <= 0f)
            return;

        var stretch = 1f + 0.85f * state.Spring;
        RigPose.StretchX(RigPose.Require(document, "slam-spring"), RigSpec.SlamSpringSeatX, stretch);
        RigPose.Translate(RigPose.Require(document, "slam-collar"), new Vector3(0.092f * state.Spring, 0f, 0f));
        RigPose.Translate(RigPose.Require(document, "slam-plunger"), new Vector3(0.12f * state.Spring, 0f, 0f));
    }

    public static void HoldOpen(CadDocument document, IReadOnlyList<MeshSnapshot> closed) =>
        Apply(document, closed, new SlamShutState(1f, true, false, false, RigSpec.CabinPressureKPa, 0f, 0f));
}
