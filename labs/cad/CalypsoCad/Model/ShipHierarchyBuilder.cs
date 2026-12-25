using System.Text.Json;
using Novolis.Cad.Primitives;

namespace CalypsoCad.Model;

/// <summary>
/// Builds the canonical ownership tree and attaches leaf assemblies under system groups.
/// Does not invent geometry — only semantic ownership links.
/// </summary>
internal static class ShipHierarchyBuilder
{
    public static void EnsureCanonicalHierarchy(ShipPartRegistry registry, CadDocument? doc = null)
    {
        ArgumentNullException.ThrowIfNull(registry);

        EnsureOrg(registry, ShipHierarchyIds.ShipRoot, CadSystem.Organization, CadAssemblyKind.ShipRoot,
            "Calypso", parent: null);

        EnsureOrg(registry, ShipHierarchyIds.ReferenceGeometry, CadSystem.Reference, CadAssemblyKind.ReferenceGeometry,
            "Reference geometry", ShipHierarchyIds.ShipRoot);
        EnsureOrg(registry, ShipHierarchyIds.HullLoft, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Hull loft", ShipHierarchyIds.ReferenceGeometry);
        EnsureOrg(registry, ShipHierarchyIds.StructuralStations, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Structural stations", ShipHierarchyIds.ReferenceGeometry);
        EnsureOrg(registry, ShipHierarchyIds.DeckElevations, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Deck elevations", ShipHierarchyIds.ReferenceGeometry);
        EnsureOrg(registry, ShipHierarchyIds.ClearanceVolumes, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Clearance volumes", ShipHierarchyIds.ReferenceGeometry);

        EnsureOrg(registry, ShipHierarchyIds.PhysicalStructure, CadSystem.Organization, CadAssemblyKind.PhysicalStructure,
            "Physical structure", ShipHierarchyIds.ShipRoot);

        EnsureOrg(registry, ShipHierarchyIds.Hull, CadSystem.Hull, CadAssemblyKind.SystemGroup,
            "Hull", ShipHierarchyIds.PhysicalStructure);
        EnsureOrg(registry, ShipHierarchyIds.PressureHullShell, CadSystem.Hull, CadAssemblyKind.SystemGroup,
            "Pressure hull shell", ShipHierarchyIds.Hull);
        EnsureOrg(registry, ShipHierarchyIds.KnuckleStringers, CadSystem.Hull, CadAssemblyKind.SystemGroup,
            "Knuckle stringers", ShipHierarchyIds.Hull);
        EnsureOrg(registry, ShipHierarchyIds.ShellStiffeners, CadSystem.Hull, CadAssemblyKind.SystemGroup,
            "Additional shell stiffeners", ShipHierarchyIds.Hull);

        EnsureOrg(registry, ShipHierarchyIds.Transverse, CadSystem.Transverse, CadAssemblyKind.SystemGroup,
            "Transverse structure", ShipHierarchyIds.PhysicalStructure);
        EnsureOrg(registry, ShipHierarchyIds.RingFrames, CadSystem.Transverse, CadAssemblyKind.SystemGroup,
            "Ring frames", ShipHierarchyIds.Transverse);
        EnsureOrg(registry, ShipHierarchyIds.HeavyBulkheads, CadSystem.Transverse, CadAssemblyKind.SystemGroup,
            "Heavy bulkheads", ShipHierarchyIds.Transverse);

        EnsureOrg(registry, ShipHierarchyIds.Longitudinal, CadSystem.Longitudinal, CadAssemblyKind.SystemGroup,
            "Longitudinal structure", ShipHierarchyIds.PhysicalStructure);
        EnsureOrg(registry, ShipHierarchyIds.PrimaryHullGirders, CadSystem.Longitudinal, CadAssemblyKind.SystemGroup,
            "Primary hull girders", ShipHierarchyIds.Longitudinal);
        EnsureOrg(registry, ShipHierarchyIds.ThrustStructure, CadSystem.Longitudinal, CadAssemblyKind.SystemGroup,
            "Propulsion thrust structure", ShipHierarchyIds.Longitudinal);

        EnsureOrg(registry, ShipHierarchyIds.DeckStructure, CadSystem.Deck, CadAssemblyKind.SystemGroup,
            "Deck structure", ShipHierarchyIds.PhysicalStructure);
        EnsureOrg(registry, ShipHierarchyIds.DeckM1, CadSystem.Deck, CadAssemblyKind.SystemGroup,
            "Deck -1", ShipHierarchyIds.DeckStructure);
        EnsureOrg(registry, ShipHierarchyIds.Deck0, CadSystem.Deck, CadAssemblyKind.SystemGroup,
            "Deck 0", ShipHierarchyIds.DeckStructure);
        EnsureOrg(registry, ShipHierarchyIds.DeckP1, CadSystem.Deck, CadAssemblyKind.SystemGroup,
            "Deck +1", ShipHierarchyIds.DeckStructure);

        EnsureOrg(registry, ShipHierarchyIds.AccessGroup, CadSystem.Organization, CadAssemblyKind.SystemGroup,
            "Access and closures", ShipHierarchyIds.ShipRoot);
        EnsureOrg(registry, ShipHierarchyIds.Closures, CadSystem.Closures, CadAssemblyKind.SystemGroup,
            "Hatches, doors and airlocks", ShipHierarchyIds.AccessGroup);
        EnsureOrg(registry, ShipHierarchyIds.SystemsGroup, CadSystem.Organization, CadAssemblyKind.SystemGroup,
            "Engineering systems", ShipHierarchyIds.ShipRoot);
        EnsureOrg(registry, ShipHierarchyIds.Machinery, CadSystem.Machinery, CadAssemblyKind.SystemGroup,
            "Machinery and equipment", ShipHierarchyIds.SystemsGroup);
        EnsureOrg(registry, ShipHierarchyIds.HabitabilityGroup, CadSystem.Organization, CadAssemblyKind.SystemGroup,
            "Habitability and interior", ShipHierarchyIds.ShipRoot);
        EnsureOrg(registry, ShipHierarchyIds.Interior, CadSystem.Interior, CadAssemblyKind.SystemGroup,
            "Interior fit-out", ShipHierarchyIds.HabitabilityGroup);
        EnsureOrg(registry, ShipHierarchyIds.CompartmentEnvelopes, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Compartments and spaces", ShipHierarchyIds.Interior);
        EnsureOrg(registry, ShipHierarchyIds.SpacesDeckM1, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Deck -1 spaces", ShipHierarchyIds.CompartmentEnvelopes);
        EnsureOrg(registry, ShipHierarchyIds.SpacesDeck0, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Deck 0 spaces", ShipHierarchyIds.CompartmentEnvelopes);
        EnsureOrg(registry, ShipHierarchyIds.SpacesDeckP1, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Deck +1 spaces", ShipHierarchyIds.CompartmentEnvelopes);
        EnsureOrg(registry, ShipHierarchyIds.SpacesVertical, CadSystem.Reference, CadAssemblyKind.SystemGroup,
            "Full-height volumes (ENG / HOLD)", ShipHierarchyIds.CompartmentEnvelopes);
        EnsureOrg(registry, ShipHierarchyIds.Partitions, CadSystem.Interior, CadAssemblyKind.PartitionGroup,
            "Partitions", ShipHierarchyIds.Interior);
        EnsureOrg(registry, ShipHierarchyIds.Furniture, CadSystem.Interior, CadAssemblyKind.OutfitGroup,
            "Furniture and fixtures", ShipHierarchyIds.Interior);

        EnsureOrg(registry, ShipHierarchyIds.CargoGroup, CadSystem.Organization, CadAssemblyKind.SystemGroup,
            "Cargo and logistics", ShipHierarchyIds.ShipRoot);
        EnsureOrg(registry, ShipHierarchyIds.CargoSystems, CadSystem.Cargo, CadAssemblyKind.SystemGroup,
            "Cargo systems and hatch gear", ShipHierarchyIds.CargoGroup);
        EnsureOrg(registry, ShipHierarchyIds.LoadedCargo, CadSystem.Cargo, CadAssemblyKind.CargoStack,
            "C40 hold cargo · 1 deep × 5 abreast × 3 high", ShipHierarchyIds.CargoGroup);

        EnsureOrg(registry, ShipHierarchyIds.Diagnostics, CadSystem.Diagnostics, CadAssemblyKind.DiagnosticsGroup,
            "Diagnostics", ShipHierarchyIds.ShipRoot);

        AttachLeafAssemblies(registry);
        RegisterDocumentReferences(registry, doc);
        RegisterUnclassifiedBucket(registry);
    }

    public static ShipExplorerNode BuildExplorerTree(ShipPartRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        EnsureCanonicalHierarchy(registry);

        var rootId = AssemblyId.Of(ShipHierarchyIds.ShipRoot);
        return BuildAssemblyNode(registry, rootId);
    }

    private static ShipExplorerNode BuildAssemblyNode(ShipPartRegistry registry, AssemblyId id)
    {
        registry.TryGetAssembly(id, out var asm);
        var node = new ShipExplorerNode
        {
            Id = id.Value,
            Title = asm?.DisplayName ?? id.Value,
            Kind = string.Equals(id.Value, ShipHierarchyIds.ShipRoot, StringComparison.OrdinalIgnoreCase)
                ? ShipExplorerNodeKind.Root
                : string.Equals(id.Value, ShipHierarchyIds.Diagnostics, StringComparison.OrdinalIgnoreCase)
                    ? ShipExplorerNodeKind.Diagnostics
                    : ShipExplorerNodeKind.Assembly,
            AssemblyId = id,
        };

        foreach (var child in registry.ChildAssemblies(id)
                     .OrderBy(c => AssemblyOrder(id.Value, c.Id.Value))
                     .ThenBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase))
            node.Children.Add(BuildAssemblyNode(registry, child.Id));

        foreach (var part in registry.PartsOf(id).OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            node.Children.Add(new ShipExplorerNode
            {
                Id = part.Id.Value,
                Title = part.DisplayName,
                Kind = ShipExplorerNodeKind.Part,
                PartId = part.Id,
                AssemblyId = part.Assembly,
            });
        }

        // References are allowed under any semantic reference/functional
        // branch.  The old hard-coded allow-list left deck spaces invisible in
        // the Explorer even though they were present in the document.
        foreach (var r in registry.References
                     .Where(r => r.ParentAssemblyId is { } p
                                 && string.Equals(p.Value, id.Value, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(r => ReferenceOrder(r))
                     .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            node.Children.Add(new ShipExplorerNode
            {
                Id = r.Id,
                Title = r.DisplayName,
                Kind = ShipExplorerNodeKind.Reference,
                ReferenceId = r.Id,
                AssemblyId = r.ParentAssemblyId,
            });
        }

        return node;
    }

    private static int AssemblyOrder(string parentId, string childId)
    {
        if (string.Equals(parentId, ShipHierarchyIds.ShipRoot, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.ReferenceGeometry => 10,
                ShipHierarchyIds.PhysicalStructure => 20,
                ShipHierarchyIds.AccessGroup => 30,
                ShipHierarchyIds.SystemsGroup => 40,
                ShipHierarchyIds.HabitabilityGroup => 50,
                ShipHierarchyIds.CargoGroup => 60,
                ShipHierarchyIds.Diagnostics => 90,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.PhysicalStructure, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.Hull => 10,
                ShipHierarchyIds.Transverse => 20,
                ShipHierarchyIds.Longitudinal => 30,
                ShipHierarchyIds.DeckStructure => 40,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.Hull, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.PressureHullShell => 10,
                ShipHierarchyIds.KnuckleStringers => 20,
                ShipHierarchyIds.ShellStiffeners => 30,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.Transverse, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.HeavyBulkheads => 10,
                ShipHierarchyIds.RingFrames => 20,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.Longitudinal, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.PrimaryHullGirders => 10,
                ShipHierarchyIds.ThrustStructure => 20,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.DeckStructure, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.DeckM1 => 10,
                ShipHierarchyIds.Deck0 => 20,
                ShipHierarchyIds.DeckP1 => 30,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.ReferenceGeometry, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.HullLoft => 10,
                ShipHierarchyIds.StructuralStations => 20,
                ShipHierarchyIds.DeckElevations => 30,
                ShipHierarchyIds.ClearanceVolumes => 40,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.AccessGroup, StringComparison.OrdinalIgnoreCase))
            return string.Equals(childId, ShipHierarchyIds.Closures, StringComparison.OrdinalIgnoreCase) ? 10 : 80;

        if (string.Equals(parentId, ShipHierarchyIds.SystemsGroup, StringComparison.OrdinalIgnoreCase))
            return string.Equals(childId, ShipHierarchyIds.Machinery, StringComparison.OrdinalIgnoreCase) ? 10 : 80;

        if (string.Equals(parentId, ShipHierarchyIds.HabitabilityGroup, StringComparison.OrdinalIgnoreCase))
            return string.Equals(childId, ShipHierarchyIds.Interior, StringComparison.OrdinalIgnoreCase) ? 10 : 80;

        if (string.Equals(parentId, ShipHierarchyIds.Interior, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.CompartmentEnvelopes => 10,
                ShipHierarchyIds.Partitions => 20,
                ShipHierarchyIds.Furniture => 30,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.CompartmentEnvelopes, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.SpacesDeckM1 => 10,
                ShipHierarchyIds.SpacesDeck0 => 20,
                ShipHierarchyIds.SpacesDeckP1 => 30,
                ShipHierarchyIds.SpacesVertical => 40,
                _ => 80,
            };
        }

        if (string.Equals(parentId, ShipHierarchyIds.CargoGroup, StringComparison.OrdinalIgnoreCase))
        {
            return childId switch
            {
                ShipHierarchyIds.CargoSystems => 10,
                ShipHierarchyIds.LoadedCargo => 20,
                _ => 80,
            };
        }

        return 50;
    }

    private static int ReferenceOrder(CadReferenceObject reference)
    {
        if (reference.Kind == CadReferenceKind.CompartmentEnvelope)
        {
            return reference.CompartmentId?.ToUpperInvariant() switch
            {
                "BRIDGE" => 10,
                "ACCESS" => 20,
                "CORR_P" or "CORR_S" => 30,
                "CROSSING" => 40,
                "STAIRS_P" or "ELEV_S" => 50,
                "CREW_1" or "CREW_2" or "CREW_3" or "CREW_4" or "CREW_5" => 60,
                "PAX_1" or "PAX_2" or "PAX_3" or "PAX_4" or "PAX_5" => 70,
                "GALLEY" or "INFIRMARY" or "LOUNGE" or "STORE_P1" => 80,
                "AIRLOCK_A_PORT" or "AIRLOCK_A_STBD" or "AIRLOCK_B_PORT" or "AIRLOCK_B_STBD" => 90,
                "FUEL" or "UTILITY_M1" => 100,
                "ENG" or "HOLD" => 110,
                _ => 120,
            };
        }

        return reference.Kind switch
        {
            CadReferenceKind.HullLoft => 10,
            CadReferenceKind.OuterMoldedLine => 20,
            CadReferenceKind.InnerMoldedLine => 30,
            CadReferenceKind.DeckElevation => 40,
            _ => 100,
        };
    }

    private static void AttachLeafAssemblies(ShipPartRegistry registry)
    {
        foreach (var asm in registry.Assemblies.ToList())
        {
            if (IsOrganizational(asm.Kind))
                continue;

            var parent = ResolveParent(asm);
            // Re-home legacy snapshots as well as newly generated leaves.  A
            // semantic hierarchy migration must not leave old parent links in
            // place merely because they were serialized by an earlier build.
            if (asm.ParentAssemblyId is null
                || !string.Equals(asm.ParentAssemblyId.Value.Value, parent, StringComparison.OrdinalIgnoreCase))
                registry.RegisterAssembly(asm with { ParentAssemblyId = AssemblyId.Of(parent) });
        }
    }

    private static string ResolveParent(CadAssembly asm)
    {
        if (asm.Kind == CadAssemblyKind.HullKnuckleStringer
            || asm.Id.Value.StartsWith("knuckle-v", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.KnuckleStringers;

        if (asm.Kind is CadAssemblyKind.SolidBulkhead or CadAssemblyKind.PressureBulkhead or CadAssemblyKind.RingBulkhead
            || asm.Id.Value.StartsWith("BH-", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.HeavyBulkheads;

        if (asm.Kind is CadAssemblyKind.OrdinaryRingFrame or CadAssemblyKind.DeepWebRingFrame
                or CadAssemblyKind.ReinforcedRingFrame
            || asm.Id.Value.StartsWith("FRAME-", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.RingFrames;

        if (asm.Id.Value.StartsWith("deck-dkm1", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.StartsWith("cargo-floor-", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.DeckM1;
        if (asm.Id.Value.StartsWith("deck-dk0", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.Contains("-dk0", StringComparison.OrdinalIgnoreCase)
               && asm.System == CadSystem.Deck)
            return ShipHierarchyIds.Deck0;
        if (asm.Id.Value.StartsWith("deck-dk1", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.Contains("-dk1", StringComparison.OrdinalIgnoreCase)
               && asm.System == CadSystem.Deck)
            return ShipHierarchyIds.DeckP1;

        if (asm.Kind == CadAssemblyKind.DeckBay
            || asm.Id.Value.StartsWith("deck-", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.DeckStructure;

        if (asm.Id.Value.StartsWith("primary-keel", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.StartsWith("girder-keel", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.StartsWith("girder-port", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.StartsWith("girder-stbd", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.PrimaryHullGirders;
        if (asm.Id.Value.StartsWith("thrust-spine", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.StartsWith("coaming", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.StartsWith("ramp", StringComparison.OrdinalIgnoreCase)
            || (asm.Kind == CadAssemblyKind.LongitudinalRun && asm.System == CadSystem.Longitudinal))
            return ShipHierarchyIds.ThrustStructure;

        if (asm.System == CadSystem.Hull
            || asm.Id.Value.Contains("shell", StringComparison.OrdinalIgnoreCase)
            || asm.Id.Value.Contains("plating", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.PressureHullShell;

        if (asm.System == CadSystem.Closures)
            return ShipHierarchyIds.Closures;
        if (asm.System == CadSystem.Interior)
        {
            if (asm.Kind == CadAssemblyKind.PartitionGroup
                || asm.Id.Value.Contains("partition", StringComparison.OrdinalIgnoreCase)
                || asm.Id.Value.Contains("bulkhead", StringComparison.OrdinalIgnoreCase))
                return ShipHierarchyIds.Partitions;
            if (asm.Kind == CadAssemblyKind.OutfitGroup
                || asm.Id.Value.Contains("furniture", StringComparison.OrdinalIgnoreCase)
                || asm.Id.Value.Contains("outfit", StringComparison.OrdinalIgnoreCase))
                return ShipHierarchyIds.Furniture;
            return ShipHierarchyIds.Interior;
        }
        if (asm.System == CadSystem.Cargo)
        {
            return asm.Kind == CadAssemblyKind.CargoStack
                   || asm.Id.Value.Contains("c40", StringComparison.OrdinalIgnoreCase)
                   || asm.Id.Value.Contains("loaded", StringComparison.OrdinalIgnoreCase)
                ? ShipHierarchyIds.LoadedCargo
                : ShipHierarchyIds.CargoSystems;
        }
        if (asm.System == CadSystem.Machinery)
            return ShipHierarchyIds.Machinery;
        if (asm.System == CadSystem.Longitudinal)
            return ShipHierarchyIds.Longitudinal;
        if (asm.System == CadSystem.Transverse)
            return ShipHierarchyIds.Transverse;
        if (asm.System == CadSystem.Deck)
            return ShipHierarchyIds.DeckStructure;

        return ShipHierarchyIds.Diagnostics;
    }

    private static bool IsOrganizational(CadAssemblyKind kind) =>
        kind is CadAssemblyKind.ShipRoot or CadAssemblyKind.ReferenceGeometry
            or CadAssemblyKind.PhysicalStructure or CadAssemblyKind.SystemGroup
            or CadAssemblyKind.DiagnosticsGroup or CadAssemblyKind.PartitionGroup
            or CadAssemblyKind.OutfitGroup or CadAssemblyKind.CargoStack;

    private static void EnsureOrg(
        ShipPartRegistry registry,
        string id,
        CadSystem system,
        CadAssemblyKind kind,
        string displayName,
        string? parent)
    {
        registry.RegisterAssembly(new CadAssembly(
            AssemblyId.Of(id),
            system,
            displayName,
            Kind: kind,
            ParentAssemblyId: parent is null ? null : AssemblyId.Of(parent)));
    }

    private static void RegisterDocumentReferences(ShipPartRegistry registry, CadDocument? doc)
    {
        if (doc?.Properties is null)
            return;

        if (doc.Properties.ContainsKey("hullLoft"))
        {
            registry.RegisterReference(new CadReferenceObject(
                "ref-hull-loft",
                CadReferenceKind.HullLoft,
                "Hull loft (lock authority)",
                AssemblyId.Of(ShipHierarchyIds.HullLoft)));
            registry.RegisterReference(new CadReferenceObject(
                "ref-oml",
                CadReferenceKind.OuterMoldedLine,
                "Outer molded line (OML)",
                AssemblyId.Of(ShipHierarchyIds.HullLoft)));
            registry.RegisterReference(new CadReferenceObject(
                "ref-iml",
                CadReferenceKind.InnerMoldedLine,
                "Inner molded line (IML)",
                AssemblyId.Of(ShipHierarchyIds.HullLoft)));
            registry.RegisterReference(new CadReferenceObject(
                "ref-oml-edge-guide",
                CadReferenceKind.RenderingGuide,
                "OML edge guide",
                AssemblyId.Of(ShipHierarchyIds.HullLoft)));
        }

        if (doc.Properties.TryGetValue("decks", out var decksEl)
            && decksEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in decksEl.EnumerateObject())
            {
                registry.RegisterReference(new CadReferenceObject(
                    $"ref-deck-elev-{prop.Name}",
                    CadReferenceKind.DeckElevation,
                    $"Deck elevation · {prop.Name}",
                    AssemblyId.Of(ShipHierarchyIds.DeckElevations),
                    DeckUp: prop.Value.ValueKind == JsonValueKind.Number ? prop.Value.GetSingle() : null));
            }
        }

        foreach (var space in doc.Entities ?? [])
        {
            if (!string.Equals(space.Kind, "space", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(space.Name))
                continue;

            var parent = SpaceParent(space);
            registry.RegisterReference(new CadReferenceObject(
                $"ref-space-{space.Name}",
                CadReferenceKind.CompartmentEnvelope,
                SpaceTitle(space.Name, space.Level, parent),
                AssemblyId.Of(parent),
                EntityId: space.Id,
                DeckUp: space.Level,
                CompartmentId: space.Name));
        }
    }

    private static string SpaceParent(CadEntity space)
    {
        if (space.Properties is { } props
            && props.TryGetValue("volumeScope", out var scope)
            && scope.ValueKind == JsonValueKind.String
            && string.Equals(scope.GetString(), "vertical", StringComparison.OrdinalIgnoreCase))
            return ShipHierarchyIds.SpacesVertical;

        return space.Level switch
        {
            -1 => ShipHierarchyIds.SpacesDeckM1,
            1 => ShipHierarchyIds.SpacesDeckP1,
            _ => ShipHierarchyIds.SpacesDeck0,
        };
    }

    private static string SpaceTitle(string name, int deck, string parent)
    {
        var label = name.ToUpperInvariant() switch
        {
            "BRIDGE" => "Bridge",
            "ACCESS" => "Access vestibule",
            "CORR_P" => "Port corridor",
            "CORR_S" => "Starboard corridor",
            "CROSSING" => "Crossing / transverse passage",
            "STAIRS_P" => "Port stairs",
            "ELEV_S" => "Service lift",
            "GALLEY" => "Galley",
            "INFIRMARY" => "Infirmary",
            "LOUNGE" => "Passenger lounge",
            "STORE_P1" => "Passenger stores",
            "FUEL" => "Fuel service room",
            "UTILITY_M1" => "Lower utility room",
            "ENG" => "Engineering volume",
            "HOLD" => "C40 cargo hold",
            _ when name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
                => $"Crew cabin {name[5..]}",
            _ when name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase)
                => $"Passenger cabin {name[4..]}",
            _ when name.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase)
                => $"Airlock A · {name[10..].ToUpperInvariant()}",
            _ when name.StartsWith("AIRLOCK_B_", StringComparison.OrdinalIgnoreCase)
                => $"Airlock B · {name[10..].ToUpperInvariant()}",
            _ => name,
        };

        var deckLabel = parent == ShipHierarchyIds.SpacesVertical
            ? "VERTICAL"
            : deck switch
            {
                -1 => "DK−1",
                1 => "DK+1",
                _ => "DK0",
            };
        return $"{label} [{deckLabel}] · {name}";
    }

    private static void RegisterUnclassifiedBucket(ShipPartRegistry registry)
    {
        foreach (var name in registry.Unclassified)
        {
            registry.RegisterReference(new CadReferenceObject(
                $"diag-unclassified-{name}",
                CadReferenceKind.Other,
                $"Unclassified · {name}",
                AssemblyId.Of(ShipHierarchyIds.Diagnostics)));
        }
    }
}
