using System.Text.Json;
using CalypsoCad.Session;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;
using Novolis.Modeling;

namespace CalypsoCad.Export;

/// <summary>
/// Calypso-domain ship interchange meshes: structure + hull shells → OBJ / STL / FBX / GLB.
/// Format writers live in Math / Modeling; this file only picks Calypso parts and paths.
/// </summary>
internal static class ShipObjectExporter
{
    public static IReadOnlyList<string> Export(CadDocument document, string? outputDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var outDir = outputDirectory ?? CalypsoProjectPaths.MeshesDirectory;
        Directory.CreateDirectory(outDir);

        var parts = CadMeshCollector.Collect(document, IsShipObjectPart);
        if (parts.Count == 0)
            throw new InvalidOperationException("No tessellable ship structure/hull parts found.");

        var named = parts.Select(p => (p.Name, p.Mesh)).ToList();
        var merged = CadMeshCollector.Merge(parts);
        var written = new List<string>(8);

        var obj = Path.Combine(outDir, "calypso.obj");
        WavefrontObjWriter.Write(obj, named);
        written.Add(obj);

        var stl = Path.Combine(outDir, "calypso.stl");
        StlBinaryWriter.Write(stl, merged, "calypso");
        written.Add(stl);

        var glb = Path.Combine(outDir, "calypso.glb");
        TryAssimp(glb, named, written);
        // Some Assimp builds misreport the chunk size on large multi-node scenes.
        // Re-export the same triangles as a single mesh and validate it independently.
        if (!written.Contains(glb))
            TryAssimp(glb, [("Calypso", merged)], written);
        // FBX export is optional — many Assimp native builds omit the FBX writer (SDK license).
        TryAssimp(Path.Combine(outDir, "calypso.fbx"), named, written);
        if (!written.Any(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)))
            TryAssimp(Path.Combine(outDir, "calypso.dae"), named, written);

        var manifest = Path.Combine(outDir, "manifest.json");
        File.WriteAllText(
            manifest,
            JsonSerializer.Serialize(
                new
                {
                    generatedUtc = DateTime.UtcNow.ToString("o"),
                    partCount = parts.Count,
                    vertexCount = merged.VertexCount,
                    triangleCount = merged.TriangleCount,
                    files = written.Select(Path.GetFileName).ToArray(),
                    filter = "structure and hull meshes, passage sheets, installed cargo rigging, pallet lift and ramp",
                },
                new JsonSerializerOptions { WriteIndented = true }));
        written.Add(manifest);
        return written;
    }

    public static int Run()
    {
        CalypsoHeadlessHost.EnsureGenerated();
        var session = new CalypsoSession();
        session.RegenerateAndLoad();
        var outputs = Export(session.Document);
        Console.WriteLine(
            $"Ship objects ({outputs.Count}) → {CalypsoProjectPaths.MeshesDirectory}");
        foreach (var path in outputs)
            Console.WriteLine($"  {path}");

        var hasObj = outputs.Any(p => p.EndsWith(".obj", StringComparison.OrdinalIgnoreCase));
        var hasStl = outputs.Any(p => p.EndsWith(".stl", StringComparison.OrdinalIgnoreCase));
        return hasObj && hasStl ? 0 : 2;
    }

    /// <summary>Structure bars/plates and manufacturer hull shells — not outfit / spaces / walls.</summary>
    internal static bool IsShipObjectPart(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "space" or "wall" or "opening" or "line" or "camera" or "light")
            return false;

        if (kind == "mesh")
            return true;

        if (HasRole(entity, "structure") || entity.Properties?.ContainsKey("rampPart")==true ||
            entity.Name?.StartsWith("passage-sheet-")==true || entity.Name?.StartsWith("hold-rigging-")==true ||
            entity.Name?.StartsWith("pallet-lift-")==true)
            return true;

        var name = entity.Name ?? "";
        if (name.Contains("oml", StringComparison.OrdinalIgnoreCase)
            || name.Contains("iml", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("bh-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("girder-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("long-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("frm-", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static bool HasRole(CadEntity entity, string role)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("role", out var el)
            || el.ValueKind != JsonValueKind.String)
            return false;
        return string.Equals(el.GetString(), role, StringComparison.OrdinalIgnoreCase);
    }

    private static void TryAssimp(
        string path,
        IReadOnlyList<(string Name, EditableMesh Mesh)> named,
        List<string> written)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".glb", StringComparison.OrdinalIgnoreCase))
            {
                var temp = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.glb");
                try
                {
                    AssimpMeshExporter.Export(temp, named);

                    using (var stream = File.Open(temp,FileMode.Open,FileAccess.ReadWrite))
                    using (var header = new BinaryReader(stream))
                    {
                        if(header.ReadUInt32()!=0x46546C67) throw new InvalidDataException("Invalid GLB magic");
                        uint version=header.ReadUInt32(),declared=header.ReadUInt32();
                        var count=header.ReadInt32();
                        var kind=header.ReadInt32();
                        if(version is not (1 or 2) || (version==1 ? kind!=0 : kind!=0x4e4f534a) ||
                            count<=0 || count>stream.Length-stream.Position)
                            throw new InvalidDataException("Invalid GLB scene header");
                        using var scene=JsonDocument.Parse(header.ReadBytes(count));
                        if(declared!=stream.Length)
                        {
                            // Assimp 1.0 sometimes leaves JSON alignment bytes out of both
                            // lengths. Repair only the proven padding case, never truncated data.
                            int pad=(4-count%4)%4;
                            if(version!=1 || declared+pad!=stream.Length ||
                                header.ReadBytes(pad).Any(b=>b!=0x20 && b!=0) ||
                                scene.RootElement.GetProperty("bufferViews").EnumerateObject().Max(b=>
                                    (b.Value.TryGetProperty("byteOffset",out var offset)?offset.GetInt64():0)+b.Value.GetProperty("byteLength").GetInt64())!=stream.Length-stream.Position)
                                throw new InvalidDataException("Invalid GLB payload length");
                            using var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true);
                            stream.Position=8;
                            writer.Write(checked((uint)stream.Length));
                            writer.Write(count+pad);
                            stream.Position=20+count;
                            for(int i=0;i<pad;i++)writer.Write((byte)0x20);
                        }
                        var accessors=scene.RootElement.GetProperty("accessors");
                        var meshes=scene.RootElement.GetProperty("meshes");
                        var primitives=(kind==0 ? meshes.EnumerateObject().Select(p=>p.Value) : meshes.EnumerateArray().AsEnumerable())
                            .SelectMany(m=>m.GetProperty("primitives").EnumerateArray());
                        int indices=primitives.Sum(p=> (kind==0 ? accessors.GetProperty(p.GetProperty("indices").GetString()!) :
                            accessors[p.GetProperty("indices").GetInt32()]).GetProperty("count").GetInt32());
                        if(indices!=named.Sum(p=>p.Mesh.Indices.Count)) throw new InvalidDataException("Incomplete GLB triangles");
                    }
                    File.Move(temp, path, true);
                }
                finally { File.Delete(temp); }
            }
            else
                AssimpMeshExporter.Export(path, named);
            written.Add(path);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  skip {Path.GetFileName(path)}: {ex.Message}");
        }
    }
}
