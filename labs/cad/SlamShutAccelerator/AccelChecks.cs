using Novolis.Cad.Query;

namespace SlamShutAccelerator;

internal static class AccelChecks
{
    public static IReadOnlyList<string> Run(CadSession session)
    {
        var failures = new List<string>();
        void Need(string name)
        {
            if (!session.RootNames().Any(root => string.Equals(root, name, StringComparison.OrdinalIgnoreCase)))
                failures.Add("missing " + name);
        }

        foreach (var name in new[]
                 {
                     "bench", "door-frame", "steel-door", "door-hinge",
                     "mount-plate", "cylinder", "capsule-housing", "end-bush",
                     "capsule", "capsule-stem", "pin-yoke",
                     "pin-guide-upper", "pin-guide-lower", "pin-upper", "pin-lower",
                     "sear-nut", "sear-nut-pin", "sear", "trigger", "trigger-pin",
                     "spring-seat", "spring-00", "spring-05", "collar", "plunger", "plunger-head", "cocking-lug",
                 })
            Need(name);

        var door = CadQuery.Bounds(session.Document, "steel-door");
        if (door.Size.Z < AccelSpec.DoorT * 0.85f)
            failures.Add($"steel door thickness {door.Size.Z * 1000f:0.0} mm is thinner than the thick reference leaf");

        var bounds = CadQuery.Bounds(session.Document);
        if (bounds.Size.X > AccelSpec.EnvelopeLimit || bounds.Size.Y > AccelSpec.EnvelopeLimit || bounds.Size.Z > AccelSpec.EnvelopeLimit)
            failures.Add($"envelope {bounds.Size.X:0.000} × {bounds.Size.Y:0.000} × {bounds.Size.Z:0.000} m is larger than the tiny reference");

        foreach (var name in new[] { "steel-door", "cylinder", "capsule", "spring-00", "plunger", "pin-upper", "collar", "sear-nut", "sear", "trigger" })
        {
            var solid = CadTourSolids.Remaining(session.Document, AccelMesh.Require(session.Document, name).Id).Single();
            var health = MeshHealth.Measure(solid);
            if (!health.Ok)
                failures.Add(health.Detail);
        }

        var closed = AccelPose.Capture(session.Document);
        AccelPose.HoldOpen(session.Document, closed);
        var doorOpen = AccelMesh.Bounds(AccelMesh.Require(session.Document, "steel-door"));
        var collarArmed = AccelMesh.Bounds(AccelMesh.Require(session.Document, "collar"));
        var pinArmed = AccelMesh.Bounds(AccelMesh.Require(session.Document, "pin-upper"));
        var plungerArmed = AccelMesh.Bounds(AccelMesh.Require(session.Document, "plunger-head"));
        var springArmed = AccelMesh.Bounds(AccelMesh.Require(session.Document, "spring-05"));
        var capsuleArmed = AccelMesh.Bounds(AccelMesh.Require(session.Document, "capsule"));

        if (doorOpen.Max.Z - doorOpen.Min.Z < AccelSpec.DoorW * 0.7f)
            failures.Add("armed steel door is not standing open");
        if (pinArmed.Min.Y > collarArmed.Max.Y + 0.001f)
            failures.Add("armed upper pin does not reach the plunger collar");

        AccelPose.Fire(session.Document, closed);
        var doorShut = AccelMesh.Bounds(AccelMesh.Require(session.Document, "steel-door"));
        var pinFired = AccelMesh.Bounds(AccelMesh.Require(session.Document, "pin-upper"));
        var plungerFired = AccelMesh.Bounds(AccelMesh.Require(session.Document, "plunger-head"));
        var springFired = AccelMesh.Bounds(AccelMesh.Require(session.Document, "spring-05"));
        var capsuleFired = AccelMesh.Bounds(AccelMesh.Require(session.Document, "capsule"));
        AccelPose.Restore(session.Document, closed);

        if (capsuleArmed.Min.Z - capsuleFired.Min.Z < AccelSpec.CapsuleExpand * 0.6f)
            failures.Add("capsule did not expand when the accelerator fired");
        if (pinFired.Min.Y - pinArmed.Min.Y < AccelSpec.PinWithdraw * 0.6f)
            failures.Add("sear pins did not withdraw");
        if (AccelSpec.NutAdvantage < 3.0f || AccelSpec.TriggerAdvantage < 2.0f)
            failures.Add("sear mechanical advantage is too small for a hair-trigger release");
        if (springArmed.Min.Z - springFired.Min.Z < 0.003f)
            failures.Add("accelerator spring did not extend");

        var mechanism = CadQuery.Bounds(session.Document, "cylinder");
        if (mechanism.Size.Z > AccelSpec.MagnetD + 0.004f || mechanism.Size.Y > AccelSpec.MagnetH)
            failures.Add($"cylinder housing {mechanism.Size.Y * 1000f:0} × {mechanism.Size.Z * 1000f:0} mm is larger than a wall fire-door magnet");
        if (plungerArmed.Min.Z - plungerFired.Min.Z < AccelSpec.Stroke * 0.8f)
            failures.Add("plunger did not travel through its stroke");
        if (doorShut.Max.Z - doorShut.Min.Z > AccelSpec.DoorT + 0.006f)
            failures.Add("fired steel door did not shut against the frame");

        return failures;
    }
}
