using System.Text.Json;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Structure;

internal static partial class CalypsoLockGenerator
{
    // Review-only installation envelopes. No fabrication, stress or pressure
    // qualification is implied. Moving wire is a route, not a parked solid.
    private static void AddCargoRiggingFitout(List<CadEntity> parts, JsonElement rigging, float loa)
    {
        // The accepted model has five illustrative per-column sleds. Only the
        // rigging review candidate replaces those with one common sled.
        var commonSled = rigging.TryGetProperty("sled", out var sledDesign);
        if (commonSled)
        {
            var removed = parts.RemoveAll(p => p.Name?.StartsWith("transfer-sled-", StringComparison.Ordinal) == true);
            if (removed != 5)
                throw new InvalidDataException($"Expected five legacy sleds, found {removed}.");
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in rigging.GetProperty("parts").EnumerateArray())
        {
            var id = "hold-rigging-" + item.GetProperty("name").GetString();
            if (!ids.Add(id)) throw new InvalidDataException($"Duplicate rigging envelope: {id}");
            float F(string key) => item.GetProperty(key).GetSingle();
            var x0=F("x0"); var x1=F("x1");
            var s0=F("s0"); var s1=F("s1");
            var u0=F("u0"); var u1=F("u1");
            if (x1<=x0 || s1<=s0 || u1<=u0 || s0<49.25f || s1>loa || u0<.5f || u1>12.392f)
                throw new InvalidDataException($"Invalid rigging envelope: {id}");
            var role = item.GetProperty("role").GetString()!;
            var sledPart = role.StartsWith("sled-", StringComparison.Ordinal);
            var obj=MakeSolid(id,sledPart ? LayerCargo : LayerUtil,sledPart ? ShapeCargo : ShapeUtil,
                LockToWorld((x0+x1)/2,(u0+u1)/2,(s0+s1)/2,loa),
                new((x1-x0)/2,(u1-u0)/2,(s1-s0)/2),
                role == "sled-layer" && !id.EndsWith("steel-core", StringComparison.Ordinal)
                    ? [.20f,.28f,.30f]
                    : sledPart ? [.42f,.49f,.54f] : [.52f,.48f,.36f],"arrangement-fitout","P-"+SanitizePartId(id));
            obj.Level=item.GetProperty("deck").GetInt32();
            obj.Properties!["cargoRigging"]=JsonSerializer.SerializeToElement(true);
            obj.Properties["fitoutEnvelope"]=JsonSerializer.SerializeToElement(true);
            obj.Properties["riggingRole"]=item.GetProperty("role").Clone();
            if (sledPart && commonSled)
                obj.Properties["commonSledDesign"]=sledDesign.Clone();
            if (role == "low-block-envelope")
                obj.Properties["lowSternBlock"]=rigging.GetProperty("lowSternBlocks").Clone();
            if (role == "local-control-envelope")
                obj.Properties["localWinchControl"]=rigging.GetProperty("controls").Clone();
            if (id.EndsWith("cargo-winch",StringComparison.Ordinal))
            {
                obj.Properties["wireRoutesLockXUpStation"]=rigging.GetProperty("paths").Clone();
                obj.Properties["riggingPower"]=rigging.GetProperty("winch").Clone();
                if (rigging.TryGetProperty("controls", out var controls))
                    obj.Properties["localWinchControl"]=controls.Clone();
            }
            if (id.Contains("hinge-",StringComparison.Ordinal))
                obj.Properties["hingeDesign"]=rigging.GetProperty("hinge").Clone();
            parts.Add(obj);
        }
    }
}
