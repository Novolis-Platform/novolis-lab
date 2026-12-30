using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class SlamShutPose
{
    public static readonly string[] MovingParts =
    [
        "slam-leaf", "slam-keeper",
        "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br",
        .. SlamHinge.DoorLeaves,
        .. AccelImport.MovingParts.Select(AccelImport.RigName),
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

    public static void Apply(CadDocument document, IReadOnlyList<MeshSnapshot> closed, SlamShutState state)
    {
        Restore(document, closed);
        foreach (var name in MovingParts)
            RigPose.BakeMesh(document, RigPose.Require(document, name));

        var yaw = state.Open * RigSpec.SlamOpenYaw;
        foreach (var name in new[] { "slam-leaf", "slam-keeper", "slam-dog-tl", "slam-dog-tr", "slam-dog-bl", "slam-dog-br" }.Concat(SlamHinge.DoorLeaves))
            RigPose.RotateY(RigPose.Require(document, name), Hinge, yaw);

        if (state.Dogged)
        {
            RigPose.Translate(RigPose.Require(document, "slam-dog-tl"), new Vector3(-0.04f, 0.03f, 0f));
            RigPose.Translate(RigPose.Require(document, "slam-dog-tr"), new Vector3(0.04f, 0.03f, 0f));
            RigPose.Translate(RigPose.Require(document, "slam-dog-bl"), new Vector3(-0.04f, -0.03f, 0f));
            RigPose.Translate(RigPose.Require(document, "slam-dog-br"), new Vector3(0.04f, -0.03f, 0f));
        }

        var place = AccelImport.Placement;
        if (state.Expand > 0f)
        {
            var scale = 1f + AccelImport.CapsuleExpand / AccelImport.CapsuleLen * state.Expand;
            RigPose.StretchX(RigPose.Require(document, AccelImport.RigName("capsule")), place.CapsuleSeatX, scale);
            var shift = new Vector3(AccelImport.CapsuleExpand * state.Expand, 0f, 0f);
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName("capsule-stem")), shift);
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName("pin-yoke")), shift);
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName("trigger")), shift);
        }

        if (state.Pins > 0f)
        {
            var lift = AccelImport.PinWithdraw * state.Pins;
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName("pin-upper")), new Vector3(0f, lift, 0f));
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName("pin-lower")), new Vector3(0f, -lift, 0f));
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName("sear")), new Vector3(0f, lift, 0f));
            var nut = RigPose.Bounds(RigPose.Require(document, AccelImport.RigName("sear-nut")));
            var nutPivot = new Vector3((nut.Min.X + nut.Max.X) * 0.5f, (nut.Min.Y + nut.Max.Y) * 0.5f, (nut.Min.Z + nut.Max.Z) * 0.5f);
            RigPose.Rotate(RigPose.Require(document, AccelImport.RigName("sear-nut")), nutPivot, Vector3.UnitY, AccelImport.NutFireRad * state.Pins);
        }

        if (state.Fire <= 0f)
            return;

        var pitch = AccelImport.SpringPitchArmed + (AccelImport.SpringPitchFired - AccelImport.SpringPitchArmed) * state.Fire;
        for (var i = 0; i < AccelImport.SpringCoils; i++)
        {
            var armedX = place.SpringSeatX + AccelImport.SpringLead + i * AccelImport.SpringPitchArmed;
            var posedX = place.SpringSeatX + AccelImport.SpringLead + i * pitch;
            RigPose.Translate(RigPose.Require(document, AccelImport.SpringCoil(i)), new Vector3(posedX - armedX, 0f, 0f));
        }

        var travel = new Vector3(AccelImport.Stroke * state.Fire, 0f, 0f);
        foreach (var name in new[] { "collar", "plunger", "plunger-head", "cocking-lug" })
            RigPose.Translate(RigPose.Require(document, AccelImport.RigName(name)), travel);
    }

    public static void HoldOpen(CadDocument document, IReadOnlyList<MeshSnapshot> closed) =>
        Apply(document, closed, new SlamShutState(1f, true, false, false, RigSpec.CabinPressureKPa, 0f, 0f, 0f));

    public static void Fire(CadDocument document, IReadOnlyList<MeshSnapshot> closed)
    {
        var lab = LabRun.Last ?? throw new InvalidOperationException("The laboratory run is required before the fired pose.");
        Apply(document, closed, lab.LastDecompression.Slam);
    }
}
