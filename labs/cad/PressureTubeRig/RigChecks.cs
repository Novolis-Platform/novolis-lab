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

        foreach (var name in new[]
                 {
                     "shell-port", "shell-starboard", "cap-aft", "cap-forward", "walkway-grating",
                     "walkway-grating-lock", "walkway-grating-iris", "walkway-grating-forward",
                     "bulkhead-slam", "slam-leaf", "slam-bladder-lower", "slam-bladder-upper",
                     "slam-lever-lower", "slam-lever-upper", "slam-accelerator", "slam-spring",
                     "slam-collar", "slam-plunger", "slam-hinge-spring", "slam-magnet", "slam-keeper",
                     "slam-magnet-pad",
                     "bulkhead-sliding", "slide-leaf-port", "slide-leaf-starboard",
                     "bulkhead-iris", "iris-adapter",
                 })
            Need(name);

        if (irisParts < RigSpec.IrisMeshCount)
            failures.Add($"iris parts={irisParts}, expected at least {RigSpec.IrisMeshCount}");

        var bounds = CadQuery.Bounds(session.Document);
        if (bounds.Size.Z < RigSpec.Length)
            failures.Add($"tube length {bounds.Size.Z:0.00} m is short of {RigSpec.Length:0.00} m");
        if (bounds.Max.Y < RigSpec.AxisY + RigSpec.OuterRadius - 0.05f)
            failures.Add("shell crown is below the outer radius");

        var walk = CadQuery.Bounds(session.Document, "walkway-grating");
        if (walk.Max.Y > RigSpec.AxisY)
            failures.Add("walkway sits above the tube axis");
        if (walk.Min.Y < RigSpec.InnerBottom - 0.02f)
            failures.Add("walkway drops through the inner shell");
        if (walk.Size.X > RigSpec.SlamClearW - 0.04f)
            failures.Add("walkway is wider than the slam-shut clear opening");

        foreach (var result in RigCases.Run())
        {
            if (!result.Ok)
                failures.Add(result.Id + ": " + result.Detail);
        }

        return failures;
    }
}
