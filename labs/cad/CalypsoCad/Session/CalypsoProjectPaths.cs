namespace CalypsoCad.Session;

/// <summary>Isolated outputs for the selected input pair.</summary>
internal static class CalypsoProjectPaths
{
    public static string Documents => CalypsoInputs.Documents;

    /// <summary>Generated headless PNG tree (structure wire, build steps, visual CI).</summary>
    public static string RendersDirectory => Path.Combine(Documents, "renders");

    /// <summary>Photoreal Cycles stills. Not the Silk visual-gate set.</summary>
    public static string CyclesDirectory => Path.Combine(RendersDirectory, "cycles");

    /// <summary>Progressive structure-wire build-step slides.</summary>
    public static string BuildStepsDirectory => Path.Combine(RendersDirectory, "build-steps");

    /// <summary>4K construction-stage orbit video + keyframes.</summary>
    public static string ConstructionOrbitDirectory => Path.Combine(RendersDirectory, "construction-orbit");

    /// <summary>Two-bay structural proof diagnostics + validation report.</summary>
    public static string StructuralBayDirectory => Path.Combine(RendersDirectory, "structural-bay");

    /// <summary>Lock-derived cargo dimension studies used for the next GA decision.</summary>
    public static string DimensionStudyDirectory => Path.Combine(RendersDirectory, "dimension-study");

    /// <summary>Whole-ship deck footprint diagnostics + geometric validation report.</summary>
    public static string DeckGeometryDirectory => Path.Combine(RendersDirectory, "deck-geometry");

    /// <summary>Hull-first transverse skeleton acceptance stills + validation.</summary>
    public static string HullFirstDirectory => Path.Combine(RendersDirectory, "hull-first");

    /// <summary>Interchange meshes (OBJ / STL / FBX / GLB) from the ship CAD.</summary>
    public static string MeshesDirectory => Path.Combine(RendersDirectory, "meshes");

    /// <summary>Reference-only compartment layouts, separate from walkthrough renders.</summary>
    public static string MapsDirectory => Path.Combine(Documents, "maps");

    /// <summary>DNV/ISO-style numbered blueprint package (structure + volumes + BOM).</summary>
    public static string BlueprintsPackageDirectory => Path.Combine(Documents, "blueprints");

    /// <summary>Curated visual-gate baselines (subset of renders).</summary>
    public static string PreviewDirectory => CalypsoInputs.Preview;

    public static string RendersExportsDirectory => RendersDirectory;
}
