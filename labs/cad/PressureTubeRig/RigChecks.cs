using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class RigChecks
{
    public static IReadOnlyList<string> Run(CadSession session, int irisParts)
    {
        var failures = new List<string>();
        void Need(string name)
        {
            if (!session.RootNames().Any(root => string.Equals(root, name, StringComparison.OrdinalIgnoreCase))
                && !session.Document.Entities.Any(entity => string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase)))
                failures.Add("missing " + name);
        }

        foreach (var id in new[] { "hinged", "sliding", "iris" })
        {
            foreach (var name in new[]
                     {
                         id + "-shell-port", id + "-shell-starboard", id + "-cap-aft", id + "-cap-forward",
                         id + "-walkway-aft", id + "-walkway-forward",
                         id + "-vacuum-pump", id + "-vacuum-pump-chamber", id + "-vacuum-line",
                         id + "-charge-bottle", id + "-charge-line", id + "-tap-fault", id + "-tap-protected",
                         id + "-cabin-supply", id + "-cabin-regulator",
                         id + "-gauge-fault", id + "-gauge-protected", id + "-gauge-bottle",
                         id + "-thermometer-fault", id + "-thermometer-protected",
                     })
                Need(name);
        }

        foreach (var name in new[]
                 {
                     "bulkhead-slam", "slam-leaf", "slam-hold-bracket", "slam-hold-stop",
                     "slam-accel-mount-plate", "slam-accel-cylinder", "slam-accel-capsule-housing",
                     "slam-accel-capsule", "slam-accel-pin-upper", "slam-accel-pin-lower",
                     "slam-accel-sear-nut", "slam-accel-sear", "slam-accel-trigger",
                     "slam-accel-spring-00", "slam-accel-spring-05", "slam-emergency-spring-00", "slam-emergency-plunger", "slam-emergency-capsule", "slam-accel-collar",
                     "slam-accel-plunger", "slam-accel-plunger-head",
                     "slam-hinge-upper-pin", "slam-hinge-upper-race-inner", "slam-hinge-upper-race-outer",
                     "slam-hinge-upper-ball-00", "slam-hinge-upper-spring-00", "slam-hinge-upper-door",
                     "slam-hinge-mid-pin", "slam-hinge-mid-ball-00", "slam-hinge-lower-pin",
                     "slam-hinge-lower-spring-00", "slam-magnet", "slam-keeper",
                     "slam-magnet-pad", "slam-dog-tl-pin", "slam-dog-br-pin",
                     "bulkhead-sliding", "slide-leaf-port", "slide-leaf-starboard",
                     "slide-gasket-top", "slide-gasket-bottom", "slide-gasket-port", "slide-gasket-starboard",
                     "slide-gasket-meeting", "slide-guide", "slide-guide-bottom",
                     "slide-seat-steel-port", "slide-seat-steel-starboard",
                     "slide-keeper-steel-port", "slide-keeper-steel-starboard",
                     "slide-motor-port", "slide-motor-starboard", "slide-pinion-port", "slide-rack",
                     "bulkhead-iris", "iris-adapter", "iris-housing-gasket",
                     "iris-seat-ring-00", "iris-spindle-bushing-01",
                 })
            Need(name);

        if (irisParts < RigSpec.IrisMeshCount)
            failures.Add($"iris parts={irisParts}, expected at least {RigSpec.IrisMeshCount}");

        var bounds = CadQuery.Bounds(session.Document);
        if (bounds.Size.Z < RigSpec.Length)
            failures.Add($"tube length {bounds.Size.Z:0.00} m is short of {RigSpec.Length:0.00} m");
        if (bounds.Size.X < RigSpec.TubePitchX * 2f)
            failures.Add($"three-tube span {bounds.Size.X:0.00} m is short of {RigSpec.TubePitchX * 2f:0.00} m");
        if (bounds.Max.Y < RigSpec.AxisY + RigSpec.OuterRadius - 0.05f)
            failures.Add("shell crown is below the outer radius");

        var walk = CadQuery.Bounds(session.Document, "hinged-walkway-aft");
        if (walk.Max.Y > RigSpec.AxisY)
            failures.Add("walkway sits above the tube axis");
        if (walk.Min.Y < RigSpec.InnerBottom - 0.02f)
            failures.Add("walkway drops through the inner shell");
        if (walk.Size.X > RigSpec.SlamClearW - 0.04f)
            failures.Add("walkway is wider than the slam-shut clear opening");

        return failures;
    }
}
