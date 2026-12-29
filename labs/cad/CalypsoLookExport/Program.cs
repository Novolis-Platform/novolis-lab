using Novolis.Visual.Definitions;
using Novolis.Visual.Materials;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: CalypsoLookExport <out-dir>");
    return 2;
}

var outDir = Path.GetFullPath(args[0]);
Directory.CreateDirectory(outDir);
foreach (var id in new[] { "cad.stock.steel", "cad.stock.oak", "cad.coating.cabin-white", "cad.coating.industrial-yellow" })
{
    var graph = CadLookCatalog.Find(id)
        ?? throw new InvalidOperationException($"Missing look {id}");
    var path = Path.Combine(outDir, id + ".novmaterial.json");
    File.WriteAllText(path, VisualRecipeSerializer.Serialize(graph.Recipe));
    Console.WriteLine(path);
}

return 0;
