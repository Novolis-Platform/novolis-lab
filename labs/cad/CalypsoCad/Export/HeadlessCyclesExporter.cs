using CalypsoCad.Session;
using CalypsoCad.Structure;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Rendering;
using V = System.Numerics.Vector3;

namespace CalypsoCad.Export;

/// <summary>
/// Photoreal Cycles stills from the generated Calypso document.
/// Silk curated stills remain the visual-gate contract.
/// </summary>
internal static class HeadlessCyclesExporter
{
    public static readonly string[] CuratedExports =
    [
        "orbit-bow-quarter.png",
        "interior-bridge.png",
        "interior-portCorridor.png",
    ];

    public static int Run(RenderPreset preset)
    {
        try
        {
            var cadPath = Path.Combine(CalypsoLockGenerator.DefaultOutputDirectory, "calypso.cadjson");
            if (!File.Exists(cadPath))
                CalypsoLockGenerator.Generate();
            var doc = CadQuery.Load(cadPath);
            var solids = CadWalkthrough.Scene(doc, Style);
            if (solids.Count == 0)
            {
                Console.Error.WriteLine("Cycles export found no collider solids in calypso.cadjson.");
                return 2;
            }

            var folder = Path.Combine(CalypsoProjectPaths.RendersDirectory, "cycles");
            Directory.CreateDirectory(folder);
            var options = RenderOptions.For(preset) with
            {
                CacheDirectory = Path.Combine(folder, "cache")
            };
            var views = Views();
            CadCycles.Render(folder, solids, solid => SurfaceFinish(solid), Lights(), views, options);
            Console.WriteLine("Cycles stills (" + views.Length + ", " + preset + "):");
            foreach (var view in views)
            {
                var path = Path.Combine(folder, view.Name + ".png");
                if (!File.Exists(path))
                {
                    Console.Error.WriteLine($"Missing Cycles still {path}");
                    return 2;
                }

                Console.WriteLine($"  {path}");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static int? Style(CadEntity entity, V[] _)
    {
        if (entity.Properties?.ContainsKey("mouldReference") == true)
            return null;
        if (entity.Color is { Length: >= 3 } color)
        {
            int Channel(float value) => Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
            return Channel(color[0]) << 16 | Channel(color[1]) << 8 | Channel(color[2]);
        }

        return 0xA4B7C0;
    }

    private static CadFinish SurfaceFinish(CadTourSolid _) => new(Metallic: .35, Roughness: .42)
    {
        Surface = "calypso-steel",
        GrainMm = 1.6,
        ReliefMm = 0.08,
        Coat = .04
    };

    private static CadAreaLight[] Lights() =>
    [
        new(new(20f, 22f, 40f), new(0f, 6f, 18f), 9000, 14, 14, new(1f, .98f, .94f)),
        new(new(0f, 16f, 8f), new(0f, 4f, 8f), 1800, 18, 10, new(1f, .96f, .9f)),
        new(new(-6f, 7.2f, 0f), new(-6f, 5.2f, 0f), 90, 1.6f, .4f, new(1f, .97f, .92f)),
        new(new(0f, 7.1f, 25f), new(0f, 5.4f, 25f), 120, 3.2f, 1.4f, new(.95f, .97f, 1f)),
    ];

    private static CadRenderView[] Views() =>
    [
        new("orbit-bow-quarter", new(18f, 14f, 48f), new(0f, 6f, 18f), 28, 80),
        new("interior-bridge", new(0f, 6.04f, 21.99f), new(0f, 5.55f, 26.5f), 16, 18),
        new("interior-portCorridor", new(-6f, 5.9f, -2f), new(-6f, 5.7f, 8f), 18, 22),
    ];
}
