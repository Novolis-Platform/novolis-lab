using System.Numerics;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace PressureTubeRig;

/// <summary>
/// Lab installation hardware that closes the measured iris steel path around the Books module.
/// Bushings carry each spindle to the support ring. Seat rings carry each leaf layer to the adapter.
/// Lock shoes bridge the measured pad and finger gaps. The Books petals stay Z-stacked.
/// </summary>
internal static class IrisRepair
{
    public static void Add(CadSession session)
    {
        var solids = CadTourSolids.Remaining(session.Document);
        var leaves = IrisPlate.SortedLeaves(solids);
        if (leaves.Count < 24)
            return;

        var ring = SealProbe.Find(solids, "iris-hardware/support-ring-fused");
        var adapter = SealProbe.Find(solids, "iris-adapter");
        if (ring is null || adapter is null)
            return;

        var center = new Vector3(RigSpec.IrisOriginX, RigSpec.AxisY, RigSpec.IrisStationZ);
        var ringInner = InnerRadius(ring, center);
        var adapterInner = InnerRadius(adapter, center);
        var leafOuter = leaves.Max(leaf => OuterRadius(leaf, center));

        for (var i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            var id = leaf.Name.Split('/').Last().Replace("leaf-", "", StringComparison.OrdinalIgnoreCase);
            var spindle = SealProbe.Find(solids, "iris-hardware/spindle-" + id);
            if (spindle is not null)
                AddBushing(session, id, spindle, ringInner);

            AddLockShoe(session, solids, leaf, id, "pad");
            AddLockShoe(session, solids, leaf, id, "finger");
        }

        var layers = leaves
            .Select(leaf =>
            {
                var box = SealProbe.Bounds(leaf);
                return (Z: 0.5f * (box.Min.Z + box.Max.Z), T: MathF.Max(0.008f, box.Max.Z - box.Min.Z));
            })
            .GroupBy(layer => MathF.Round(layer.Z, 4))
            .Select((group, index) => (Index: index, Z: group.Average(item => item.Z), T: group.Max(item => item.T)))
            .ToArray();

        foreach (var layer in layers)
        {
            var name = "iris-seat-ring-" + layer.Index.ToString("00");
            RigMeshes.Add(session, name,
                RigMeshes.Ring(adapterInner + 0.006f, MathF.Max(0.20f, leafOuter - 0.008f), layer.T,
                    new Vector3(center.X, center.Y, layer.Z), RigSpec.ShellSlices),
                [0.40f, 0.42f, 0.44f], "steel", "iris", "seat");
        }
    }

    private static void AddBushing(CadSession session, string id, CadTourSolid spindle, float ringInner)
    {
        var box = SealProbe.Bounds(spindle);
        var size = box.Max - box.Min;
        var spindleD = MathF.Max(size.X, size.Y);
        var outerD = ringInner * 2f;
        if (outerD <= spindleD + 0.002f)
            return;

        var name = "iris-spindle-bushing-" + id;
        var height = MathF.Max(0.012f, size.Z);
        var center = (box.Min + box.Max) * 0.5f;
        session.Add(Body.Tube(outerD, spindleD, height, name, [0.46f, 0.48f, 0.50f])
            .Rotate(Vector3.UnitX, 90f)
            .Move(center.X, center.Y, center.Z), name);
        session.Material(name, "steel");
        session.Tag(name, "iris", "bushing");
    }

    private static void AddLockShoe(CadSession session, IReadOnlyList<CadTourSolid> solids, CadTourSolid leaf, string id, string kind)
    {
        var hardware = SealProbe.Find(solids, "iris-closure/door/moving/" + kind + "-" + id);
        if (hardware is null)
            return;
        if (SealProbe.MeshGap(leaf, hardware) <= LabAir.IrisSteelContactM)
            return;

        var (onHardware, onLeaf) = SealProbe.ClosestPair(hardware, leaf);
        var mid = (onHardware + onLeaf) * 0.5f;
        var gap = Vector3.Distance(onHardware, onLeaf);
        var name = "iris-lock-shoe-" + kind + "-" + id;
        var span = MathF.Max(0.016f, gap + 0.006f);
        var delta = onLeaf - onHardware;
        var ax = MathF.Abs(delta.X);
        var ay = MathF.Abs(delta.Y);
        var az = MathF.Abs(delta.Z);
        var shoe = az >= ax && az >= ay
            ? Body.Box(0.028f, span, 0.028f, name, [0.34f, 0.36f, 0.38f])
            : ay >= ax
                ? Body.Box(0.028f, 0.028f, span, name, [0.34f, 0.36f, 0.38f])
                : Body.Box(span, 0.028f, 0.028f, name, [0.34f, 0.36f, 0.38f]);
        session.Add(shoe.Move(mid.X, mid.Y, mid.Z), name);
        session.Material(name, "steel");
        session.Tag(name, "iris", "lock");
    }

    private static float InnerRadius(CadTourSolid solid, Vector3 center) =>
        solid.Vertices.Min(vertex => Radius(vertex, center));

    private static float OuterRadius(CadTourSolid solid, Vector3 center) =>
        solid.Vertices.Max(vertex => Radius(vertex, center));

    private static float Radius(Vector3 point, Vector3 center)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
