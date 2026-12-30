using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal static class IrisImport
{
    public static string ResolveSource(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
            return Path.GetFullPath(overridePath);
        var env = Environment.GetEnvironmentVariable("IRIS_CADJSON");
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env);
        return @"D:\repos\books\assets\modules\iris\iris.cadjson";
    }

    public static (CadSession Session, int Parts) Attach(CadSession session, string rigPath, string irisSource, float position)
    {
        if (!File.Exists(irisSource))
            throw new FileNotFoundException("Books iris module is required. Set IRIS_CADJSON or pass --iris.", irisSource);

        var dest = Path.Combine(Path.GetDirectoryName(rigPath)!, "iris.cadjson");
        File.Copy(irisSource, dest, overwrite: true);
        session.Save(rigPath);

        var document = CadQuery.Load(rigPath);
        var iris = CadQuery.Load(dest);
        if (iris.Entities.Count != RigSpec.IrisMeshCount)
            throw new InvalidDataException($"Expected {RigSpec.IrisMeshCount} iris meshes, found {iris.Entities.Count}.");

        var definition = CadAssembly.Import(Guid.NewGuid(), dest, rigPath);
        var members = iris.Entities.ToDictionary(entity => entity.Id, _ => Guid.NewGuid());
        document.Definitions = [definition];
        document.Instances =
        [
            new CadInstance(
                Guid.NewGuid(),
                definition.Id,
                "iris",
                [RigSpec.IrisOriginX, RigSpec.AxisY + RigSpec.IrisSpindleDrop, RigSpec.IrisStationZ],
                members)
            {
                Position = position,
                Tags = ["iris", "closure"],
            },
        ];
        CadQuery.Save(document, rigPath);
        var loaded = CadQuery.Load(rigPath);
        var parts = loaded.Entities.Count(entity =>
            entity.Name is not null && entity.Name.StartsWith("iris", StringComparison.OrdinalIgnoreCase));
        return (CadSession.FromDocument(loaded), parts);
    }
}
