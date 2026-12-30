using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace SlamShutAccelerator;

internal static class AccelPose
{
    public static readonly string[] MovingParts =
    [
        "steel-door",
        "capsule", "capsule-stem", "pin-yoke",
        "pin-upper", "pin-lower",
        "sear-nut", "sear", "trigger",
        "collar", "plunger", "plunger-head", "cocking-lug",
        .. Enumerable.Range(0, AccelSpec.SpringCoils).Select(AccelSpec.SpringCoil),
    ];

    public static Vector3 Hinge => new(AccelSpec.HingeX, AccelSpec.DoorY, AccelSpec.HingeZ);

    public static IReadOnlyList<MeshSnapshot> Capture(CadDocument document)
    {
        foreach (var name in MovingParts)
            AccelMesh.BakeMesh(document, AccelMesh.Require(document, name));
        return MovingParts.Select(name => AccelMesh.Capture(AccelMesh.Require(document, name))).ToArray();
    }

    public static void Restore(CadDocument document, IReadOnlyList<MeshSnapshot> snapshots)
    {
        foreach (var snapshot in snapshots)
            AccelMesh.Restore(document, snapshot);
    }

    public static AccelState FromPressure(float pressureKPa, float progress)
    {
        if (pressureKPa >= AccelSpec.TripKPa)
            return new AccelState(pressureKPa, true, 0f, 0f, 0f, 1f);

        var t = Math.Clamp(progress, 0f, 1f);
        var expand = Math.Clamp(t / 0.32f, 0f, 1f);
        var pins = Math.Clamp((t - 0.22f) / 0.28f, 0f, 1f);
        var fire = Math.Clamp((t - 0.48f) / 0.52f, 0f, 1f);
        return new AccelState(pressureKPa, false, expand, pins, fire, 1f - fire);
    }

    public static void Apply(CadDocument document, IReadOnlyList<MeshSnapshot> closed, AccelState state)
    {
        Restore(document, closed);
        foreach (var name in MovingParts)
            AccelMesh.BakeMesh(document, AccelMesh.Require(document, name));

        AccelMesh.RotateY(AccelMesh.Require(document, "steel-door"), Hinge, state.DoorOpen * AccelSpec.OpenYaw);

        if (state.Armed)
            return;

        if (state.Expand > 0f)
        {
            var scale = 1f + AccelSpec.CapsuleExpand / AccelSpec.CapsuleLen * state.Expand;
            var seat = AccelSpec.CapsuleZ + AccelSpec.CapsuleLen * 0.5f;
            AccelMesh.StretchZ(AccelMesh.Require(document, "capsule"), seat, scale);
            var shift = -AccelSpec.CapsuleExpand * state.Expand;
            AccelMesh.Translate(AccelMesh.Require(document, "capsule-stem"), new Vector3(0f, 0f, shift));
            AccelMesh.Translate(AccelMesh.Require(document, "pin-yoke"), new Vector3(0f, 0f, shift));
            AccelMesh.Translate(AccelMesh.Require(document, "trigger"), new Vector3(0f, 0f, shift));
        }

        if (state.Pins > 0f)
        {
            var lift = AccelSpec.PinWithdraw * state.Pins;
            AccelMesh.Translate(AccelMesh.Require(document, "pin-upper"), new Vector3(0f, lift, 0f));
            AccelMesh.Translate(AccelMesh.Require(document, "pin-lower"), new Vector3(0f, -lift, 0f));
            AccelMesh.Translate(AccelMesh.Require(document, "sear"), new Vector3(0f, lift, 0f));
            AccelMesh.RotateY(
                AccelMesh.Require(document, "sear-nut"),
                new Vector3(AccelSpec.AxisX + AccelSpec.NutX, AccelSpec.AxisY, AccelSpec.PinStationZ),
                AccelSpec.NutFireRad * state.Pins);
        }

        if (state.Fire <= 0f)
            return;

        var pitch = AccelSpec.SpringPitchArmed + (AccelSpec.SpringPitchFired - AccelSpec.SpringPitchArmed) * state.Fire;
        for (var i = 0; i < AccelSpec.SpringCoils; i++)
        {
            var armedZ = AccelSpec.SpringSeatZ - AccelSpec.SpringLead - i * AccelSpec.SpringPitchArmed;
            var posedZ = AccelSpec.SpringSeatZ - AccelSpec.SpringLead - i * pitch;
            AccelMesh.Translate(AccelMesh.Require(document, AccelSpec.SpringCoil(i)), new Vector3(0f, 0f, posedZ - armedZ));
        }

        var travel = new Vector3(0f, 0f, -AccelSpec.Stroke * state.Fire);
        foreach (var name in new[] { "collar", "plunger", "plunger-head", "cocking-lug" })
            AccelMesh.Translate(AccelMesh.Require(document, name), travel);
    }

    public static void HoldOpen(CadDocument document, IReadOnlyList<MeshSnapshot> closed) =>
        Apply(document, closed, new AccelState(AccelSpec.CabinKPa, true, 0f, 0f, 0f, 1f));

    public static void Fire(CadDocument document, IReadOnlyList<MeshSnapshot> closed) =>
        Apply(document, closed, FromPressure(AccelSpec.VacuumKPa, 1f));
}
