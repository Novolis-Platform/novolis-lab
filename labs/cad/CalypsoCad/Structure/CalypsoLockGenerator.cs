using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using CalypsoCad.Blueprints;
using CalypsoCad.Fabrication;
using Novolis.Cad.Primitives;
using Novolis.Ship.Primitives;
using Novolis.Ship.Structure;

namespace CalypsoCad.Structure;

/// <summary>
/// Manifest-driven Calypso freighter from CAL-INT-GA-001.json.
/// Emits spaces/walls/openings, vacuum-assisted D3 hatches, L-airlocks, 5 cabins, structure BOM/mass.
/// </summary>
internal static partial class CalypsoLockGenerator
{
    public const float DeckSpacing = 4f;
    public const float WallThickness = 0.15f;
    private enum BoundaryAxis
    {
        X,
        Z,
    }
    /// <summary>OML plate thickness (manufacturer CAL-HULL-CAD-001 / lock T_SHELL).</summary>
    public const float TShell = 0.008f;
    public const float TShellPublic = TShell;

    internal sealed record LockAuthoritySnapshot(
        string Revision,
        float Loa,
        float Beam,
        float Oah,
        float DeckM1,
        float DeckD0,
        float DeckD1,
        float RoomHeight,
        float ForwardServiceEnd,
        float HoldFore,
        float HoldAft,
        float CorridorZ0,
        float CorridorZ1,
        float CorridorWidth,
        float FrameBay,
        float C40Length,
        float C40Width,
        float C40Height,
        float C40Cell,
        int C40Columns,
        int C40Tiers,
        string SourcePath)
    {
        public float HoldClearLength => MathF.Max(0f, HoldAft - HoldFore);

        public int BaselineC40Count => C40Columns * C40Tiers;
    }

    internal sealed record FunctionalSystemsSnapshot(
        bool Valid,
        string Detail,
        int NominalCrew,
        int MaxPersons,
        int MissionDays,
        float CabinPressureKPa,
        float DesignDeltaPressureKPa,
        float ContinuousPowerKW,
        float PeakPowerKW,
        float HeatRejectionKW,
        int MainEngineCount,
        int RcsClusterCount,
        int RadiatorPanelCount,
        int FlightComputerCount,
        int BatteryCount,
        int DockingPortCount)
    {
        public static FunctionalSystemsSnapshot Missing(string detail) =>
            new(false, detail, 0, 0, 0, 0f, 0f, 0f, 0f, 0f, 0, 0, 0, 0, 0, 0);
    }

    internal sealed record BoundaryIntegritySnapshot(
        bool Valid,
        string Detail,
        int ClosureCount,
        int PenetrationCount,
        IReadOnlyList<string> ClosureIds,
        IReadOnlyList<string> PenetrationIds)
    {
        public static BoundaryIntegritySnapshot Missing(string detail) =>
            new(false, detail, 0, 0, [], []);
    }

    private static (float Z, float Beam, float H)[] ActiveStations = [];

    /// <summary>
    /// Vertical spine = OAH mid (lock envelope). Loft halfHeight tapers the section about this
    /// mid — never mid=height/2 from keel (that sinks bow BH toward the keel).
    /// </summary>
    private static float ActiveOahMid;
    private static float ActiveChamfer;

    private static readonly Guid ShapeHullExt = Guid.Parse("e0000000-0000-4000-8000-000000000001");
    private static readonly Guid ShapeHullInt = Guid.Parse("e0000000-0000-4000-8000-000000000002");
    private static readonly Guid ShapeCorridor = Guid.Parse("e0000000-0000-4000-8000-000000000003");
    private static readonly Guid ShapeCargo = Guid.Parse("e0000000-0000-4000-8000-000000000004");
    private static readonly Guid ShapeHab = Guid.Parse("e0000000-0000-4000-8000-000000000005");
    private static readonly Guid ShapeEng = Guid.Parse("e0000000-0000-4000-8000-000000000006");
    private static readonly Guid ShapeUtil = Guid.Parse("e0000000-0000-4000-8000-000000000007");
    private static readonly Guid ShapeBridge = Guid.Parse("e0000000-0000-4000-8000-000000000008");
    private static readonly Guid ShapeLining = Guid.Parse("e0000000-0000-4000-8000-000000000009");

    private static readonly Guid LayerHull = Guid.Parse("d1000000-0000-4000-8000-000000000001");
    private static readonly Guid LayerWall = Guid.Parse("d1000000-0000-4000-8000-000000000002");
    private static readonly Guid LayerDoor = Guid.Parse("d1000000-0000-4000-8000-000000000003");
    private static readonly Guid LayerCorr = Guid.Parse("d1000000-0000-4000-8000-000000000004");
    private static readonly Guid LayerCargo = Guid.Parse("d1000000-0000-4000-8000-000000000005");
    private static readonly Guid LayerHab = Guid.Parse("d1000000-0000-4000-8000-000000000006");
    private static readonly Guid LayerEng = Guid.Parse("d1000000-0000-4000-8000-000000000007");
    private static readonly Guid LayerUtil = Guid.Parse("d1000000-0000-4000-8000-000000000008");
    private static readonly Guid LayerBridge = Guid.Parse("d1000000-0000-4000-8000-000000000009");
    private static readonly Guid LayerStruct = Guid.Parse("d1000000-0000-4000-8000-00000000000a");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string DefaultOutputDirectory => CalypsoCad.Session.CalypsoInputs.Output;

    internal static LockAuthoritySnapshot ReadAuthority()
    {
        var lockDoc = LoadLock();
        var env = lockDoc.Envelope
                   ?? throw new InvalidOperationException("Lock missing envelope");
        var hold = lockDoc.Compartments?.FirstOrDefault(c =>
            string.Equals(c.Id, "HOLD", StringComparison.OrdinalIgnoreCase))
                   ?? throw new InvalidOperationException("Lock missing HOLD compartment");
        var corridors = (lockDoc.Compartments ?? [])
            .Where(c => c.Id is not null
                        && (c.Id.StartsWith("CORR_", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (corridors.Count == 0)
            throw new InvalidOperationException("Lock missing CORR_P/CORR_S compartments");

        var c40 = lockDoc.Exterior?.C40
                   ?? throw new InvalidOperationException("Lock missing exterior.c40 cargo layout");
        var decks = lockDoc.Decks
                    ?? throw new InvalidOperationException("Lock missing decks definition");
        var frames = lockDoc.Frames
                     ?? throw new InvalidOperationException("Lock missing frames definition");
        var circ = lockDoc.Circulation
                    ?? throw new InvalidOperationException("Lock missing circulation definition");
        var forwardServiceEnd = new[] { "BRIDGE", "ACCESS", "CROSSING" }
            .Select(id => (float)RequiredCompartment(lockDoc, id).Z1)
            .Max();
        RequirePositive(c40.L, "exterior.c40.L");
        RequirePositive(c40.W, "exterior.c40.W");
        RequirePositive(c40.H, "exterior.c40.H");
        RequirePositive(c40.Cell, "exterior.c40.cell");
        if (c40.Depth != 1)
            throw new InvalidOperationException("Lock exterior.c40 depth must be exactly 1 (one-deep)");
        if (c40.Cols <= 0 || c40.Tiers <= 0)
            throw new InvalidOperationException("Lock exterior.c40 cols/tiers must be positive");
        RequirePositive(frames.BayM, "frames.bayM");
        RequirePositive(circ.CorrW, "circulation.CORR_W");

        return new LockAuthoritySnapshot(
            string.IsNullOrWhiteSpace(lockDoc.Rev) ? "I" : lockDoc.Rev!,
            RequirePositive(env.Loa, "envelope.LOA"),
            RequirePositive(env.Beam, "envelope.BEAM"),
            RequirePositive(env.Oah, "envelope.OAH"),
            RequirePositive(decks.M1, "decks.m1"),
            RequirePositive(decks.D0, "decks.d0"),
            RequirePositive(decks.D1, "decks.d1"),
            RequirePositive(decks.RoomH, "decks.roomH"),
            forwardServiceEnd,
            (float)hold.Z0,
            (float)hold.Z1,
            corridors.Min(c => (float)c.Z0),
            corridors.Max(c => (float)c.Z1),
            (float)circ.CorrW,
            (float)frames.BayM,
            (float)c40.L,
            (float)c40.W,
            (float)c40.H,
            (float)c40.Cell,
            c40.Cols,
            c40.Tiers,
            GetLockPath());
    }

    internal static FunctionalSystemsSnapshot ReadFunctionalSystems()
    {
        var lockDoc = LoadLock();
        var missing = new List<string>();
        var basis = lockDoc.DesignBasis;
        var systems = lockDoc.Systems;
        var operations = lockDoc.Operations;
        if (basis is null)
            missing.Add("designBasis");
        if (systems is null)
            missing.Add("systems");
        if (operations is null)
            missing.Add("operations");
        if (basis is null || systems is null || operations is null)
            return FunctionalSystemsSnapshot.Missing($"missing lock sections: {string.Join(", ", missing)}");

        var propulsion = systems.Propulsion;
        var power = systems.Power;
        var thermal = systems.Thermal;
        var lifeSupport = systems.LifeSupport;
        var avionics = systems.Avionics;
        var docking = systems.Docking;
        if (propulsion?.Main is null)
            missing.Add("systems.propulsion.main");
        if (propulsion?.Rcs is null)
            missing.Add("systems.propulsion.rcs");
        if (propulsion?.Propellant is null)
            missing.Add("systems.propulsion.propellant");
        if (power is null)
            missing.Add("systems.power");
        if (thermal is null)
            missing.Add("systems.thermal");
        if (lifeSupport is null)
            missing.Add("systems.lifeSupport");
        if (avionics is null)
            missing.Add("systems.avionics");
        if (Session.CalypsoInputs.UsesArr002 ? docking?.Collar is not null || docking?.SidePorts is not ["D3-P", "D3-S"] : docking?.Collar is null)
            missing.Add("systems.docking.collar");
        if (thermal is not null && (thermal.PanelMounts?.Count ?? 0) < 2)
            missing.Add("systems.thermal.panelMounts[2]");
        if (propulsion?.Rcs is not null && (propulsion.Rcs.Mounts?.Count ?? 0) < 4)
            missing.Add("systems.propulsion.rcs.mounts[4]");
        if (basis.LoadCases is null || basis.LoadCases.Count < 4)
            missing.Add("designBasis.loadCases[4]");
        if (operations.FlightModes is null || operations.FlightModes.Count < 4)
            missing.Add("operations.flightModes[4]");
        if (operations.MissionProfiles is null || operations.MissionProfiles.Count < 2)
            missing.Add("operations.missionProfiles[2]");

        var validNumbers = basis.NominalCrew > 0
                           && basis.MaxPersons >= basis.NominalCrew
                           && basis.MissionDays > 0
                           && basis.CabinPressureKPa > 0
                           && basis.DesignDeltaPressureKPa > 0
                           && basis.ContinuousPowerKW > 0
                           && basis.PeakPowerKW >= basis.ContinuousPowerKW
                           && basis.HeatRejectionKW > 0
                           && lifeSupport?.PressureKPa > 0
                           && lifeSupport.MaxPersons >= lifeSupport.Crew
                           && lifeSupport.Days > 0
                           && power?.ContinuousKW >= basis.ContinuousPowerKW
                           && power.PeakKW >= power.ContinuousKW
                           && thermal?.RejectKW >= basis.HeatRejectionKW
                           && propulsion?.Main?.Count >= 2
                           && propulsion.Main.ThrustEachKN > 0
                           && propulsion?.Rcs?.ClusterCount >= 4
                           && avionics?.FlightComputers >= 3
                           && power?.BatteryCount >= 2
                           && (Session.CalypsoInputs.UsesArr002 ? docking?.ForwardPorts == 0 : docking?.ForwardPorts >= 1)
                           && operations.TurnaroundDays > 0;
        if (!validNumbers)
            missing.Add("invalid functional design-basis values");

        if (missing.Count > 0)
            return FunctionalSystemsSnapshot.Missing(string.Join(", ", missing));

        return new FunctionalSystemsSnapshot(
            true,
            "design basis and subsystem records present",
            basis.NominalCrew,
            basis.MaxPersons,
            basis.MissionDays,
            (float)basis.CabinPressureKPa,
            (float)basis.DesignDeltaPressureKPa,
            (float)basis.ContinuousPowerKW,
            (float)basis.PeakPowerKW,
            (float)basis.HeatRejectionKW,
            propulsion!.Main!.Count,
            propulsion.Rcs!.ClusterCount,
            thermal!.PanelMounts!.Count,
            avionics!.FlightComputers,
            power!.BatteryCount,
            Session.CalypsoInputs.UsesArr002 ? docking!.SidePorts.Length : docking!.ForwardPorts);
    }

    internal static BoundaryIntegritySnapshot ReadBoundaryIntegrity()
    {
        var lockDoc = LoadLock();
        var integrity = lockDoc.BoundaryIntegrity;
        if (integrity is null)
            return BoundaryIntegritySnapshot.Missing("missing boundaryIntegrity lock section");

        var closures = integrity.RatedClosures ?? [];
        var penetrations = integrity.Penetrations ?? [];
        var missing = new List<string>();
        var requiredClosures = Session.CalypsoInputs.UsesArr002 ? new[] { "D3-P", "D3-S", "PROP-SERVICE-PORT", "RADIATOR-PORT", "RADIATOR-STBD", "CARGO-AFT" } : new[] { "DOCK-FWD", "PROP-SERVICE-PORT", "RADIATOR-PORT", "RADIATOR-STBD", "CARGO-AFT" };
        var closureIds = closures
            .Where(c => !string.IsNullOrWhiteSpace(c.Id))
            .Select(c => c.Id!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var penetrationIds = penetrations
            .Where(p => !string.IsNullOrWhiteSpace(p.Id))
            .Select(p => p.Id!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var id in requiredClosures)
        {
            if (!closureIds.Contains(id, StringComparer.OrdinalIgnoreCase))
                missing.Add($"boundaryIntegrity.ratedClosures[{id}]");
        }

        if (closures.Count < requiredClosures.Length)
            missing.Add($"boundaryIntegrity.ratedClosures[{requiredClosures.Length - 1}]");
        if (penetrations.Count < 4)
            missing.Add("boundaryIntegrity.penetrations[4]");
        if (closures.Any(c => string.IsNullOrWhiteSpace(c.Id)
                              || string.IsNullOrWhiteSpace(c.Type)
                              || string.IsNullOrWhiteSpace(c.From)
                              || string.IsNullOrWhiteSpace(c.To)
                              || c.ClearDiameterM <= 0
                              || string.IsNullOrWhiteSpace(c.PressureClass)
                              || string.IsNullOrWhiteSpace(c.NormalState)
                              || string.IsNullOrWhiteSpace(c.Isolation)))
            missing.Add("invalid rated closure record");
        if (penetrations.Any(p => string.IsNullOrWhiteSpace(p.Id)
                                  || string.IsNullOrWhiteSpace(p.From)
                                  || string.IsNullOrWhiteSpace(p.To)
                                  || string.IsNullOrWhiteSpace(p.System)
                                  || string.IsNullOrWhiteSpace(p.Subsystem)
                                  || string.IsNullOrWhiteSpace(p.BoundaryClass)
                                  || string.IsNullOrWhiteSpace(p.Isolation)))
            missing.Add("invalid penetration record");

        return missing.Count == 0
            ? new BoundaryIntegritySnapshot(true, "rated closures and penetrations present", closures.Count, penetrations.Count, closureIds, penetrationIds)
            : new BoundaryIntegritySnapshot(false, string.Join(", ", missing), closures.Count, penetrations.Count, closureIds, penetrationIds);
    }

    internal static IReadOnlyDictionary<string, float> ReadBulkheadStationMap() =>
        BulkheadStationMap(LoadLock());

    internal static IReadOnlyList<float> ReadDeckElevations() =>
        DeckStructureElevations(LoadLock());

    internal static float ReadManufacturerOuterSkinAreaM2()
    {
        foreach (var path in CandidateHullCadPaths())
        {
            if (!File.Exists(path))
                continue;
            var hull = ManufacturerHullDocument.Load(path);
            if (hull.GoldenSkinAreaM2 <= 0f)
                throw new InvalidOperationException(
                    $"Manufacturer hull has no positive massProperties.outerSkinArea_m2: {path}");
            return hull.GoldenSkinAreaM2;
        }

        throw new FileNotFoundException("CAL-HULL-CAD-001.json not found");
    }

    private static float RequirePositive(double value, string name) =>
        value > 0d && double.IsFinite(value)
            ? (float)value
            : throw new InvalidOperationException($"Lock value {name} must be positive");

    private static string GetLockPath() => CalypsoCad.Session.CalypsoInputs.Arrangement;

    public static string Generate(string? outputDirectory = null)
    {
        var dir = outputDirectory ?? DefaultOutputDirectory;
        var stamp = DateTime.UtcNow.ToString("o");
        List<CadEntity>? preservedExterior = null;
        var existingCad = Path.Combine(dir, "calypso.cadjson");
        if (File.Exists(existingCad))
        {
            try
            {
                var prev = JsonSerializer.Deserialize<CadDocument>(File.ReadAllText(existingCad), CadJson.Options);
                preservedExterior = prev?.Entities
                    .Where(IsHandAuthoredExterior)
                    .Select(CloneEntity)
                    .ToList();
            }
            catch
            {
                // Corrupt prior — regenerate.
            }
        }

        var lockDoc = LoadLock();
        var layers = BuildLayers(stamp);
        var shapes = BuildShapes(stamp, lockDoc.Rev);
        var cad = BuildCad(stamp, lockDoc);
        if (preservedExterior is { Count: > 0 })
            cad.Entities.AddRange(preservedExterior);
        CadDocumentBundle.Write(dir, layers, shapes, cad, "calypso");
        if (Session.CalypsoInputs.Ramp) WriteColliders(cad,dir);
        return dir;
    }

    /// <summary>
    /// Two-bay midbody structural proof only (F24–F32). No rooms/outfit/BH walls.
    /// Writes <c>calypso-structural-bay.cadjson</c>.
    /// </summary>
    public static string GenerateStructuralBay(string? outputDirectory = null)
    {
        var dir = outputDirectory ?? DefaultOutputDirectory;
        Directory.CreateDirectory(dir);
        FrameWebPlateRegistry.Clear();
        var lockDoc = LoadLock();
        UseLoftStations(lockDoc);
        var env = lockDoc.Envelope ?? throw new InvalidOperationException("Lock missing envelope");
        var loa = (float)env.Loa;
        var web = lockDoc.Frames?.WebM is > 0 ? (float)lockDoc.Frames.WebM : 0.15f;
        var tPlate = lockDoc.Decks?.TPlate is > 0.02 ? (float)lockDoc.Decks.TPlate : 0.1f;
        var deckUps = DeckStructureElevations(lockDoc);
        var deckUp = deckUps[1];

        var stamp = DateTime.UtcNow.ToString("o");
        var layers = BuildLayers(stamp);
        var shapes = BuildShapes(stamp, lockDoc.Rev);
        var (cad, _, _) = StructuralBayAssembly.Emit(loa, web, tPlate, deckUp);
        CadDocumentBundle.Write(dir, layers, shapes, cad, "calypso-structural-bay");
        return dir;
    }

    /// <summary>
    /// Keep only hand-authored exterior (e.g. acceptance / Draft Studio saves).
    /// Generator-owned manufacturer OML/IML must be rebuilt each regenerate — otherwise an old blob sticks.
    /// </summary>
    private static bool IsHandAuthoredExterior(CadEntity entity)
    {
        if (!IsPreservedExterior(entity))
            return false;
        var name = entity.Name ?? "";
        if (name.Contains("nacelle", StringComparison.OrdinalIgnoreCase)
            || name.Contains("airlock-blister", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("ext-aft-cargo", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("ext-oml", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("ext-hull", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("int-iml", StringComparison.OrdinalIgnoreCase))
            return false;
        // Acceptance probe: only with handAuthored (stripped after the test so it does not stick as a bow blob).
        if (name.StartsWith("ext-user-", StringComparison.OrdinalIgnoreCase))
            return true;
        if (entity.Properties is not null
            && entity.Properties.TryGetValue("handAuthored", out var el)
            && el.ValueKind is JsonValueKind.True)
            return true;
        if (name.StartsWith("ext-acceptance", StringComparison.OrdinalIgnoreCase))
            return false;
        // Draft Studio meshes with exterior=true but not generator names.
        if (string.Equals(entity.Kind, "mesh", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith("ext-oml", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith("ext-hull", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    /// <summary>Exterior-tagged or named exterior entities kept across regenerate.</summary>
    private static bool IsPreservedExterior(CadEntity entity)
    {
        if (entity.Properties is not null
            && entity.Properties.TryGetValue("exterior", out var el)
            && el.ValueKind is JsonValueKind.True)
            return true;
        var name = entity.Name ?? "";
        return name.StartsWith("ext-", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("nacelle-", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool CorridorClearAtFrameSamples(float loa)
    {
        var lockDoc = LoadLock();
        var authority = ReadAuthority();
        var corrW = authority.CorridorWidth;
        var minClear = corrW - 0.12f;
        // Sample the lock-defined CORR spine only (DK-001).
        var corrZ0 = authority.CorridorZ0;
        var corrZ1 = MathF.Min(authority.CorridorZ1, loa - authority.FrameBay);
        for (var z = corrZ0; z <= corrZ1 + 1e-3f; z += authority.FrameBay)
        {
            var gaps = CollectAthwartPassageGaps(lockDoc, z, 0.28f);
            var widest = gaps.Count == 0 ? 0f : gaps.Max(g => g.Y1 - g.Y0);
            if (widest < minClear)
                return false;
        }

        return true;
    }

    internal static (float Thickness, float Up, float KeelTop) RampSection()
    {
        var hold = LoadLock().Hold!;
        if (Session.CalypsoInputs.Crown) return (0,0,hold.KeelTop);
        if (hold.ApronThickness <= 0 || hold.KeelTop <= 0 || hold.ApronUp - hold.ApronThickness/2 <= hold.KeelTop)
            throw new InvalidDataException("Apron slot conflicts with keel");
        return (hold.ApronThickness,hold.ApronUp,hold.KeelTop);
    }

    internal static IEnumerable<(float Z, float Up, float Width, float Height, float X)> SidePortals()
    {
        var doc = LoadLock();
        foreach (var h in doc.Hatches!.Where(h => h.Id!.StartsWith("D3-")))
            yield return ((float)h.Z, (float)h.Up, (float)h.ClearW, (float)h.ClearH, (float)h.Y);
    }

    internal static float HatchCenterX(string id) => (float)LoadLock().Hatches!.Single(h=>h.Id==id).Y;

    private static CalypsoLockDocument LoadLock()
    {
        var path = GetLockPath();
        var json = File.ReadAllText(path);
        var doc = JsonSerializer.Deserialize<CalypsoLockDocument>(json, JsonOpts)
               ?? throw new InvalidOperationException($"Failed to parse lock JSON: {path}");
        StandardizeHatches(doc);
        return doc;
    }


    private static CadEntity CloneEntity(CadEntity src)
    {
        var json = JsonSerializer.Serialize(src, CadJson.Options);
        return JsonSerializer.Deserialize<CadEntity>(json, CadJson.Options)
               ?? throw new InvalidOperationException("Failed to clone preserved exterior entity");
    }

    private static CadLayersDocument BuildLayers(string stamp) => new()
    {
        Name = "Calypso ship layers",
        Standard = "custom",
        StandardVersion = "1",
        CreatedAt = stamp,
        ModifiedAt = stamp,
        Layers =
        [
            Cat(LayerHull, "S-HULL", "S", "HULL", "Outer / inner hull shell", [0.42f, 0.48f, 0.55f]),
            Cat(LayerWall, "A-WALL", "A", "WALL", "Interior partitions", [0.45f, 0.55f, 0.7f]),
            Cat(LayerDoor, "A-DOOR", "A", "DOOR", "Doors and hatches", [0.7f, 0.55f, 0.3f]),
            Cat(LayerCorr, "A-CORR", "A", "CORR", "Corridors", [0.35f, 0.55f, 0.4f]),
            Cat(LayerCargo, "A-ZONE-CARGO", "A", "ZONE", "Cargo", [0.3f, 0.4f, 0.32f], ["CARG"]),
            Cat(LayerHab, "A-ZONE-HAB", "A", "ZONE", "Habitability", [0.45f, 0.52f, 0.58f], ["HAB"]),
            Cat(LayerEng, "A-ZONE-ENG", "A", "ZONE", "Engineering", [0.55f, 0.38f, 0.35f], ["ENG"]),
            Cat(LayerUtil, "A-ZONE-UTIL", "A", "ZONE", "Utilities", [0.42f, 0.44f, 0.55f], ["UTIL"]),
            Cat(LayerBridge, "A-ZONE-BRIDGE", "A", "ZONE", "Bridge", [0.4f, 0.42f, 0.48f], ["BRDG"]),
            Cat(LayerStruct, "S-STRUCT", "S", "STRUCT", "Frames, stringers, coaming", [0.55f, 0.58f, 0.62f], ["FRM"]),
        ],
    };

    private static CadCatalogLayer Cat(Guid id, string name, string disc, string major, string desc, float[] color, List<string>? minor = null) =>
        new()
        {
            Id = id,
            Name = name,
            Discipline = disc,
            Major = major,
            Minor = minor,
            Description = desc,
            DefaultColor = color,
            DefaultLineWeightMm = 0.35f,
        };

    private static CadShapesDocument BuildShapes(string stamp, string? revision) => new()
    {
        Name = $"Calypso Rev {(string.IsNullOrWhiteSpace(revision) ? "I" : revision)} lock shapes",
        CreatedAt = stamp,
        ModifiedAt = stamp,
        BaseDocument = "calypso.cadjson",
        Shapes =
        [
            Shape(ShapeHullExt, "hull-exterior", [0.42f, 0.48f, 0.55f], "hull-steel", 0.4f, 0.65f),
            Shape(ShapeHullInt, "hull-interior", [0.62f, 0.64f, 0.66f], "hull-lining", 0.72f, 0.08f),
            Shape(ShapeCorridor, "corridor-deck", [0.28f, 0.30f, 0.32f], "corridor-plate", 0.78f, 0.12f),
            Shape(ShapeCargo, "cargo-plate", [0.30f, 0.33f, 0.30f], "cargo-deck-plate", 0.62f, 0.2f),
            Shape(ShapeHab, "hab-fill", [0.48f, 0.52f, 0.56f], "hab-finish", 0.7f, 0.05f),
            Shape(ShapeEng, "eng-fill", [0.42f, 0.34f, 0.32f], "eng-deck", 0.55f, 0.18f),
            Shape(ShapeUtil, "util-fill", [0.38f, 0.40f, 0.46f], "util-deck", 0.65f, 0.1f),
            Shape(ShapeBridge, "bridge-fill", [0.36f, 0.38f, 0.42f], "bridge-console-deck", 0.48f, 0.22f),
            Shape(ShapeLining, "interior-lining", [0.70f, 0.72f, 0.74f], "cabin-lining", 0.82f, 0.04f),
        ],
    };

    private static CadCatalogShape Shape(Guid id, string name, float[] color, string preset, float roughness, float metalness) =>
        new()
        {
            Id = id,
            Name = name,
            Extensions = new CadShapeExtensions
            {
                Appearance = new CadAppearanceExtension
                {
                    Fill = new CadFill { Enabled = true, Color = color },
                    Stroke = new CadStroke { Color = color, LineWeightMm = 0.25f },
                },
                Material = new CadMaterialExtension
                {
                    Preset = preset,
                    Albedo = color,
                    Roughness = roughness,
                    Metalness = metalness,
                },
            },
        };

    private static CadDocument BuildCad(string stamp, CalypsoLockDocument lockDoc)
    {
        FrameWebPlateRegistry.Clear();
        PendingWetUnits.Clear();
        Publication.CadDocumentAdapter.Reset();
        UseLoftStations(lockDoc);
        var env = lockDoc.Envelope ?? throw new InvalidOperationException("Lock missing envelope");
        var loa = (float)env.Loa;
        var beam = (float)env.Beam;
        var oah = (float)env.Oah;
        var deckUps = DeckStructureElevations(lockDoc);
        Publication.CadDocumentAdapter.Active.SetShip(new Model.ShipDefinition(
            "CALYPSO",
            loa,
            beam,
            oah,
            DeckStructureElevations(lockDoc),
            BulkheadStationMap(lockDoc)));
        var entities = new List<CadEntity>();
        var spaceByKey = new Dictionary<string, CadEntity>(StringComparer.OrdinalIgnoreCase);
        var openingById = new Dictionary<string, CadEntity>(StringComparer.OrdinalIgnoreCase);

        // Manufacturer folder = outer hull SoT. Interiors nest inside IML (same meter frame).
        // Lock hullLoft is fallback only when manufacturer JSON is missing from the tree.
        if (!TryBuildManufacturerHullMeshes(loa, beam, oah, out var oml, out var iml)
            && !TryBuildHullMeshesFromLockLoft(lockDoc, loa, oah, out oml, out iml))
        {
            throw new InvalidOperationException(
                "Manufacturer CAL-HULL-CAD-001.json OML required — check the selected vessel manifest.");
        }

        entities.Add(oml);
        if (iml is not null)
            entities.Add(iml);

        // Topology-first: primary skeleton + structural decks before any rooms/partitions/cargo.
        StructurePlacementLog.Clear();
        var criticalJoints = AddStructure(entities, lockDoc, loa, beam, oah);

        var wallJobs = new List<(CadEntity Space, int Deck, float Up0, float Height)>();
        foreach (var comp in lockDoc.Compartments ?? [])
        {
            foreach (var (deck, up0Raw, up1Raw) in ExpandDecks(comp, lockDoc))
            {
                var key = SpaceKey(comp.Id!, deck);
                var (layer, shape) = Classify(comp.Id!);
                var clipped = ClipCompartmentToIml(comp, up0Raw, up1Raw, shellOnOuter: false);
                var space = MakeSpace(comp.Id!, deck, clipped, loa, layer, shape, shellOnOuter: false, comp);
                entities.Add(space);
                spaceByKey[key] = space;
                wallJobs.Add((space, deck, clipped.Up0, clipped.Up1 - clipped.Up0));
            }
        }

        foreach (var al in lockDoc.Airlocks ?? [])
        {
            var deck = 0;
            var fake = new LockCompartment
            {
                Id = al.Id,
                Z0 = al.Z0,
                Z1 = al.Z1,
                Y0 = al.Y0,
                Y1 = al.Y1,
                Up0 = al.Up0,
                Up1 = al.Up1,
            };
            var clipped = ClipCompartmentToIml(fake, (float)al.Up0, (float)al.Up1, shellOnOuter: true);
            var space = MakeSpace(al.Id!, deck, clipped, loa, LayerWall, ShapeLining, shellOnOuter: true, fake);
            entities.Add(space);
            spaceByKey[SpaceKey(al.Id!, deck)] = space;
            wallJobs.Add((space, deck, clipped.Up0, clipped.Up1 - clipped.Up0));
        }

        CalypsoHullNest.RefineAllSpaceFootprints(entities, loa);
        // Contiguous passageway (ACCESS/CROSSING/CORR_*): no partition walls — BH cutouts +
        // open-frame chord gaps are the only transverse barriers. ENG and HOLD are different:
        // each is one deck-independent pressure volume with one full-height boundary set.
        foreach (var (space, deck, up0, height) in wallJobs)
        {
            if (IsPassagewaySpace(space.Name))
                continue;
            if (IsVerticalCoreSpace(space.Name))
                continue;
            if (string.Equals(space.Name, "HOLD", StringComparison.OrdinalIgnoreCase))
            {
                var hold = lockDoc.Hold
                           ?? throw new InvalidOperationException("Lock missing HOLD access definition");
                AddHoldVolumeWalls(
                    entities,
                    space,
                    deck,
                    up0,
                    height,
                    (float)hold.DoorW,
                    (float)hold.DoorH,
                    (float)hold.Sill,
                    lockDoc.Hatches ?? [],
                    deckUps,
                    loa);
            }
            else
            {
                if (IsVaultedSpace(space))
                    AddVaultedRoomWalls(entities, space, deck, up0, height, loa);
                else
                    AddRoomWalls(entities, space, deck, up0, height, loa);
            }
        }

        // Vertical cores are one full-height enclosure, not three stacked
        // rooms. Emit each boundary once from its DK−1 footprint so stairs and
        // the elevator remain continuous pressure-boundary shafts.
        foreach (var coreId in new[] { "STAIRS_P", "ELEV_S" })
        {
            var coreSpace = wallJobs
                .Where(j => IsVerticalCoreSpace(j.Space.Name)
                            && string.Equals(j.Space.Name, coreId, StringComparison.OrdinalIgnoreCase)
                            && j.Deck == -1)
                .Select(j => j.Space)
                .FirstOrDefault();
            if (coreSpace is null)
                continue;

            var coreDefinition = RequiredCompartment(lockDoc, coreId);
            AddRoomWalls(
                entities,
                coreSpace,
                deck: -1,
                floorY: (float)coreDefinition.Up0,
                height: (float)coreDefinition.Up1 - (float)coreDefinition.Up0,
                loa);
        }

        foreach (var hatch in lockDoc.Hatches ?? [])
        {
            var deck = hatch.Deck;
            var clearW = (float)hatch.ClearW;
            var clearH = (float)hatch.ClearH;
            // The lock's Up field is the schedule reference elevation, not a guaranteed
            // portal centreline.  A vertical hatch must land on the finished deck floor;
            // otherwise deck sandwich plates and girders appear to run through the clear.
            var sillUp = DeckFloorForOpening(deck, deckUps, (float)hatch.Up, clearH);
            var c = LockToWorld((float)hatch.Y, sillUp + clearH * 0.5f, (float)hatch.Z, loa);
            var isOuterVacuumPreview = string.Equals(hatch.To, "SPACE", StringComparison.OrdinalIgnoreCase)
                                       || string.Equals(hatch.Faces, "outer hull", StringComparison.OrdinalIgnoreCase)
                                       || hatch.Id!.StartsWith("D3-", StringComparison.OrdinalIgnoreCase);

            CadEntity? hostWall = null;
            if (isOuterVacuumPreview)
            {
                hostWall = MakeHatchWall(hatch.Id!, deck, c, clearW, clearH, hatch.Normal);
                entities.Add(hostWall);
            }

            var fp = BuildHatchFootprint(c, clearW, clearH, hatch.Normal);

            var opening = new CadEntity
            {
                Kind = "opening",
                Name = hatch.Id,
                OpeningType = "hatch",
                LayerId = LayerDoor,
                Level = deck,
                Height = clearH,
                HostWallId = hostWall?.Id,
                Footprint = fp,
                ConnectsSides = ["A", "B"],
            };

            var fromSpace = hatch.From ?? "A";
            var toSpace = hatch.To ?? "B";
            ShipCad.TagOpeningConnects(opening, fromSpace, toSpace);
            opening.Properties ??= new Dictionary<string, JsonElement>();
            opening.Properties["deckSillUp"] = JsonSerializer.SerializeToElement(sillUp);
            opening.Properties["lockReferenceUp"] = JsonSerializer.SerializeToElement((float)hatch.Up);

            var isOuterVacuum = string.Equals(toSpace, "SPACE", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(hatch.Faces, "outer hull", StringComparison.OrdinalIgnoreCase)
                               || hatch.Id!.StartsWith("D3-", StringComparison.OrdinalIgnoreCase);
            if (isOuterVacuum)
            {
                // Vacuum-assisted shell hatch: closed under exterior vacuum.
                ShipCad.TagVacuumAssistedHatch(opening, clearW, clearH, leafState: ShipLeafState.Closed);
            }
            else
            {
                // Standard personnel hatch. Airlock D1/D2 stay Closed (double-barrier);
                // all other schedule hatches Open for walkable circulation.
                var airlockBarrier = hatch.Id!.StartsWith("D1-", StringComparison.OrdinalIgnoreCase)
                                     || hatch.Id.StartsWith("D2-", StringComparison.OrdinalIgnoreCase);
                ShipCad.TagStandardHatch(
                    opening,
                    clearW,
                    clearH,
                    leafState: airlockBarrier ? ShipLeafState.Closed : ShipLeafState.Open);
            }

            entities.Add(opening);
            openingById[hatch.Id!] = opening;
        }

        // Port / starboard L-airlocks: vestibule = chamber A, outer = D3, inner = D1
        foreach (var side in new[] { "port", "stbd" })
        {
            var letter = side[0].ToString().ToUpperInvariant();
            var vestibuleKey = SpaceKey($"AIRLOCK_A_{side}", 0);
            if (!spaceByKey.TryGetValue(vestibuleKey, out var vestibule))
                continue;
            if (!openingById.TryGetValue($"D3-{letter}", out var outer))
                continue;
            if (!openingById.TryGetValue($"D1-{letter}", out var inner))
                continue;
            if (Session.CalypsoInputs.UsesArr002)
            {
                var chamber = spaceByKey[SpaceKey($"AIRLOCK_B_{side}", 0)];
                var middle = openingById[$"D2-{letter}"];
                outer.Properties!["externalAccess"] = JsonSerializer.SerializeToElement(true);
                outer.Properties["dockedTo"] = JsonSerializer.SerializeToElement("SEALED-TUNNEL");
                outer.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(outer.Name);
                entities.Add(ShipCad.CreatePressureVolume($"Dressing {side}", [vestibule.Id], "dressing", 101.3f));
                entities.Add(ShipCad.CreatePressureVolume($"Pump-down {side}", [chamber.Id], "vacuum-lock", 101.3f));
                entities.Add(ShipCad.CreateAirlock($"L-Airlock {side}", chamber.Id, outer.Id, middle.Id));
                continue;
            }
            entities.Add(ShipCad.CreateAirlock($"L-Airlock {side}", vestibule.Id, outer.Id, inner.Id));
        }

        // Pressure volumes are explicit boundaries. Fuel/service and engineering spaces are
        // deliberately excluded from the habitable atmosphere even though they are physically
        // inside the same manufacturer hull.
        var habMembers = spaceByKey.Values
            .Where(s => s.Name is not null
                        && !s.Name.StartsWith("AIRLOCK", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(s.Name, "HOLD", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(s.Name, "FUEL", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(s.Name, "ENG", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(s.Name, "UTILITY_M1", StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Id)
            .ToList();
        entities.Add(ShipCad.CreatePressureVolume("Habitable", habMembers, "habitable", 101.3f));

        var technicalMembers = spaceByKey.Values
            .Where(s => string.Equals(s.Name, "ENG", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(s.Name, "UTILITY_M1", StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Id)
            .ToList();
        if (technicalMembers.Count > 0)
            entities.Add(ShipCad.CreatePressureVolume("Technical", technicalMembers, "technical", 101.3f));

        var propellantMembers = spaceByKey.Values
            .Where(s => string.Equals(s.Name, "FUEL", StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Id)
            .ToList();
        if (propellantMembers.Count > 0)
            entities.Add(ShipCad.CreatePressureVolume("Propellant service", propellantMembers, "propellant-service", 101.3f));

        if (spaceByKey.TryGetValue(SpaceKey("HOLD", 0), out var holdSpace)
            || (holdSpace = spaceByKey.Values.FirstOrDefault(s => s.Name == "HOLD")) is not null)
        {
            entities.Add(ShipCad.CreatePressureVolume("Hold", [holdSpace.Id], "cargo", 101.3f));
        }

        // Arrangement last: outfit, cargo, hatch frames (structure already present).
        AddOutfit(entities, lockDoc, loa);
        AddInteriorCargoDetails(entities, lockDoc, loa);
        AddInteriorDetail(entities, lockDoc, loa);
        AddFunctionalInternalSystems(entities, lockDoc, spaceByKey, loa);
        AddElevatorLandingOpenings(entities, lockDoc, loa, deckUps);
        AddPassagewayHatchFrames(entities, lockDoc, loa, deckUps);
        IntegrateInteriorHatches(entities, loa, deckUps);
        AddCompartmentBoundaryClosures(entities);
        if (CalypsoCad.Session.CalypsoInputs.UsesArr002)
            if (!Session.CalypsoInputs.Crown) RecessArrangementWalls(entities, lockDoc, loa);
        ClampAllBoxesInside(entities, loa);
        AddExteriorFromLock(entities, lockDoc, loa, beam, oah);

        // BH / airlock punches need dedicated hosts BEFORE wall splitting — otherwise
        // OpeningDerivation latches onto short cabin walls and crashes / swiss-cheeses partitions.
        EnsurePassageOpeningHosts(entities, loa, deckUps);
        OpeningDerivation.Apply(entities);
        EnsurePassageOpeningHosts(entities, loa, deckUps);
        EnsureLiveOpeningHosts(entities, loa, deckUps);
        if (CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            CutArrangementDoors(entities, lockDoc, loa, deckUps);
            AddPressureBoundaries(entities);
            if (Session.CalypsoInputs.Crown) AddCrownFitout(entities,lockDoc,loa);
            // The plate mesh already contains the portal. Keep the semantic
            // wall host on the header rather than filling the walk-through.
            foreach (var header in entities.Where(e => e.Kind == "wall" && e.Name!.StartsWith("hatch-host-PASS-")))
            {
                header.A![1] += header.Height;
                header.B![1] += header.Height;
                header.Height = WallThickness;
            }
        }
        // Vertical-core openings are horizontal deck penetrations, not wall
        // hatches. Add them after wall-host derivation so they cannot be
        // converted into bogus vertical hatches or host slabs.
        AddVerticalStairOpenings(entities, spaceByKey, deckUps);
        AddVerticalElevatorOpenings(entities, spaceByKey, deckUps);
        if (Session.CalypsoInputs.Ramp) InstallRamp(entities, lockDoc, loa, deckUps);

        var lockRev = lockDoc.Rev ?? throw new InvalidDataException("Missing lock revision.");
        var loaLabel = loa.ToString("0.###", CultureInfo.InvariantCulture);
        PlaceCanonicalCabinWetUnits(entities);
        var cad = new CadDocument
        {
            Name = $"Calypso — Rev {lockRev}{(CalypsoCad.Session.CalypsoInputs.UsesArr002 ? " ARR-002" : "")} (CAL-INT-DK-001 / LOA {loaLabel})",
            Generator = new CadGenerator { Name = "CalypsoCad.Lock", Version = "2026.1.0" },
            CreatedAt = stamp,
            ModifiedAt = stamp,
            LayersDocument = "calypso.cadlayers.json",
            ShapesDocument = "calypso.cadshapejson",
            Layers =
            [
                new() { Id = LayerHull, Name = "S-HULL", Color = [0.42f, 0.48f, 0.55f] },
                new() { Id = LayerWall, Name = "A-WALL", Color = [0.45f, 0.55f, 0.7f] },
                new() { Id = LayerDoor, Name = "A-DOOR", Color = [0.7f, 0.55f, 0.3f] },
                new() { Id = LayerCorr, Name = "A-CORR", Color = [0.35f, 0.55f, 0.4f] },
                new() { Id = LayerCargo, Name = "A-ZONE-CARGO", Color = [0.3f, 0.4f, 0.32f] },
                new() { Id = LayerHab, Name = "A-ZONE-HAB", Color = [0.45f, 0.52f, 0.58f] },
                new() { Id = LayerEng, Name = "A-ZONE-ENG", Color = [0.55f, 0.38f, 0.35f] },
                new() { Id = LayerUtil, Name = "A-ZONE-UTIL", Color = [0.42f, 0.44f, 0.55f] },
                new() { Id = LayerBridge, Name = "A-ZONE-BRIDGE", Color = [0.4f, 0.42f, 0.48f] },
                new() { Id = LayerStruct, Name = "S-STRUCT", Color = [0.55f, 0.58f, 0.62f] },
            ],
            Entities = entities,
            Camera = new CadCamera { Distance = 100f, Target = [0f, 6f, 0f], Yaw = 0.85f, Pitch = 0.38f },
        };

        // Exterior vacuum seats every vacuum-class leaf Closed.
        var vacuumClosed = ShipCad.ApplyVacuumSeal(cad, cabinKPa: 101.3f, exteriorKPa: 0f);
        cad.Properties ??= new Dictionary<string, JsonElement>();
        cad.Properties["vacuumSealedHatches"] = JsonSerializer.SerializeToElement(vacuumClosed);
        StructuralAssemblyGraph.WriteJointsToDocument(cad, criticalJoints);

        ShipDocumentMetrics.SetShipEnvelope(cad, loa, beam, oah, DeckSpacing);
        cad.Properties!["canon"] = JsonSerializer.SerializeToElement($"CAL-INT-DK-001 Rev {lockRev} deck plans");
        cad.Properties["lockRevision"] = JsonSerializer.SerializeToElement(lockRev);
        cad.Properties["lockEnvelope"] = JsonSerializer.SerializeToElement(new { loa, beam, oah });
        cad.Properties["source"] = JsonSerializer.SerializeToElement("CAL-INT-GA-001.json");
        cad.Properties["deckDrawing"] = JsonSerializer.SerializeToElement("docs/internals/CAL-INT-DK-001.html");
        cad.Properties["outerHull"] = JsonSerializer.SerializeToElement(
            "manufacturer CAL-HULL-CAD-001.json OML (scaled to lock envelope if needed)");
        cad.Properties["interiorNest"] = JsonSerializer.SerializeToElement(
            "DK-001 clears / planRings nested inside manufacturer IML");
        cad.Properties["crewCabinCount"] = JsonSerializer.SerializeToElement(
            lockDoc.Stations?.CrewCabinCount ?? 5);
        cad.Properties["cabinClearD"] = JsonSerializer.SerializeToElement(
            lockDoc.Stations?.CabinClearD is > 0 ? lockDoc.Stations.CabinClearD : 7.2);
        cad.Properties["cabinClearW"] = JsonSerializer.SerializeToElement(
            lockDoc.Stations?.CabinClearW is > 0 ? lockDoc.Stations.CabinClearW : 1.92);
        cad.Properties["livingFitout"] = JsonSerializer.SerializeToElement(
            lockDoc.LivingFitout ?? new LockLivingFitout());
        cad.Properties["shirtsleeves"] = JsonSerializer.SerializeToElement(
            lockDoc.Circulation?.Shirtsleeves);
        cad.Properties["units"] = JsonSerializer.SerializeToElement("m");
        cad.Properties["maturity"] = JsonSerializer.SerializeToElement("fab-002");
        cad.Properties["fabReleaseTarget"] = JsonSerializer.SerializeToElement("CAL-MFG-002");
        var bayM = lockDoc.Frames?.BayM is > 0.5
            ? (float)lockDoc.Frames.BayM
            : CalypsoDrafting.DefaultFrameBayM;
        cad.Properties["frameBayM"] = JsonSerializer.SerializeToElement(bayM);
        cad.Properties["reviewDrawingPackage"] = JsonSerializer.SerializeToElement("CAL-DNV-REVIEW-001");
        cad.Properties["classificationIntent"] = JsonSerializer.SerializeToElement(
            "Concept design package for third-party review — not DNV plan approval or rule calculation.");
        var functional = ReadFunctionalSystems();
        var boundaryIntegrity = ReadBoundaryIntegrity();
        cad.Properties["functionalDesignBasis"] = JsonSerializer.SerializeToElement(new
        {
            functional.Valid,
            functional.Detail,
            functional.NominalCrew,
            functional.MaxPersons,
            functional.MissionDays,
            functional.CabinPressureKPa,
            functional.DesignDeltaPressureKPa,
            functional.ContinuousPowerKW,
            functional.PeakPowerKW,
            functional.HeatRejectionKW,
            functional.MainEngineCount,
            functional.RcsClusterCount,
            functional.RadiatorPanelCount,
            functional.FlightComputerCount,
            functional.BatteryCount,
            functional.DockingPortCount,
        });
        cad.Properties["boundaryIntegrity"] = JsonSerializer.SerializeToElement(new
        {
            boundaryIntegrity.Valid,
            boundaryIntegrity.Detail,
            boundaryIntegrity.ClosureCount,
            boundaryIntegrity.PenetrationCount,
            boundaryIntegrity.ClosureIds,
            boundaryIntegrity.PenetrationIds,
        });
        cad.Properties["operations"] = JsonSerializer.SerializeToElement(lockDoc.Operations);
        cad.Properties["coordinateFrame"] = JsonSerializer.SerializeToElement(
            new Dictionary<string, string>
            {
                ["cad"] = "+X starboard, +Y up, +Z bow (m)",
                ["lock"] = "y starboard, up from keel, zFromStem from stem (m)",
                ["manufacturer"] = "X forward, Y starboard, Z up (m)",
                ["transform"] = "CAD = (y, up, LOA/2 − zFromStem)",
            });

        // Drafting payload — blueprints / package sheets read calypso.cadjson only (not a second CAD).
        StampDraftingAuthority(cad, lockDoc);

        AssertInteriorsInsideManufacturerHull(entities, loa, beam, oah);

        var spec = PlateMaterialSpec.Aisi316L_8mm;
        var mass = SkinMassRollup.FromFacetAreas(ReadManufacturerOuterSkinAreaM2(), spec);
        var bom = new ShipBom
        {
            Drawing = "CAL-HULL-CAD-001",
            Rev = "B",
            Material = spec,
            SkinMass = mass,
            Lines = [SkinMassRollup.ToBomLine(mass)],
        };
        ShipStructureDocument.Attach(cad, spec, bom, mass);

        // Semantic hierarchy snapshot — Explorer / round-trip ownership (not geometry).
        if (Session.CalypsoInputs.Ramp)
        {
            foreach (var sheet in entities.Where(e=>e.Name!.StartsWith("passage-sheet-")))
            {
                var assembly=sheet.Level switch { -1=>"deck-dkm1",1=>"deck-dk1",_=>"deck-dk0" };
                Publication.CadDocumentAdapter.StampAndRegister(sheet,sheet.Name!,"StructuralDeck",assembly,
                    deckUp:deckUps[sheet.Level+1],fabPartId:sheet.Properties!["fabPartId"].GetString());
            }
            Publication.CadDocumentAdapter.Active.ReconcileInstalledEntities(entities.Select(e=>
                (e.Id,e.Properties?.TryGetValue("partId",out var part)==true ? part.GetString() : null)));
        }
        Publication.CadDocumentAdapter.WriteRegistryToDocument(cad);
        return cad;
    }

    private static string SpaceKey(string id, int deck) => $"{id}@{deck}";

    private static LockCompartment RequiredCompartment(CalypsoLockDocument lockDoc, string id) =>
        lockDoc.Compartments?.FirstOrDefault(c =>
            string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"Lock missing compartment {id}");

    private static void AddVerticalStairOpenings(
        List<CadEntity> entities,
        IReadOnlyDictionary<string, CadEntity> spaces,
        IReadOnlyList<float> deckUps)
    {
        if (!spaces.TryGetValue(SpaceKey("STAIRS_P", -1), out var stairSpace)
            || stairSpace.Points is not { Count: >= 3 }
            || deckUps.Count < 3)
            return;

        // The DK−1 slab is the stair arrival floor.  D0 and D+1 are the two
        // actual horizontal penetrations; their footprint is the canonical
        // STAIRS_P plan ring, not a guessed AABB.
        var stairBoundaryHostId = entities.FirstOrDefault(e =>
                e.Kind == "wall"
                && e.Name?.StartsWith("w-STAIRS_P-", StringComparison.OrdinalIgnoreCase) == true)
            ?.Id;
        foreach (var (deck, floor) in new[] { (0, deckUps[1]), (1, deckUps[2]) })
        {
            var footprint = stairSpace.Points
                .Where(p => p is { Length: >= 3 })
                .Select(p => new[] { p[0], floor, p[2] })
                .ToList();
            if (footprint.Count < 3)
                continue;

            var opening = new CadEntity
            {
                Kind = "opening",
                Name = $"STAIRS-P-OPEN-D{(deck == 0 ? "0" : "+1")}",
                OpeningType = "vertical-stairwell",
                LayerId = LayerDoor,
                Level = deck,
                Height = 0f,
                // This is a horizontal penetration, so it has no door leaf or
                // vertical jamb host.  Keep a live reference to the enclosing
                // pressure-boundary wall for document integrity and tooling.
                HostWallId = stairBoundaryHostId,
                Footprint = footprint,
                ConnectsSides = ["STAIRS_P", "STAIRS_P"],
                Properties = new Dictionary<string, JsonElement>
                {
                    ["connects"] = JsonSerializer.SerializeToElement(new[] { "STAIRS_P", "STAIRS_P" }),
                    ["openingKind"] = JsonSerializer.SerializeToElement("vertical-stairwell"),
                    ["verticalCore"] = JsonSerializer.SerializeToElement("STAIRS_P"),
                    ["structuralOpening"] = JsonSerializer.SerializeToElement(true),
                    ["hostRole"] = JsonSerializer.SerializeToElement("vertical-core-boundary-reference"),
                    ["open"] = JsonSerializer.SerializeToElement(true),
                    ["deckSillUp"] = JsonSerializer.SerializeToElement(floor),
                    ["clearWidthM"] = JsonSerializer.SerializeToElement(1.25f),
                    ["note"] = JsonSerializer.SerializeToElement(
                        "Deck plate omitted inside STAIRS_P; flight and landing remain open to the shaft."),
                },
            };
            entities.Add(opening);
        }
    }

    private static void AddVerticalElevatorOpenings(
        List<CadEntity> entities,
        IReadOnlyDictionary<string, CadEntity> spaces,
        IReadOnlyList<float> deckUps)
    {
        if (!spaces.TryGetValue(SpaceKey("ELEV_S", -1), out var elevatorSpace)
            || elevatorSpace.Points is not { Count: >= 3 }
            || deckUps.Count < 3)
            return;

        var elevatorBoundaryHostId = entities.FirstOrDefault(e =>
                e.Kind == "wall"
                && e.Name?.StartsWith("w-ELEV_S-", StringComparison.OrdinalIgnoreCase) == true)
            ?.Id;
        foreach (var (deck, floor) in new[] { (0, deckUps[1]), (1, deckUps[2]) })
        {
            var footprint = elevatorSpace.Points
                .Where(p => p is { Length: >= 3 })
                .Select(p => new[] { p[0], floor, p[2] })
                .ToList();
            if (footprint.Count < 3)
                continue;

            var opening = new CadEntity
            {
                Kind = "opening",
                Name = $"ELEV-S-OPEN-D{(deck == 0 ? "0" : "+1")}",
                OpeningType = "vertical-elevator-shaft",
                LayerId = LayerDoor,
                Level = deck,
                Height = 0f,
                HostWallId = elevatorBoundaryHostId,
                Footprint = footprint,
                ConnectsSides = ["ELEV_S", "ELEV_S"],
                Properties = new Dictionary<string, JsonElement>
                {
                    ["connects"] = JsonSerializer.SerializeToElement(new[] { "ELEV_S", "ELEV_S" }),
                    ["openingKind"] = JsonSerializer.SerializeToElement("vertical-elevator-shaft"),
                    ["verticalCore"] = JsonSerializer.SerializeToElement("ELEV_S"),
                    ["structuralOpening"] = JsonSerializer.SerializeToElement(true),
                    ["hostRole"] = JsonSerializer.SerializeToElement("vertical-core-boundary-reference"),
                    ["open"] = JsonSerializer.SerializeToElement(true),
                    ["deckSillUp"] = JsonSerializer.SerializeToElement(floor),
                    ["shaftWidthM"] = JsonSerializer.SerializeToElement(2.90f),
                    ["note"] = JsonSerializer.SerializeToElement(
                        "Deck plate omitted inside ELEV_S; elevator car and guide rails remain open to the shaft."),
                },
            };
            entities.Add(opening);
        }
    }

    private static void AddElevatorLandingOpeningsRevH(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa,
        IReadOnlyList<float> deckUps)
    {
        var definition = RequiredCompartment(lockDoc, "ELEV_S");
        const float clearW = 1.0f;
        const float clearH = 2.10f;
        var centerY = ((float)definition.Y0 + (float)definition.Y1) * 0.5f;
        var aftStem = (float)definition.Z1;

        foreach (var (deck, floor) in new[] { (-1, deckUps[0]), (0, deckUps[1]), (1, deckUps[2]) })
        {
            var center = LockToWorld(centerY, floor + clearH * 0.5f, aftStem, loa);
            var opening = new CadEntity
            {
                Kind = "opening",
                Name = $"ELEV-S-DOOR-{(deck == -1 ? "DM1" : deck == 0 ? "D0" : "DP1")}",
                OpeningType = "elevator-door",
                LayerId = LayerDoor,
                Level = deck,
                Height = clearH,
                Footprint = BuildHatchFootprint(center, clearW, clearH, "+Zaft"),
                ConnectsSides = ["ELEV_S", "CROSSING"],
                Properties = new Dictionary<string, JsonElement>
                {
                    ["connects"] = JsonSerializer.SerializeToElement(new[] { "ELEV_S", "CROSSING" }),
                    ["openingKind"] = JsonSerializer.SerializeToElement("elevator-door"),
                    ["verticalCore"] = JsonSerializer.SerializeToElement("ELEV_S"),
                    ["elevatorLanding"] = JsonSerializer.SerializeToElement(true),
                    ["clearW"] = JsonSerializer.SerializeToElement(clearW),
                    ["clearH"] = JsonSerializer.SerializeToElement(clearH),
                    ["deckSillUp"] = JsonSerializer.SerializeToElement(floor),
                    ["normal"] = JsonSerializer.SerializeToElement("+Zaft"),
                    ["open"] = JsonSerializer.SerializeToElement(true),
                    ["functional"] = JsonSerializer.SerializeToElement(true),
                },
            };
            entities.Add(opening);
        }
    }

    private static void AddElevatorLandingOpenings(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa,
        IReadOnlyList<float> deckUps)
    {
        if (!CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            AddElevatorLandingOpeningsRevH(entities, lockDoc, loa, deckUps);
            return;
        }

        var definition = RequiredCompartment(lockDoc, "ELEV_S");
        const float clearW = 1.0f;
        const float clearH = 2.10f;
        var centerY = (float)definition.Y0;
        var aftStem = ((float)definition.Z0 + (float)definition.Z1) * 0.5f - lockDoc.Arrangement!.LiftDoorOffset;

        foreach (var (deck, floor) in new[] { (-1, deckUps[0]), (0, deckUps[1]), (1, deckUps[2]) })
        {
            var center = LockToWorld(centerY, floor + clearH * 0.5f, aftStem, loa);
            var opening = new CadEntity
            {
                Kind = "opening",
                Name = $"ELEV-S-DOOR-{(deck == -1 ? "DM1" : deck == 0 ? "D0" : "DP1")}",
                OpeningType = "elevator-door",
                LayerId = LayerDoor,
                Level = deck,
                Height = clearH,
                Footprint = BuildHatchFootprint(center, clearW, clearH, "-Y"),
                ConnectsSides = ["ELEV_S", "ACCESS"],
                Properties = new Dictionary<string, JsonElement>
                {
                    ["connects"] = JsonSerializer.SerializeToElement(new[] { "ELEV_S", "ACCESS" }),
                    ["openingKind"] = JsonSerializer.SerializeToElement("elevator-door"),
                    ["verticalCore"] = JsonSerializer.SerializeToElement("ELEV_S"),
                    ["elevatorLanding"] = JsonSerializer.SerializeToElement(true),
                    ["clearW"] = JsonSerializer.SerializeToElement(clearW),
                    ["clearH"] = JsonSerializer.SerializeToElement(clearH),
                    ["deckSillUp"] = JsonSerializer.SerializeToElement(floor),
                    ["normal"] = JsonSerializer.SerializeToElement("-Y"),
                    ["open"] = JsonSerializer.SerializeToElement(true),
                    ["functional"] = JsonSerializer.SerializeToElement(true),
                },
            };
            entities.Add(opening);
        }
    }

    /// <summary>Lock (y starboard, up keel, z from stem) → Cad (+X stbd, +Y up, +Z bow).</summary>
    private static Vector3 LockToWorld(float y, float up, float zFromStem, float loa) =>
        new(y, up, loa * 0.5f - zFromStem);

    internal static Vector3 LockToWorldPublic(float y, float up, float zFromStem, float loa) =>
        LockToWorld(y, up, zFromStem, loa);

    internal static bool InsideHullPublic(float y, float up, float zFromStem, float slack) =>
        InsideHull(y, up, zFromStem, slack);

    internal static float MaxUpInsidePublic(float z, float y, float inset) => MaxUpInside(z, y, inset);

    internal static float MinUpInsidePublic(float z, float y, float inset) => MinUpInside(z, y, inset);

    private static IEnumerable<(int Deck, float Up0, float Up1)> ExpandDecks(LockCompartment comp, CalypsoLockDocument lockDoc)
    {
        var decks = lockDoc.Decks;
        var roomH = decks is null ? 3.2f : (float)decks.RoomH;
        var raw = comp.Deck;
        if (raw is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.Number)
            {
                var d = je.GetInt32();
                yield return (d, (float)comp.Up0, (float)comp.Up1);
                yield break;
            }

            var s = je.GetString() ?? "";
            if (string.Equals(s, "atrium", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "cargo", StringComparison.OrdinalIgnoreCase))
            {
                yield return (0, (float)comp.Up0, (float)comp.Up1);
                yield break;
            }

            if (string.Equals(s, "all", StringComparison.OrdinalIgnoreCase))
            {
                // Replicate clear height on −1 / 0 / +1 using lock deck floors.
                var floors = new (int d, float y)[]
                {
                    (-1, decks is null ? 0.5f : (float)decks.M1),
                    (0, decks is null ? 4.4f : (float)decks.D0),
                    (1, decks is null ? 8f : (float)decks.D1),
                };
                foreach (var (d, y) in floors)
                    yield return (d, y, y + roomH);
                yield break;
            }
        }

        yield return (0, (float)comp.Up0, (float)comp.Up1);
    }

    private static (Guid Layer, Guid Shape) Classify(string id)
    {
        if (id.StartsWith("CORR", StringComparison.OrdinalIgnoreCase)
            || id is "CROSSING" or "ACCESS" or "STAIRS_P" or "ELEV_S")
            return (LayerCorr, ShapeCorridor);
        if (id is "BRIDGE")
            return (LayerBridge, ShapeBridge);
        if (id is "ENG")
            return (LayerEng, ShapeEng);
        if (id is "HOLD")
            return (LayerCargo, ShapeCargo);
        if (id.StartsWith("CABIN", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("VEST_", StringComparison.OrdinalIgnoreCase)
            || id is "CREW" or "INFIRMARY" or "GALLEY" or "LOUNGE" or "STORE_P1")
            return (LayerHab, ShapeHab);
        if (id is "FUEL" or "UTILITY_M1")
            return (LayerUtil, ShapeUtil);
        return (LayerWall, ShapeLining);
    }

    private static CadEntity MakeSpace(
        string id,
        int deck,
        ClippedClear clear,
        float loa,
        Guid layer,
        Guid shape,
        bool shellOnOuter,
        LockCompartment? source = null)
    {
        _ = shellOnOuter;
        var up0 = clear.Up0;
        var up1 = clear.Up1;
        // Prefer CAL-INT-DK-001 planRing (y, zFromStem) when present — exact deck-plan footprint.
        var points = TryFootprintFromPlanRing(source, clear, loa, up0);
        if (points is null
            || (source?.PlanRing is { Count: 4 } && clear.Z0 > 17f))
            points = FootprintPlanRing(clear, loa, up0, yInset: TShell + 0.02f);
        float cx = 0f, cz = 0f;
        foreach (var p in points)
        {
            cx += p[0];
            cz += p[2];
        }

        cx /= points.Count;
        cz /= points.Count;
        var space = new CadEntity
        {
            Kind = "space",
            Name = id,
            LayerId = layer,
            ShapeId = shape,
            Level = deck,
            Height = up1 - up0,
            Points = points,
            Hooks =
            [
                new CadHook
                {
                    Id = Guid.NewGuid(),
                    Tag = id,
                    Position = [cx, (up0 + up1) * 0.5f, cz],
                },
            ],
        };
        space.Properties ??= new Dictionary<string, JsonElement>();
        if (clear.WasClipped)
            space.Properties["clippedToManufacturerHull"] = JsonSerializer.SerializeToElement(true);
        space.Properties["planRing"] = JsonSerializer.SerializeToElement(source?.PlanRing is { Count: >= 3 });
        space.Properties["drawing"] = JsonSerializer.SerializeToElement("CAL-INT-DK-001");
        var detailDrawing = source?.DrawingDetail;
        // The checked-in lock revision predates the detail-sheet field, but the
        // cabin IDs are themselves canonical: CREW_1..5 belong to the DK0
        // detail and PAX_1..5 to the DK+1 detail.  Keep the emitted CAD
        // traceable even when an older lock JSON is used.
        if (string.IsNullOrWhiteSpace(detailDrawing))
        {
            detailDrawing = id.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
                ? "CAL-INT-DK0-001"
                : id.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase)
                    ? "CAL-INT-DKP1-001"
                    : null;
        }
        if (!string.IsNullOrWhiteSpace(detailDrawing))
            space.Properties["drawingDetail"] = JsonSerializer.SerializeToElement(detailDrawing);
        if (IsVaultedCompartment(source))
        {
            var vault = source?.Vault;
            space.Properties["vaulted"] = JsonSerializer.SerializeToElement(true);
            space.Properties["vaultMode"] = JsonSerializer.SerializeToElement(vault?.Mode ?? "bow-taper-following");
            space.Properties["vaultProfile"] = JsonSerializer.SerializeToElement(vault?.Profile ?? "manufacturer-hull-crown");
            space.Properties["vaultForwardZ"] = JsonSerializer.SerializeToElement((float)(vault?.ForwardZ ?? clear.Z0));
            space.Properties["vaultAftZ"] = JsonSerializer.SerializeToElement((float)(vault?.AftZ ?? clear.Z1));
            space.Properties["vaultNominalClearHeight"] = JsonSerializer.SerializeToElement(
                (float)(vault?.NominalClearHeight > 0 ? vault.NominalClearHeight : clear.Up1 - clear.Up0));
            space.Properties["vaultForwardClearHeight"] = JsonSerializer.SerializeToElement(
                (float)(vault?.ForwardClearHeight > 0 ? vault.ForwardClearHeight : clear.Up1 - clear.Up0));
            space.Properties["headroomAuthority"] = JsonSerializer.SerializeToElement(
                "ceiling follows manufacturer hull crown; scalar Height is nominal only");
        }
        if (IsVerticalVolumeName(id))
        {
            space.Properties["volumeScope"] = JsonSerializer.SerializeToElement("vertical");
            space.Properties["deckIndependent"] = JsonSerializer.SerializeToElement(true);
            space.Properties["boundaryIntent"] = JsonSerializer.SerializeToElement(
                IsVerticalCoreSpace(id)
                    ? "full-height open vertical circulation enclosure"
                    : "full-height pressure volume");
            if (IsVerticalCoreSpace(id))
                space.Properties["verticalCore"] = JsonSerializer.SerializeToElement(id);
        }
        return space;
    }

    /// <summary>
    /// Map lock/JSON planRing [y, zFromStem] → Cad floor points, trimmed to the clipped Z band.
    /// </summary>
    private static List<float[]>? TryFootprintFromPlanRing(
        LockCompartment? source,
        ClippedClear clear,
        float loa,
        float up0)
    {
        if (source?.PlanRing is not { Count: >= 3 } ring)
            return null;

        var pts = new List<float[]>(ring.Count);
        foreach (var p in ring)
        {
            if (p is null || p.Length < 2)
                continue;
            var y = (float)p[0];
            var zStem = (float)p[1];
            if (zStem < clear.Z0 - 1e-3f || zStem > clear.Z1 + 1e-3f)
                continue;
            var inset = TShell + WallThickness * 0.5f + 0.02f;
            var limit = IsVaultedCompartment(source)
                ? HalfBeamInside(zStem, up0, inset)
                : MathF.Min(HalfBeamInside(zStem, up0, inset), HalfBeamInside(zStem, clear.Up1, inset));
            var lo = MathF.Max(clear.Y0, -limit);
            var hi = MathF.Min(clear.Y1, limit);
            y = hi >= lo ? Math.Clamp(y, lo, hi) : Math.Clamp(0f, clear.Y0, clear.Y1);
            var w = LockToWorld(y, up0, zStem, loa);
            pts.Add([w.X, up0, w.Z]);
        }

        return pts.Count >= 3 ? pts : null;
    }

    /// <summary>
    /// Hull-clipped plan footprint (y,z) → Cad points at floor. Follows fore taper instead of AABB squares.
    /// </summary>
    private static List<float[]> FootprintPlanRing(ClippedClear clear, float loa, float up0, float yInset, int samples = 16)
    {
        var ring = new List<float[]>(samples * 2 + 2);
        float ClipY(float y, float zStem)
        {
            var inset = yInset + WallThickness * 0.5f;
            var hb = IsVaultedClear(clear)
                ? HalfBeamInside(zStem, up0, inset)
                : MathF.Min(HalfBeamInside(zStem, up0, inset), HalfBeamInside(zStem, clear.Up1, inset));
            if (hb < 0.1f)
                hb = 0.1f;
            var lo = MathF.Max(clear.Y0, -hb);
            var hi = MathF.Min(clear.Y1, hb);
            return hi >= lo ? Math.Clamp(y, lo, hi) : Math.Clamp(0f, clear.Y0, clear.Y1);
        }

        for (var i = 0; i <= samples; i++)
        {
            var z = clear.Z0 + (clear.Z1 - clear.Z0) * i / samples;
            var w = LockToWorld(ClipY(clear.Y1, z), up0, z, loa);
            ring.Add([w.X, up0, w.Z]);
        }

        for (var i = samples; i >= 0; i--)
        {
            var z = clear.Z0 + (clear.Z1 - clear.Z0) * i / samples;
            var w = LockToWorld(ClipY(clear.Y0, z), up0, z, loa);
            ring.Add([w.X, up0, w.Z]);
        }

        return ring;
    }

    /// <summary>Clear AABB nested inside manufacturer IML (or OML for shell-mounted airlocks).</summary>
    private readonly record struct ClippedClear(
        float Y0,
        float Y1,
        float Up0,
        float Up1,
        float Z0,
        float Z1,
        bool WasClipped,
        bool Vaulted);

    private static ClippedClear ClipCompartmentToIml(LockCompartment comp, float up0, float up1,         bool shellOnOuter)
    {
        _ = shellOnOuter;
        var y0 = (float)comp.Y0;
        var y1 = (float)comp.Y1;
        var z0 = (float)comp.Z0;
        var z1 = (float)comp.Z1;
        (y0, y1, z0, z1) = CalypsoDrafting.CenterOnSpine(y0, y1, z0, z1);
        // Shell-mounted airlocks stay inside the plate. Nothing interior crosses the OML.
        var inset = TShell + 0.02f;
        var zA = MathF.Min(z0, z1);
        var zB = MathF.Max(z0, z1);
        const float step = 0.125f;
        var wantH = MathF.Max(0.5f, up1 - up0);
        var vaulted = IsVaultedCompartment(comp);

        // Push the forward face aft until the manufacturer crown clears this deck's floor+height
        // (lock notes like LOUNGE "clipped to hull" — AABB must not poke through the taper).
        float MinZWhereHeightAtLeast(float need)
        {
            for (var z = zA; z <= zB + 1e-4f; z += step)
            {
                if (HullHeightAt(z) - inset + 1e-3f >= need)
                    return z;
            }

            return zB + 1f;
        }

        if (!vaulted)
        {
            var zForFull = MinZWhereHeightAtLeast(up0 + wantH);
            if (zForFull <= zB)
                zA = MathF.Max(zA, zForFull);
            else
            {
                var zForFloor = MinZWhereHeightAtLeast(up0 + 0.5f);
                if (zForFloor <= zB)
                    zA = MathF.Max(zA, zForFloor);
            }
        }

        // Aft taper changes the local width only. FootprintPlanRing clips each
        // section independently so the stern does not narrow the fore hatches.
        if (CalypsoCad.Session.CalypsoInputs.UsesArr002 && comp.Id == "HOLD")
            return new ClippedClear(y0, y1, up0, up1, zA, zB, true, Session.CalypsoInputs.Crown);

        var halfBeam = float.PositiveInfinity;
        var height = float.PositiveInfinity;
        var midUp = (up0 + up1) * 0.5f;
        foreach (var z in SampleStations(zA, zB))
        {
            // Octagon athwart limit at floor/mid/ceiling — not rectangular beam×0.5 (corners poke on bow decks).
            var hbRect = HullBeamAt(z) * 0.5f - inset;
            var hbOct = vaulted
                ? HalfBeamInside(z, up0, inset)
                : MathF.Min(
                    HalfBeamInside(z, up0, inset),
                    MathF.Min(HalfBeamInside(z, up1, inset), HalfBeamInside(z, midUp, inset)));
            halfBeam = MathF.Min(halfBeam, MathF.Min(hbRect, hbOct));
            height = MathF.Min(height, HullHeightAt(z) - inset);
        }

        if (!float.IsFinite(halfBeam) || halfBeam < 0.25f)
            halfBeam = 0.25f;
        if (!float.IsFinite(height) || height < inset + 0.5f)
            height = inset + 0.5f;

        var keel = inset;
        var cy0 = MathF.Max(y0, -halfBeam);
        var cy1 = MathF.Min(y1, halfBeam);
        var side = MathF.Max(MathF.Abs(cy0), MathF.Abs(cy1));
        var crown = float.PositiveInfinity;
        var sole = float.NegativeInfinity;
        foreach (var z in SampleStations(zA, zB))
        {
            crown = MathF.Min(crown, MaxUpInside(z, side, inset));
            sole = MathF.Max(sole, MinUpInside(z, side, inset));
        }

        var cup0 = MathF.Max(up0, MathF.Max(keel, sole));
        var cup1 = vaulted
            ? up1
            : MathF.Min(up1, MathF.Min(height, crown));
        if (cy1 <= cy0)
        {
            var mid = (y0 + y1) * 0.5f;
            cy0 = MathF.Max(-halfBeam, mid - 0.25f);
            cy1 = MathF.Min(halfBeam, mid + 0.25f);
        }

        if (cup1 - cup0 < 0.45f)
        {
            // Stay under the octagon crown. Do not stretch back out to the rectangular section height.
            var cap = MathF.Min(height, float.IsFinite(crown) ? crown : height);
            var floor = MathF.Max(keel, float.IsFinite(sole) ? sole : keel);
            cup1 = cap;
            cup0 = MathF.Max(floor, MathF.Min(up0, cap - MathF.Min(wantH, MathF.Max(0.5f, cap - floor))));
            if (cup1 - cup0 < 0.45f)
                cup0 = MathF.Max(floor, cup1 - 0.5f);
        }

        var clipped = MathF.Abs(cy0 - y0) > 1e-3f
                      || MathF.Abs(cy1 - y1) > 1e-3f
                      || MathF.Abs(cup0 - up0) > 1e-3f
                      || MathF.Abs(cup1 - up1) > 1e-3f
                      || MathF.Abs(zA - MathF.Min(z0, z1)) > 1e-3f
                      || MathF.Abs(zB - MathF.Max(z0, z1)) > 1e-3f;
        return new ClippedClear(cy0, cy1, cup0, cup1, zA, zB, clipped, vaulted);
    }

    private static IEnumerable<float> SampleStations(float z0, float z1)
    {
        var a = MathF.Min(z0, z1);
        var b = MathF.Max(z0, z1);
        yield return a;
        yield return (a + b) * 0.5f;
        yield return b;
        foreach (var (z, _, _) in ActiveStations)
        {
            if (z > a && z < b)
                yield return z;
        }
    }

    private static float HullBeamAt(float zFromStem) => SampleLoft(zFromStem, station => station.Beam);

    private static float HullHeightAt(float zFromStem) => SampleLoft(zFromStem, station => station.H);

    private static float SampleLoft(float zFromStem, Func<(float Z, float Beam, float H), float> pick)
    {
        var stations = ActiveStations;
        if (zFromStem <= stations[0].Z)
            return pick(stations[0]);
        if (zFromStem >= stations[^1].Z)
            return pick(stations[^1]);
        for (var i = 0; i < stations.Length - 1; i++)
        {
            var a = stations[i];
            var b = stations[i + 1];
            if (zFromStem >= a.Z && zFromStem <= b.Z)
            {
                var t = (zFromStem - a.Z) / MathF.Max(1e-4f, b.Z - a.Z);
                return pick(a) + t * (pick(b) - pick(a));
            }
        }

        return pick(stations[^1]);
    }

    /// <summary>
    /// Soft assert: every space footprint stays inside manufacturer OML AABB at its stations
    /// (fore taper + midbody). Hard-fail only on gross poke-through.
    /// </summary>
    private static void AssertInteriorsInsideManufacturerHull(List<CadEntity> entities, float loa, float beam, float oah)
    {
        foreach (var space in entities.Where(e => string.Equals(e.Kind, "space", StringComparison.OrdinalIgnoreCase)))
        {
            if (space.Points is not { Count: >= 4 })
                continue;
            foreach (var p in space.Points)
            {
                if (p.Length < 3)
                    continue;
                var y = p[0];
                var upFloor = p[1];
                var zFromStem = loa * 0.5f - p[2];
                var upCeil = IsVaultedSpace(space)
                    ? VaultCeilingAt(space, y, upFloor, p[2], loa)
                    : upFloor + MathF.Max(0f, space.Height);
                if (!InsideHull(y, upFloor, zFromStem, 0.02f) || !InsideHull(y, upCeil, zFromStem, 0.02f))
                {
                    throw new InvalidOperationException(
                        $"Interior '{space.Name}' poke-through manufacturer hull at y={y:F3} up={upFloor:F3}..{upCeil:F3} zStem={zFromStem:F3}.");
                }
            }
        }

        foreach (var box in entities.Where(e => string.Equals(e.Kind, "box", StringComparison.OrdinalIgnoreCase)))
            AssertBoxInside(box, loa);

        foreach (var wall in entities.Where(e => string.Equals(e.Kind, "wall", StringComparison.OrdinalIgnoreCase)))
            AssertWallInside(wall, loa);

        _ = beam;
        _ = oah;
    }

    private static void AssertBoxInside(CadEntity box, float loa)
    {
        // Functional propulsion/thermal/docking modules are intentionally outside the
        // manufacturer OML. Interior installations remain subject to the hard containment gate.
        if (box.Properties is not null
            && box.Properties.TryGetValue("exterior", out var exterior)
            && exterior.ValueKind == JsonValueKind.True
            && box.Properties.TryGetValue("interiorOnly", out var interiorOnly)
            && interiorOnly.ValueKind == JsonValueKind.False)
            return;
        if (box.Points is not { Count: >= 2 })
            return;
        var c = box.Points[0];
        var h = box.Points[1];
        for (var ix = -1; ix <= 1; ix += 2)
        for (var iy = -1; iy <= 1; iy += 2)
        for (var iz = -1; iz <= 1; iz += 2)
        {
            var y = c[0] + ix * h[0];
            var up = c[1] + iy * h[1];
            var zFromStem = loa * 0.5f - (c[2] + iz * h[2]);
            if (!InsideHull(y, up, zFromStem, 0.02f))
            {
                throw new InvalidOperationException(
                    $"Solid '{box.Name}' poke-through manufacturer hull at y={y:F3} up={up:F3} zStem={zFromStem:F3}.");
            }
        }
    }

    private static void AssertWallInside(CadEntity wall, float loa)
    {
        var name = wall.Name ?? "";
        // Vacuum and cargo hatches ride the OML — coaming walls are allowed to meet the plate.
        if (name.StartsWith("hatch-host-", StringComparison.OrdinalIgnoreCase))
            return;
        if (wall.A is not { Length: >= 3 } a0 || wall.B is not { Length: >= 3 } b0)
            return;
        var floor = a0[1];
        var h = MathF.Max(0.5f, wall.Height);
        var halfT = MathF.Max(0.05f, wall.Thickness * 0.5f);
        var ax = a0[0];
        var az = a0[2];
        var bx = b0[0];
        var bz = b0[2];
        var dx = bx - ax;
        var dz = bz - az;
        var len = MathF.Sqrt(dx * dx + dz * dz);
        if (len < 1e-4f)
            return;
        var nx = -dz / len;
        var nz = dx / len;
        foreach (var t in new[] { -halfT, halfT })
        {
            var yA = ax + nx * t;
            var yB = bx + nx * t;
            var zA = az + nz * t;
            var zB = bz + nz * t;
            foreach (var up in new[] { floor, floor + h })
            {
                foreach (var (y, z) in new[] { (yA, zA), (yB, zB) })
                {
                    var zFromStem = loa * 0.5f - z;
                    if (!InsideHull(y, up, zFromStem, 0.015f))
                    {
                        throw new InvalidOperationException(
                            $"Wall '{wall.Name}' poke-through manufacturer hull at y={y:F3} up={up:F3} zStem={zFromStem:F3}.");
                    }
                }
            }
        }
    }

    internal static void SectionAtPublic(float z, out float halfB, out float halfH, out float mid, out float cx, out float cy)
    {
        if (Geometry.HullGeometry.Active is { } hull)
        {
            hull.SectionAt(z, out halfB, out halfH, out mid, out cx, out cy);
            return;
        }

        SectionAt(z, out halfB, out halfH, out mid, out cx, out cy);
    }

    private static void SectionAt(float z, out float halfB, out float halfH, out float mid, out float cx, out float cy)
    {
        var beam = MathF.Max(0.2f, HullBeamAt(z));
        var height = MathF.Max(0.2f, HullHeightAt(z));
        halfB = beam * 0.5f;
        halfH = height * 0.5f;
        // Spine pierce: loft verts are authored about OAH/2; halfH only shrinks the envelope.
        mid = ActiveOahMid;
        cx = MathF.Min(ActiveChamfer * (beam / 20f), halfB * 0.45f);
        cy = MathF.Min(ActiveChamfer * (height / 12f), halfH * 0.45f);
    }

    /// <summary>Athwart half-width of the octagon at this height, inside the plate by <paramref name="inset"/>.</summary>
    internal static float HalfBeamInsidePublic(float z, float up, float inset) =>
        Geometry.HullGeometry.Active?.HalfBeamInside(z, up, inset) ?? HalfBeamInside(z, up, inset);

    private static float HalfBeamInside(float z, float up, float inset)
    {
        if (Geometry.HullGeometry.Active is { Sections: not null } hull)
            return hull.HalfBeamInside(z, up, inset);
        SectionAt(z, out var halfB, out var halfH, out var mid, out var cx, out var cy);
        var local = up - mid;
        float half;
        if (local >= halfH - cy)
        {
            var t = Math.Clamp((local - (halfH - cy)) / MathF.Max(cy, 1e-4f), 0f, 1f);
            half = halfB - t * cx;
        }
        else if (local <= -halfH + cy)
        {
            var t = Math.Clamp(((-halfH + cy) - local) / MathF.Max(cy, 1e-4f), 0f, 1f);
            half = halfB - t * cx;
        }
        else
        {
            half = halfB;
        }

        return half - inset;
    }

    private static float MaxUpInside(float z, float y, float inset)
    {
        if (Geometry.HullGeometry.Active is { Sections: not null } hull && (Session.CalypsoInputs.Ramp && z<17 || z > ActiveStations[^2].Z))
        {
            var ring = hull.OuterOctagonRing(z);
            var a = ring[1];
            var b = ring[2];
            var t = Math.Clamp((MathF.Abs(y) - a.Y) / (b.Y - a.Y), 0f, 1f);
            return float.Lerp(a.Up, b.Up, t) - inset;
        }
        SectionAt(z, out var halfB, out var halfH, out var mid, out var cx, out var cy);
        return mid + LocalHalf(MathF.Abs(y), halfB, halfH, cx, cy) - inset;
    }

    private static float MinUpInside(float z, float y, float inset)
    {
        if (Geometry.HullGeometry.Active is { Sections: not null } hull && (Session.CalypsoInputs.Ramp && z<17 || z > ActiveStations[^2].Z))
        {
            var ring = hull.OuterOctagonRing(z);
            var a = ring[4];
            var b = ring[3];
            var t = Math.Clamp((MathF.Abs(y) - a.Y) / (b.Y - a.Y), 0f, 1f);
            return float.Lerp(a.Up, b.Up, t) + inset;
        }
        SectionAt(z, out var halfB, out var halfH, out var mid, out var cx, out var cy);
        return mid - LocalHalf(MathF.Abs(y), halfB, halfH, cx, cy) + inset;
    }

    private static float LocalHalf(float ay, float halfB, float halfH, float cx, float cy)
    {
        if (ay <= halfB - cx)
            return halfH;
        if (ay >= halfB)
            return halfH - cy;
        var t = (ay - (halfB - cx)) / MathF.Max(cx, 1e-4f);
        return halfH - t * cy;
    }

    private static bool InsideHull(float y, float up, float zFromStem, float slack)
    {
        var zMax = ActiveStations[^1].Z;
        if (zFromStem < -slack || zFromStem > zMax + slack)
            return false;
        if (MathF.Abs(y) > HalfBeamInside(zFromStem, up, 0f) + slack)
            return false;
        if (up > MaxUpInside(zFromStem, y, 0f) + slack)
            return false;
        if (up < MinUpInside(zFromStem, y, 0f) - slack)
            return false;
        return true;
    }

    /// <summary>DK-001 shirt-sleeves spine: ACCESS + CROSSING + CORR_P/S = one contiguous passageway.</summary>
    internal static bool IsPassagewaySpace(string? id) =>
        id is "ACCESS" or "CROSSING" or "CORR_P" or "CORR_S" or "STAIRS_P";

    private static bool IsStairwellSpace(string? id) =>
        string.Equals(id, "STAIRS_P", StringComparison.OrdinalIgnoreCase);

    private static bool IsVerticalCoreSpace(string? id) =>
        string.Equals(id, "STAIRS_P", StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, "ELEV_S", StringComparison.OrdinalIgnoreCase);

    private static bool IsVerticalVolumeName(string? id) =>
        string.Equals(id, "ENG", StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, "HOLD", StringComparison.OrdinalIgnoreCase)
        || IsVerticalCoreSpace(id);

    private static bool IsVaultedCompartment(LockCompartment? comp) =>
        (comp?.Id=="HOLD" && Session.CalypsoInputs.Crown) || comp?.Vault is not null
        || string.Equals(comp?.Id, "LOUNGE", StringComparison.OrdinalIgnoreCase);

    private static bool IsVaultedClear(ClippedClear clear) => clear.Vaulted;

    private static bool IsVaultedSpace(CadEntity? space) =>
        space?.Properties is not null
        && space.Properties.TryGetValue("vaulted", out var vaulted)
        && vaulted.ValueKind == JsonValueKind.True;

    private static float VaultCeilingAt(CadEntity space, float y, float floorY, float zWorld, float loa)
    {
        var nominal = floorY + MathF.Max(0.5f, space.Height);
        var zFromStem = loa * 0.5f - zWorld;
        var crown = MaxUpInside(zFromStem, y, TShell + WallThickness * 0.5f + 0.02f);
        return MathF.Min(nominal, crown);
    }

    private static void AddVaultedRoomWalls(
        List<CadEntity> entities,
        CadEntity space,
        int deck,
        float floorY,
        float height,
        float loa)
    {
        if (space.Points is not { Count: >= 4 } pts)
            return;

        var wallPts = pts;
        var area = 0f;
        for (var i = 0; i < wallPts.Count; i++)
        {
            var p = wallPts[i];
            var q = wallPts[(i + 1) % wallPts.Count];
            area += p[0] * q[2] - q[0] * p[2];
        }

        const float wallThickness = WallThickness;
        var wallOffset = wallThickness * 0.5f + 0.02f;
        for (var i = 0; i < wallPts.Count; i++)
        {
            var a0 = wallPts[i];
            var b0 = wallPts[(i + 1) % wallPts.Count];
            var dx = b0[0] - a0[0];
            var dz = b0[2] - a0[2];
            var len = MathF.Sqrt(dx * dx + dz * dz);
            if (len < 1e-4f)
                continue;

            var nx = (area >= 0f ? -dz : dz) / len;
            var nz = (area >= 0f ? dx : -dx) / len;
            var a = new[] { a0[0] + nx * wallOffset, floorY, a0[2] + nz * wallOffset };
            var b = new[] { b0[0] + nx * wallOffset, floorY, b0[2] + nz * wallOffset };
            var topA = VaultCeilingAt(space, a[0], floorY, a[2], loa);
            var topB = VaultCeilingAt(space, b[0], floorY, b[2], loa);
            var wallHeight = MathF.Min(topA, topB) - floorY;
            if (wallHeight < 0.45f)
                continue;

            entities.Add(new CadEntity
            {
                Kind = "wall",
                Name = $"w-{space.Name}-vault-{i}",
                LayerId = LayerWall,
                Level = deck,
                A = a,
                B = b,
                Thickness = wallThickness,
                Height = MathF.Min(wallHeight, MathF.Max(0.5f, height)),
                Properties = new Dictionary<string, JsonElement>
                {
                    ["vaulted"] = JsonSerializer.SerializeToElement(true),
                    ["boundaryRole"] = JsonSerializer.SerializeToElement("vaulted-lounge-partition"),
                    ["headroomProfile"] = JsonSerializer.SerializeToElement("manufacturer-hull-crown"),
                    ["nominalClearHeight"] = JsonSerializer.SerializeToElement(height),
                },
                Sides = new CadWallSides
                {
                    A = new CadWallSide { ShapeId = ShapeLining },
                    B = new CadWallSide { ShapeId = ShapeHullInt },
                },
            });
        }
    }

    private static bool IsCabinSpace(string? id) =>
        id?.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase) == true
        || id?.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase) == true;

    private static void AddRoomWalls(List<CadEntity> entities, CadEntity space, int deck, float floorY, float height, float loa)
    {
        _ = loa;
        if (space.Points is not { Count: >= 4 } pts)
            return;

        // The airlock plan rings are deliberately sampled at 250 mm so the
        // shell clip is stable, but those samples are not structural joints.
        // Keep long collinear boundary runs for the door derivation pass; a
        // one-segment (250 mm) wall cannot accept a 1 m hatch cut.
        var wallPts = space.Name?.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true
            ? CollapseCollinearRing(pts)
            : pts;
        if (wallPts.Count < 4)
            return;

        // Ordinary partitions sit inboard of the lock footprint so their slab stays
        // inside the manufacturer nest. C0n cabins are different: the lock footprint
        // is the finished clear envelope and its 80 mm wall stack is outside that
        // envelope, shared at the 2.0 m module boundaries. Applying the ordinary
        // 150 mm/inboard rule here was the source of the 1.58 m physical cabin width.
        var cabin = IsCabinSpace(space.Name);
        var wallThickness = cabin ? (float)InternalsLockCabinPatch.WallT : WallThickness;
        var wallOffset = cabin ? -wallThickness * 0.5f : WallThickness * 0.5f + 0.02f;
        var area = 0f;
        for (var i = 0; i < wallPts.Count; i++)
        {
            var p = wallPts[i];
            var q = wallPts[(i + 1) % wallPts.Count];
            area += p[0] * q[2] - q[0] * p[2];
        }

        for (var i = 0; i < wallPts.Count; i++)
        {
            var a0 = wallPts[i];
            var b0 = wallPts[(i + 1) % wallPts.Count];
            var dx = b0[0] - a0[0];
            var dz = b0[2] - a0[2];
            var len = MathF.Sqrt(dx * dx + dz * dz);
            if (len < 1e-4f)
                continue;
            var nx = (area >= 0f ? -dz : dz) / len;
            var nz = (area >= 0f ? dx : -dx) / len;
            float[] a = [a0[0] + nx * wallOffset, floorY, a0[2] + nz * wallOffset];
            float[] b = [b0[0] + nx * wallOffset, floorY, b0[2] + nz * wallOffset];
            entities.Add(new CadEntity
            {
                Kind = "wall",
                Name = $"w-{space.Name}-{i}",
                LayerId = LayerWall,
                Level = deck,
                A = a,
                B = b,
                Thickness = wallThickness,
                Height = height,
                Properties = IsVerticalVolumeName(space.Name)
                    ? new Dictionary<string, JsonElement>
                    {
                        ["boundaryVolume"] = JsonSerializer.SerializeToElement(space.Name),
                        ["boundaryRole"] = JsonSerializer.SerializeToElement(
                            IsVerticalCoreSpace(space.Name)
                                ? "full-height-vertical-circulation-wall"
                                : "full-height-volume-wall"),
                        ["volumeScope"] = JsonSerializer.SerializeToElement("vertical"),
                        ["verticalCore"] = JsonSerializer.SerializeToElement(space.Name ?? ""),
                    }
                    : null,
                Sides = new CadWallSides
                {
                    A = new CadWallSide { ShapeId = ShapeLining },
                    B = new CadWallSide { ShapeId = ShapeHullInt },
                },
            });
        }
    }

    private static List<float[]> CollapseCollinearRing(IReadOnlyList<float[]> points)
    {
        var result = points
            .Where(p => p is { Length: >= 3 })
            .Select(p => new[] { p[0], p[1], p[2] })
            .ToList();
        if (result.Count < 4)
            return result;

        var changed = true;
        while (changed && result.Count > 4)
        {
            changed = false;
            for (var i = 0; i < result.Count; i++)
            {
                var previous = result[(i + result.Count - 1) % result.Count];
                var current = result[i];
                var next = result[(i + 1) % result.Count];
                var abX = current[0] - previous[0];
                var abZ = current[2] - previous[2];
                var bcX = next[0] - current[0];
                var bcZ = next[2] - current[2];
                var cross = abX * bcZ - abZ * bcX;
                var dot = abX * bcX + abZ * bcZ;
                if (MathF.Abs(cross) > 1e-4f || dot < -1e-5f)
                    continue;

                result.RemoveAt(i);
                changed = true;
                break;
            }
        }

        return result;
    }

    /// <summary>
    /// Emit the HOLD as one continuous vertical volume. The aft boundary is split around
    /// the lock-defined cargo door; no room ring is allowed to cap that opening.
    /// </summary>
    private static void AddHoldVolumeWalls(
        List<CadEntity> entities,
        CadEntity space,
        int deck,
        float floorY,
        float height,
        float doorW,
        float doorH,
        float doorSill,
        IReadOnlyList<LockHatch> hatches,
        IReadOnlyList<float> deckUps,
        float loa)
    {
        _ = loa;
        if (space.Points is not { Count: >= 4 } pts)
            return;

        var area = 0f;
        for (var i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            var q = pts[(i + 1) % pts.Count];
            area += p[0] * q[2] - q[0] * p[2];
        }

        var halfT = WallThickness * 0.5f + 0.02f;
        var aftZ = pts.Min(p => p[2]);
        var foreZ = pts.Max(p => p[2]);
        // The clipped plan ring may coincide with the stern IML at the final station.
        // Set the cargo-door boundary just inboard so its wall thickness stays inside
        // the manufacturer hull rather than poking through the tapered shell.
        var aftWallZ = aftZ + MathF.Max(0.12f, halfT + 0.04f);
        for (var i = 0; i < pts.Count; i++)
        {
            var a0 = pts[i];
            var b0 = pts[(i + 1) % pts.Count];
            // The cargo-door edge is dealt with below so the clear opening remains real.
            if (MathF.Abs(a0[2] - aftZ) <= 0.08f && MathF.Abs(b0[2] - aftZ) <= 0.08f)
                continue;

            // HOLD is a single full-height pressure volume, but its three deck-level
            // corridor hatches are real rectangular apertures in the fore boundary.
            // Do not emit one uninterrupted wall and then place a second hatch-host
            // slab in front of it: that is the solid "mystery wall" seen in the viewer.
            if (MathF.Abs(a0[2] - foreZ) <= 0.08f && MathF.Abs(b0[2] - foreZ) <= 0.08f)
            {
                AddHoldForeBoundaryWithHatches(
                    a0[0], b0[0], foreZ, floorY, floorY + height, hatches, deckUps);
                continue;
            }

            AddVolumeWall(
                $"w-HOLD-{i}",
                [a0[0], floorY, a0[2]],
                [b0[0], floorY, b0[2]],
                height,
                isCargoDoorBoundary: false);
        }

        void AddHoldForeBoundaryWithHatches(
            float edgeA,
            float edgeB,
            float boundaryZ,
            float wallBase,
            float wallTop,
            IReadOnlyList<LockHatch> allHatches,
            IReadOnlyList<float> floors)
        {
            var x0 = MathF.Min(edgeA, edgeB);
            var x1 = MathF.Max(edgeA, edgeB);
            var cuts = allHatches
                .Where(h => h.Id?.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase) == true
                            && (string.Equals(h.From, "HOLD", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(h.To, "HOLD", StringComparison.OrdinalIgnoreCase)))
                .Select(h =>
                {
                    var center = LockToWorld((float)h.Y, 0f, (float)h.Z, loa);
                    var clearW = h.ClearW > 0 ? (float)h.ClearW : 2f;
                    var clearH = h.ClearH > 0 ? (float)h.ClearH : 2.2f;
                    var sill = DeckFloorForOpening(h.Deck, floors, (float)h.Up, clearH);
                    return (
                        X0: center.X - clearW * 0.5f,
                        X1: center.X + clearW * 0.5f,
                        Y0: sill,
                        Y1: sill + clearH,
                        Z: center.Z);
                })
                .Where(c => c.X1 > x0 + 0.02f
                            && c.X0 < x1 - 0.02f
                            && MathF.Abs(c.Z - boundaryZ) <= 0.18f)
                .Select(c => (
                    X0: MathF.Max(x0, c.X0),
                    X1: MathF.Min(x1, c.X1),
                    Y0: MathF.Max(wallBase, c.Y0),
                    Y1: MathF.Min(wallTop, c.Y1)))
                .Where(c => c.X1 - c.X0 > 0.05f && c.Y1 - c.Y0 > 0.05f)
                .OrderBy(c => c.X0)
                .ThenBy(c => c.Y0)
                .ToList();

            if (cuts.Count == 0)
            {
                AddVolumeWall(
                    "w-HOLD-fore-full",
                    [x0, wallBase, boundaryZ],
                    [x1, wallBase, boundaryZ],
                    wallTop - wallBase,
                    isCargoDoorBoundary: false);
                return;
            }

            // Rectangular cell decomposition of the boundary minus the hatch
            // rectangles.  Every remaining cell is still full-height pressure
            // boundary material; only the scheduled clear rectangles are absent.
            var xs = new List<float> { x0, x1 };
            var ys = new List<float> { wallBase, wallTop };
            foreach (var cut in cuts)
            {
                xs.Add(cut.X0);
                xs.Add(cut.X1);
                ys.Add(cut.Y0);
                ys.Add(cut.Y1);
            }

            xs = xs.Distinct().OrderBy(v => v).ToList();
            ys = ys.Distinct().OrderBy(v => v).ToList();
            var segment = 0;
            for (var xi = 0; xi < xs.Count - 1; xi++)
            {
                var xa = xs[xi];
                var xb = xs[xi + 1];
                if (xb - xa < 0.05f)
                    continue;
                for (var yi = 0; yi < ys.Count - 1; yi++)
                {
                    var ya = ys[yi];
                    var yb = ys[yi + 1];
                    if (yb - ya < 0.05f)
                        continue;
                    var cx = (xa + xb) * 0.5f;
                    var cy = (ya + yb) * 0.5f;
                    if (cuts.Any(c => cx > c.X0 + 0.01f && cx < c.X1 - 0.01f
                                      && cy > c.Y0 + 0.01f && cy < c.Y1 - 0.01f))
                        continue;

                    AddVolumeWall(
                        $"w-HOLD-fore-{segment++:00}",
                        [xa, ya, boundaryZ],
                        [xb, ya, boundaryZ],
                        yb - ya,
                        isCargoDoorBoundary: false);
                }
            }
        }

        var ends = CalypsoCad.Session.CalypsoInputs.UsesArr002
            ? pts.Where(p => MathF.Abs(p[2] - aftZ) <= 0.08f).ToList() : pts;
        var xMin = ends.Min(p => p[0]);
        var xMax = ends.Max(p => p[0]);
        var surround = CalypsoCad.Session.CalypsoInputs.UsesArr002 ? WallThickness : 0;
        var doorHalf = MathF.Min(MathF.Max(0f, doorW * 0.5f + surround), MathF.Max(0f, (xMax - xMin) * 0.5f - 0.1f));
        var doorTop = MathF.Min(floorY + height, doorSill + MathF.Max(0f, doorH) + surround);
        var top = floorY + height;
        if (doorHalf > 0.05f)
        {
            if (-doorHalf > xMin + 0.05f)
            {
                AddVolumeWall(
                    "w-HOLD-aft-port",
                    [xMin, floorY, aftWallZ],
                    [-doorHalf, floorY, aftWallZ],
                    MathF.Max(0.2f, doorTop - floorY),
                    isCargoDoorBoundary: true);
            }

            if (doorHalf < xMax - 0.05f)
            {
                AddVolumeWall(
                    "w-HOLD-aft-stbd",
                    [doorHalf, floorY, aftWallZ],
                    [xMax, floorY, aftWallZ],
                    MathF.Max(0.2f, doorTop - floorY),
                    isCargoDoorBoundary: true);
            }

            if (top > doorTop + 0.2f)
            {
                AddVolumeWall(
                    "w-HOLD-aft-head",
                    [-doorHalf, doorTop, aftWallZ],
                    [doorHalf, doorTop, aftWallZ],
                    top - doorTop,
                    isCargoDoorBoundary: true);
            }
        }

        void AddVolumeWall(string name, float[] a, float[] b, float wallHeight, bool isCargoDoorBoundary)
        {
            var dx = b[0] - a[0];
            var dz = b[2] - a[2];
            var len = MathF.Sqrt(dx * dx + dz * dz);
            if (len < 1e-4f || wallHeight < 0.2f)
                return;

            var nx = (area >= 0f ? -dz : dz) / len;
            var nz = (area >= 0f ? dx : -dx) / len;
            var aa = new[] { a[0] + nx * halfT, a[1], a[2] + nz * halfT };
            var bb = new[] { b[0] + nx * halfT, b[1], b[2] + nz * halfT };
            entities.Add(new CadEntity
            {
                Kind = "wall",
                Name = name,
                LayerId = LayerWall,
                Level = deck,
                A = aa,
                B = bb,
                Thickness = WallThickness,
                Height = wallHeight,
                Properties = new Dictionary<string, JsonElement>
                {
                    ["boundaryVolume"] = JsonSerializer.SerializeToElement("HOLD"),
                    ["boundaryRole"] = JsonSerializer.SerializeToElement("full-height-volume-wall"),
                    ["volumeScope"] = JsonSerializer.SerializeToElement("vertical"),
                    ["cargoDoorBoundary"] = JsonSerializer.SerializeToElement(isCargoDoorBoundary),
                },
                Sides = new CadWallSides
                {
                    A = new CadWallSide { ShapeId = ShapeLining },
                    B = new CadWallSide { ShapeId = ShapeHullInt },
                },
            });
        }
    }

    /// <summary>
    /// Close the small authoring seams left between adjacent room footprints.
    ///
    /// The lock deliberately gives clear room dimensions, with a nominal module gap
    /// reserved for the partition.  Each room still owns its own lining ring, so the
    /// two rings can leave a narrow slit if they are emitted independently.  A real
    /// pressure compartment cannot rely on that slit being "small": add one shared
    /// partition across every near-adjacent non-passage pair.  Ordinary passage
    /// spaces are excluded by design; the vertical stair core is included because
    /// it is a pressure-boundary enclosure, not an open corridor.
    /// </summary>
    private static void AddCompartmentBoundaryClosures(List<CadEntity> entities)
    {
        const float maxSeamGap = 0.25f;
        const float minimumOverlap = 0.5f;
        var spaces = entities
            .Where(e => string.Equals(e.Kind, "space", StringComparison.OrdinalIgnoreCase)
                        && (!IsPassagewaySpace(e.Name) || IsVerticalCoreSpace(e.Name))
                        && !string.Equals(e.Name, "HOLD", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(e.Name, "ENG", StringComparison.OrdinalIgnoreCase))
            .ToList();

        for (var i = 0; i < spaces.Count; i++)
        {
            if (!TrySpaceBounds(spaces[i], out var aMin, out var aMax))
                continue;

            for (var j = i + 1; j < spaces.Count; j++)
            {
                var a = spaces[i];
                var b = spaces[j];
                if (a.Level != b.Level || !TrySpaceBounds(b, out var bMin, out var bMax))
                    continue;

                var zOverlap = MathF.Min(aMax.Z, bMax.Z) - MathF.Max(aMin.Z, bMin.Z);
                var xOverlap = MathF.Min(aMax.X, bMax.X) - MathF.Max(aMin.X, bMin.X);

                if (zOverlap >= minimumOverlap)
                {
                    if (aMax.X <= bMin.X)
                        AddSharedBoundaryWall(entities, a, b, BoundaryAxis.X, bMin.X - aMax.X,
                            (aMax.X + bMin.X) * 0.5f,
                            MathF.Max(aMin.Z, bMin.Z), MathF.Min(aMax.Z, bMax.Z));
                    else if (bMax.X <= aMin.X)
                        AddSharedBoundaryWall(entities, b, a, BoundaryAxis.X, aMin.X - bMax.X,
                            (bMax.X + aMin.X) * 0.5f,
                            MathF.Max(aMin.Z, bMin.Z), MathF.Min(aMax.Z, bMax.Z));
                }

                if (xOverlap >= minimumOverlap)
                {
                    if (aMax.Z <= bMin.Z)
                        AddSharedBoundaryWall(entities, a, b, BoundaryAxis.Z, bMin.Z - aMax.Z,
                            (aMax.Z + bMin.Z) * 0.5f,
                            MathF.Max(aMin.X, bMin.X), MathF.Min(aMax.X, bMax.X));
                    else if (bMax.Z <= aMin.Z)
                        AddSharedBoundaryWall(entities, b, a, BoundaryAxis.Z, aMin.Z - bMax.Z,
                            (bMax.Z + aMin.Z) * 0.5f,
                            MathF.Max(aMin.X, bMin.X), MathF.Min(aMax.X, bMax.X));
                }
            }
        }

        static bool TrySpaceBounds(CadEntity space, out Vector3 min, out Vector3 max)
        {
            if (space.Points is not { Count: >= 3 } points)
            {
                min = default;
                max = default;
                return false;
            }

            min = new Vector3(float.PositiveInfinity);
            max = new Vector3(float.NegativeInfinity);
            foreach (var point in points)
            {
                if (point.Length < 3)
                    continue;
                var p = new Vector3(point[0], point[1], point[2]);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }

            return float.IsFinite(min.X) && float.IsFinite(max.X);
        }

        static void AddSharedBoundaryWall(
            List<CadEntity> entities,
            CadEntity from,
            CadEntity to,
            BoundaryAxis axis,
            float gap,
            float seam,
            float span0,
            float span1)
        {
            if (gap < -0.01f || gap > maxSeamGap || span1 - span0 < minimumOverlap)
                return;

            var floor = MathF.Max(SpaceFloor(from), SpaceFloor(to));
            var head = MathF.Min(floor + MathF.Max(0.5f, from.Height), floor + MathF.Max(0.5f, to.Height));
            var height = head - floor;
            if (height < 0.5f)
                return;

            var first = string.CompareOrdinal(from.Name, to.Name) <= 0 ? from.Name : to.Name;
            var second = string.CompareOrdinal(from.Name, to.Name) <= 0 ? to.Name : from.Name;
            var name = $"shared-compartment-wall-d{from.Level}-{first}-{second}-{axis}";
            if (entities.Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)))
                return;

            var a = axis == BoundaryAxis.X
                ? new Vector3(seam, floor, span0)
                : new Vector3(span0, floor, seam);
            var b = axis == BoundaryAxis.X
                ? new Vector3(seam, floor, span1)
                : new Vector3(span1, floor, seam);
            var thickness = MathF.Max(WallThickness, gap + 0.02f);
            var wall = new CadEntity
            {
                Kind = "wall",
                Name = name,
                LayerId = LayerWall,
                Level = from.Level,
                A = CadVec.ToArray(a),
                B = CadVec.ToArray(b),
                Thickness = thickness,
                Height = height,
                Sides = new CadWallSides
                {
                    A = new CadWallSide { ShapeId = ShapeLining },
                    B = new CadWallSide { ShapeId = ShapeHullInt },
                },
            };
            wall.Properties ??= new Dictionary<string, JsonElement>();
            wall.Properties["boundaryRole"] = JsonSerializer.SerializeToElement("shared-compartment-closure");
            wall.Properties["compartmentA"] = JsonSerializer.SerializeToElement(from.Name ?? "");
            wall.Properties["compartmentB"] = JsonSerializer.SerializeToElement(to.Name ?? "");
            wall.Properties["seamGapBeforeM"] = JsonSerializer.SerializeToElement(gap);
            entities.Add(wall);
        }

        static float SpaceFloor(CadEntity space) =>
            space.Points is { Count: > 0 } points
                ? points.Min(p => p.Length > 1 ? p[1] : float.NaN)
                : 0f;

    }

    /// <summary>True when the hatch leaf faces fore/aft (lock ±Z); host wall runs athwart in CAD (+X).</summary>
    private static bool HatchNormalFacesForeAft(string? normal)
    {
        if (string.IsNullOrWhiteSpace(normal))
            return false;
        var n = normal.Trim();
        if (n.Contains("fore", StringComparison.OrdinalIgnoreCase)
            || n.Contains("aft", StringComparison.OrdinalIgnoreCase))
            return true;
        if (n.Contains('Z', StringComparison.OrdinalIgnoreCase)
            && !n.Contains('Y', StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static List<float[]> BuildHatchFootprint(Vector3 center, float clearW, float clearH, string? normal)
    {
        var halfW = clearW * 0.5f;
        var halfD = WallThickness * 0.55f;
        var sill = center.Y - clearH * 0.5f;
        Vector3 a, b;
        if (HatchNormalFacesForeAft(normal))
        {
            a = new Vector3(center.X - halfW, sill, center.Z);
            b = new Vector3(center.X + halfW, sill, center.Z);
        }
        else
        {
            a = new Vector3(center.X, sill, center.Z - halfW);
            b = new Vector3(center.X, sill, center.Z + halfW);
        }

        var dir = b - a;
        dir.Y = 0;
        if (dir.LengthSquared() < 1e-6f)
            dir = Vector3.UnitZ;
        else
            dir = Vector3.Normalize(dir);
        var perp = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY)) * halfD;
        return
        [
            CadVec.ToArray(a - perp),
            CadVec.ToArray(b - perp),
            CadVec.ToArray(b + perp),
            CadVec.ToArray(a + perp),
        ];
    }

    private static CadEntity MakeHatchWall(string id, int deck, Vector3 center, float clearW, float clearH, string? normal)
    {
        Vector3 a, b;
        var half = clearW * 0.5f;
        if (HatchNormalFacesForeAft(normal))
        {
            a = center + new Vector3(-half, 0f, 0f);
            b = center + new Vector3(half, 0f, 0f);
        }
        else
        {
            a = center + new Vector3(0f, 0f, -half);
            b = center + new Vector3(0f, 0f, half);
        }

        a = new Vector3(a.X, center.Y - clearH * 0.5f, a.Z);
        b = new Vector3(b.X, center.Y - clearH * 0.5f, b.Z);
        return new CadEntity
        {
            Kind = "wall",
            Name = $"hatch-host-{id}",
            LayerId = LayerWall,
            Level = deck,
            A = CadVec.ToArray(a),
            B = CadVec.ToArray(b),
            Thickness = WallThickness,
            Height = clearH,
            Sides = new CadWallSides
            {
                A = new CadWallSide { ShapeId = ShapeLining },
                B = new CadWallSide { ShapeId = ShapeHullExt },
            },
        };
    }

    /// <summary>Snaps personnel/cargo hatches onto real partition walls so OpeningDerivation cuts walkable gaps.</summary>
    private static void IntegrateInteriorHatches(
        List<CadEntity> entities,
        float loa,
        IReadOnlyList<float> deckUps)
    {
        _ = loa;
        var hostsToRemove = new HashSet<Guid>();
        foreach (var opening in entities.Where(e => string.Equals(e.Kind, "opening", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var connects = ShipCad.GetOpeningConnects(opening);
            var isOuterAirlock = opening.Name?.StartsWith("D3-", StringComparison.OrdinalIgnoreCase) == true
                                 && connects.Any(c => c.StartsWith("AIRLOCK_B_", StringComparison.OrdinalIgnoreCase));
            if (opening.Name?.StartsWith("D3-", StringComparison.OrdinalIgnoreCase) == true
                && !isOuterAirlock)
                continue;
            // PASS-* / HOLD-* are normally BH cutouts — dedicated hosts, never snap onto
            // cabin walls.  The bridge aft door is the deliberate exception: it must also
            // cut the BRIDGE room boundary that coincides with the BOW-COLLISION BH.
            var isBridgeAccess = opening.Name?.StartsWith("PASS-BRIDGE-", StringComparison.OrdinalIgnoreCase) == true
                                 && connects.Any(c => string.Equals(c, "BRIDGE", StringComparison.OrdinalIgnoreCase));
            if ((opening.Name?.StartsWith("PASS-", StringComparison.OrdinalIgnoreCase) == true && !isBridgeAccess)
                || opening.Name?.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase) == true)
                continue;
            if (connects.Count < 2
                || (connects.Any(c => string.Equals(c, "SPACE", StringComparison.OrdinalIgnoreCase))
                    && !isOuterAirlock))
                continue;

            var center = OpeningFootprintCenter(opening);
            CadEntity? bestWall = null;
            var bestDist = float.MaxValue;
            Vector3 bestA = default;
            Vector3 bestB = default;
            foreach (var wall in entities.Where(w => string.Equals(w.Kind, "wall", StringComparison.OrdinalIgnoreCase)))
            {
                if (wall.Name?.StartsWith("hatch-host-", StringComparison.OrdinalIgnoreCase) == true)
                    continue;
                if (!TryParsePartitionWallSpace(wall.Name, out var spaceName))
                    continue;
                if (!connects.Any(c => string.Equals(c, spaceName, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (wall.A is not { Length: >= 3 } || wall.B is not { Length: >= 3 })
                    continue;
                var a = CadVec.FromArray(wall.A);
                var b = CadVec.FromArray(wall.B);
                // ENG/HOLD are single tall spaces (deck 0) with multi-deck CORR doors — match by
                // vertical overlap, not deck index alone.
                if (wall.Level != opening.Level && !WallSpansOpeningDeck(wall, a, b, opening))
                    continue;
                var d = PointToSegmentDistanceXZ(center, a, b);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestWall = wall;
                    bestA = a;
                    bestB = b;
                }
            }

            // CORR has no partition walls — ENG/HOLD doors snap farther onto chamber faces.
            var maxSnap = opening.Name?.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase) == true
                          || opening.Name?.StartsWith("ENG-", StringComparison.OrdinalIgnoreCase) == true
                          || isBridgeAccess
                ? 4.5f
                : 2.75f;
            if (bestWall is null || bestDist > maxSnap)
                continue;

            var along = OpeningClearWidthAlongWall(opening, bestA, bestB);
            var mid = (bestA + bestB) * 0.5f;
            var dir = bestB - bestA;
            dir.Y = 0;
            var len = dir.Length();
            if (len < 0.2f)
                continue;
            dir /= len;
            var half = Math.Min(len * 0.48f, Math.Max(0.35f, along * 0.5f));
            var sill = DeckFloorForOpening(opening.Level, deckUps, OpeningFootprintCenter(opening).Y, opening.Height);
            var pA = new Vector3(mid.X, sill, mid.Z) - dir * half;
            var pB = new Vector3(mid.X, sill, mid.Z) + dir * half;
            var perp = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY)) * (WallThickness * 0.55f);
            opening.Footprint =
            [
                CadVec.ToArray(pA - perp),
                CadVec.ToArray(pB - perp),
                CadVec.ToArray(pB + perp),
                CadVec.ToArray(pA + perp),
            ];
            opening.HostWallId = bestWall.Id;
            opening.Properties ??= new Dictionary<string, JsonElement>();
            opening.Properties["deckSillUp"] = JsonSerializer.SerializeToElement(sill);

            var orphan = entities.FirstOrDefault(e =>
                string.Equals(e.Name, $"hatch-host-{opening.Name}", StringComparison.OrdinalIgnoreCase));
            if (orphan is not null)
                hostsToRemove.Add(orphan.Id);
        }

        if (hostsToRemove.Count > 0)
            entities.RemoveAll(e => hostsToRemove.Contains(e.Id));

        EnsurePassageOpeningHosts(entities, loa, deckUps);
    }

    /// <summary>
    /// Contiguous-passage BH openings must keep a live <see cref="CadEntity.HostWallId"/> after
    /// <see cref="OpeningDerivation"/> splits end-cap walls (esp. CORR_S).
    /// </summary>
    private static void EnsurePassageOpeningHosts(
        List<CadEntity> entities,
        float loa,
        IReadOnlyList<float> deckUps)
    {
        _ = loa;
        foreach (var opening in entities.Where(e =>
                     string.Equals(e.Kind, "opening", StringComparison.OrdinalIgnoreCase)
                     && IsStructuralPunchOpening(e.Name)).ToList())
        {
            var connects = ShipCad.GetOpeningConnects(opening);
            var isBridgeAccess = opening.Name?.StartsWith("PASS-BRIDGE-", StringComparison.OrdinalIgnoreCase) == true
                                 && connects.Any(c => string.Equals(c, "BRIDGE", StringComparison.OrdinalIgnoreCase));
            var hostOk = opening.HostWallId is { } hid
                         && entities.Any(e => e.Id == hid
                                              && (e.Name?.StartsWith("hatch-host-", StringComparison.OrdinalIgnoreCase) == true
                                                  || e.Name?.StartsWith("w-AIRLOCK_", StringComparison.OrdinalIgnoreCase) == true
                                                  || (isBridgeAccess
                                                      && e.Name?.StartsWith("w-BRIDGE-", StringComparison.OrdinalIgnoreCase) == true)));
            if (hostOk)
                continue;

            // HOLD access hatches are already represented as apertures in the
            // generated full-height fore boundary.  Reusing a live HOLD wall
            // as the semantic host keeps the topology valid without adding a
            // second solid hatch-host slab that fills the aperture.
            if (opening.Name?.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase) == true
                && TryAssignPreSplitHoldHost(entities, opening))
                continue;

            var center = OpeningCenterAtDeckSill(opening, deckUps);
            var clearW = OpeningClearWidthHint(opening);
            var clearH = opening.Height > 0.5f ? opening.Height : 2.15f;
            // Prefer lock footprint orientation already on the opening; default athwart for PASS.
            var normal = opening.Name!.StartsWith("D1-P", StringComparison.OrdinalIgnoreCase) ? "-Y"
                : opening.Name.StartsWith("D1-S", StringComparison.OrdinalIgnoreCase) ? "+Y"
                : opening.Name.StartsWith("D2-", StringComparison.OrdinalIgnoreCase) ? "+Zaft"
                : "+Zaft";
            var host = MakeHatchWall(opening.Name!, opening.Level, center, clearW, clearH, normal);
            entities.Add(host);
            opening.HostWallId = host.Id;
            opening.Footprint = BuildHatchFootprint(center, clearW, clearH, normal);
            opening.Properties ??= new Dictionary<string, JsonElement>();
            opening.Properties["deckSillUp"] = JsonSerializer.SerializeToElement(center.Y - clearH * 0.5f);
        }
    }

    private static bool TryAssignPreSplitHoldHost(List<CadEntity> entities, CadEntity opening)
    {
        var candidates = entities.Where(e =>
            e.Kind == "wall"
            && e.Properties is not null
            && e.Properties.TryGetValue("boundaryVolume", out var volume)
            && volume.ValueKind == JsonValueKind.String
            && string.Equals(volume.GetString(), "HOLD", StringComparison.OrdinalIgnoreCase)
            && e.Properties.TryGetValue("cargoDoorBoundary", out var cargo)
            && cargo.ValueKind == JsonValueKind.False)
            .ToList();
        var host = candidates
            .Where(e => e.Name?.StartsWith("w-HOLD-fore-", StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(e => HoldHostDistance(e, opening))
            .FirstOrDefault()
            ?? candidates.OrderBy(e => HoldHostDistance(e, opening)).FirstOrDefault();
        if (host is null)
            return false;

        opening.HostWallId = host.Id;
        opening.Properties ??= new Dictionary<string, JsonElement>();
        opening.Properties["preSplitBoundary"] = JsonSerializer.SerializeToElement(true);
        return true;
    }

    private static float HoldHostDistance(CadEntity wall, CadEntity opening)
    {
        if (wall.A is not { Length: >= 3 } a
            || wall.B is not { Length: >= 3 } b
            || opening.Footprint is not { Count: >= 3 } footprint)
            return float.MaxValue;

        var centerX = footprint.Average(p => p[0]);
        var centerY = footprint.Average(p => p[1]);
        var centerZ = footprint.Average(p => p[2]);
        var x0 = MathF.Min(a[0], b[0]);
        var x1 = MathF.Max(a[0], b[0]);
        var z0 = MathF.Min(a[2], b[2]);
        var z1 = MathF.Max(a[2], b[2]);
        var dx = centerX < x0 ? x0 - centerX : centerX > x1 ? centerX - x1 : 0f;
        var dz = centerZ < z0 ? z0 - centerZ : centerZ > z1 ? centerZ - z1 : 0f;
        var y0 = MathF.Min(a[1], b[1]);
        var y1 = y0 + MathF.Max(0.5f, wall.Height);
        var dy = centerY < y0 ? y0 - centerY : centerY > y1 ? centerY - y1 : 0f;
        return dx + dz + dy * 0.25f;
    }

    private static bool IsStructuralPunchOpening(string? name) =>
        name is not null
        && (name.StartsWith("PASS-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D1-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D2-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase));

    /// <summary>Any opening whose host was split away gets a dedicated hatch-host (no orphans).</summary>
    private static void EnsureLiveOpeningHosts(
        List<CadEntity> entities,
        float loa,
        IReadOnlyList<float> deckUps)
    {
        _ = loa;
        foreach (var opening in entities.Where(e =>
                     string.Equals(e.Kind, "opening", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (opening.Name is null)
                continue;
            var hostOk = opening.HostWallId is { } hid && entities.Any(e => e.Id == hid);
            if (hostOk)
                continue;
            var center = OpeningCenterAtDeckSill(opening, deckUps);
            var clearW = OpeningClearWidthHint(opening);
            var clearH = opening.Height > 0.5f ? opening.Height : 2.1f;
            var normal = "+Zaft";
            var host = MakeHatchWall(opening.Name, opening.Level, center, clearW, clearH, normal);
            entities.Add(host);
            opening.HostWallId = host.Id;
            opening.Properties ??= new Dictionary<string, JsonElement>();
            opening.Properties["deckSillUp"] = JsonSerializer.SerializeToElement(center.Y - clearH * 0.5f);
        }
    }

    private static Vector3 OpeningCenterAtDeckSill(CadEntity opening, IReadOnlyList<float> deckUps)
    {
        var plan = OpeningFootprintCenter(opening);
        var sill = DeckFloorForOpening(
            opening.Level,
            deckUps,
            plan.Y,
            opening.Height > 0.5f ? opening.Height : 2.1f);
        return new Vector3(plan.X, sill + MathF.Max(0.5f, opening.Height) * 0.5f, plan.Z);
    }

    private static float DeckFloorForOpening(
        int deck,
        IReadOnlyList<float> deckUps,
        float fallback,
        float clearH)
    {
        var index = deck + 1;
        if (index >= 0 && index < deckUps.Count && float.IsFinite(deckUps[index]))
            return deckUps[index];

        // Fallback for a future non-deck hatch: preserve an existing sill if it was
        // already authored, otherwise interpret the legacy reference as a centreline.
        return fallback - MathF.Max(0.5f, clearH) * 0.5f;
    }

    /// <summary>True when a tall single-space wall (ENG/HOLD) covers the opening's deck elevation.</summary>
    private static bool WallSpansOpeningDeck(CadEntity wall, Vector3 a, Vector3 b, CadEntity opening)
    {
        var sill = MathF.Min(a.Y, b.Y);
        var head = sill + MathF.Max(wall.Height, 0.5f);
        var mid = opening.Footprint is { Count: > 0 }
            ? OpeningFootprintCenter(opening).Y
            : sill + 1f;
        var half = opening.Height > 0.5f ? opening.Height * 0.5f : 1.1f;
        return mid + half > sill + 0.05f && mid - half < head - 0.05f;
    }

    private static float OpeningClearWidthHint(CadEntity opening)
    {
        if (opening.Properties is not null
            && opening.Properties.TryGetValue("clearW", out var cw)
            && cw.ValueKind == System.Text.Json.JsonValueKind.Number)
            return MathF.Max(0.8f, (float)cw.GetDouble());
        if (opening.Footprint is { Count: >= 2 })
        {
            var a = CadVec.FromArray(opening.Footprint[0]);
            var b = CadVec.FromArray(opening.Footprint[1]);
            var d = Vector3.Distance(new Vector3(a.X, 0, a.Z), new Vector3(b.X, 0, b.Z));
            if (d > 0.4f)
                return d;
        }

        return 2.0f;
    }

    private static void AddPassagewayHatchFrames(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa,
        IReadOnlyList<float> deckUps)
    {
        foreach (var hatch in lockDoc.Hatches ?? [])
        {
            var id = hatch.Id ?? "";
            // No floating jamb forest: PASS/HOLD are BH cutouts; D3 vacuum; D1/D2 airlock leaves.
            // Keep frames for room↔corridor doors only.
            if (string.Equals(hatch.To, "SPACE", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("D3-", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("D1-", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("D2-", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("PASS-", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase))
                continue;
            var clearW = hatch.ClearW > 0 ? (float)hatch.ClearW : 0.9f;
            var clearH = hatch.ClearH > 0 ? (float)hatch.ClearH : 2.1f;
            // TryAddBar/AddFrameBar consume the lock datum (athwart Y, up, and
            // stem station Z) and perform the lock→world transform exactly once.
            // Passing the already-transformed c here mirrored every frame in Z,
            // which is why cabin hatch frames appeared detached from their doors.
            var y = (float)hatch.Y;
            var zFromStem = (float)hatch.Z;
            var sill = DeckFloorForOpening(hatch.Deck, deckUps, (float)hatch.Up, clearH);
            var up = sill + clearH * 0.5f;
            var frameH = MathF.Max(1.6f, MathF.Min(clearH, 2.25f));
            var jamb = 0.07f;
            var sillHu = 0.05f;
            var lintelHu = 0.06f;
            var meta = new StructuralSolidMeta(
                StructuralRoles.ThrustStructure, $"hatch-{hatch.Id}", StationZ: zFromStem, DeckUp: sill);
            if (HatchNormalFacesForeAft(hatch.Normal))
            {
                TryAddBar(entities, loa, $"outfit-hatch-jamb-{hatch.Id}-port",
                    y - clearW * 0.5f - jamb, up, zFromStem, jamb, frameH * 0.5f, jamb, meta: meta);
                TryAddBar(entities, loa, $"outfit-hatch-jamb-{hatch.Id}-stbd",
                    y + clearW * 0.5f + jamb, up, zFromStem, jamb, frameH * 0.5f, jamb, meta: meta);
                TryAddBar(entities, loa, $"outfit-hatch-sill-{hatch.Id}",
                    y, sill + sillHu, zFromStem, clearW * 0.5f + jamb, sillHu, jamb, meta: meta);
                TryAddBar(entities, loa, $"outfit-hatch-lintel-{hatch.Id}",
                    y, sill + frameH - lintelHu, zFromStem, clearW * 0.5f + jamb, lintelHu, jamb, meta: meta);
            }
            else
            {
                TryAddBar(entities, loa, $"outfit-hatch-jamb-{hatch.Id}-fore",
                    y, up, zFromStem + clearW * 0.5f + jamb, jamb, frameH * 0.5f, jamb, meta: meta);
                TryAddBar(entities, loa, $"outfit-hatch-jamb-{hatch.Id}-aft",
                    y, up, zFromStem - clearW * 0.5f - jamb, jamb, frameH * 0.5f, jamb, meta: meta);
                TryAddBar(entities, loa, $"outfit-hatch-sill-{hatch.Id}",
                    y, sill + sillHu, zFromStem, jamb, sillHu, clearW * 0.5f + jamb, meta: meta);
                TryAddBar(entities, loa, $"outfit-hatch-lintel-{hatch.Id}",
                    y, sill + frameH - lintelHu, zFromStem, jamb, lintelHu, clearW * 0.5f + jamb, meta: meta);
            }
        }
    }

    private static bool TryParsePartitionWallSpace(string? wallName, out string spaceName)
    {
        spaceName = "";
        if (wallName is null || !wallName.StartsWith("w-", StringComparison.OrdinalIgnoreCase))
            return false;
        var rest = wallName[2..];
        var dash = rest.LastIndexOf('-');
        if (dash <= 0)
            return false;
        spaceName = rest[..dash];
        return spaceName.Length > 0;
    }

    private static Vector3 OpeningFootprintCenter(CadEntity opening)
    {
        if (opening.Footprint is not { Count: > 0 } fp)
            return Vector3.Zero;
        var sum = Vector3.Zero;
        foreach (var p in fp)
            sum += CadVec.FromArray(p);
        return sum / fp.Count;
    }

    private static float OpeningClearWidthAlongWall(CadEntity opening, Vector3 wallA, Vector3 wallB)
    {
        var scheduledWidth = ShipCad.GetClearWidth(opening, 0f);
        if (scheduledWidth > 0.3f)
            return scheduledWidth;

        if (opening.Footprint is not { Count: >= 3 } fp)
            return 1f;
        var dir = wallB - wallA;
        dir.Y = 0;
        if (dir.LengthSquared() < 1e-6f)
            return 1f;
        dir = Vector3.Normalize(dir);
        var minT = float.PositiveInfinity;
        var maxT = float.NegativeInfinity;
        foreach (var p in fp)
        {
            var v = CadVec.FromArray(p) - wallA;
            v.Y = 0;
            var t = Vector3.Dot(v, dir);
            minT = MathF.Min(minT, t);
            maxT = MathF.Max(maxT, t);
        }

        if (!float.IsFinite(minT) || maxT - minT < 0.3f)
            return MathF.Max(0.9f, opening.Height > 0 ? 1f : 1f);
        return maxT - minT;
    }

    private static float PointToSegmentDistanceXZ(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        ab.Y = 0;
        var len2 = ab.LengthSquared();
        if (len2 < 1e-8f)
            return Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(a.X, a.Z));
        var t = Math.Clamp(Vector3.Dot(p - a, ab) / len2, 0f, 1f);
        var proj = a + ab * t;
        return Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(proj.X, proj.Z));
    }

    /// <summary>
    /// Manufacturer CAD JSON (docs/manufacturer) is the outer hull. Map PAD AABB into Cad
    /// (+X stbd, +Y up from keel, +Z bow), scaling if manufacturer envelope ≠ lock envelope.
    /// </summary>
    private static bool TryBuildManufacturerHullMeshes(
        float lockLoa,
        float lockBeam,
        float lockOah,
        out CadEntity oml,
        out CadEntity? iml)
    {
        oml = null!;
        iml = null;
        string? path = null;
        foreach (var p in CandidateHullCadPaths())
        {
            if (File.Exists(p))
            {
                path = p;
                break;
            }
        }

        if (path is null)
            return false;

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        if (!root.TryGetProperty("points", out var pointsEl) || !root.TryGetProperty("faces", out var facesEl))
            return false;

        var mfgLoa = lockLoa;
        var mfgBeam = lockBeam;
        var mfgOah = lockOah;
        if (root.TryGetProperty("envelope", out var env))
        {
            if (env.TryGetProperty("LOA", out var eLoa))
                mfgLoa = eLoa.GetSingle();
            if (env.TryGetProperty("BEAM", out var eBeam))
                mfgBeam = eBeam.GetSingle();
            if (env.TryGetProperty("OAH", out var eOah))
                mfgOah = eOah.GetSingle();
        }

        var manufacturerPad = 0.5f;
        if (root.TryGetProperty("envelope", out env)
            && env.TryGetProperty("PAD", out var ePad)
            && ePad.ValueKind == JsonValueKind.Number)
            manufacturerPad = ePad.GetSingle();

        var sx = mfgBeam > 1e-3f ? lockBeam / mfgBeam : 1f;
        var sy = mfgOah > 1e-3f ? lockOah / mfgOah : 1f;
        var sz = mfgLoa > 1e-3f ? lockLoa / mfgLoa : 1f;

        var byId = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var p in pointsEl.EnumerateArray())
        {
            var id = p.GetProperty("id").GetString();
            if (id is null || id == "O")
                continue;
            var mx = p.GetProperty("x").GetSingle();
            var my = p.GetProperty("y").GetSingle();
            var mz = p.GetProperty("z").GetSingle();
            // Manufacturer (X aft→stem/forward, Y port→stbd, Z keel→crown with PAD)
            // → Cad (+X stbd from CL, +Y up from keel, +Z bow from midship)
            var x = (my - manufacturerPad - mfgBeam * 0.5f) * sx;
            var y = (mz - manufacturerPad) * sy;
            var z = ((mx - manufacturerPad) - mfgLoa * 0.5f) * sz;
            byId[id] = new Vector3(x, y, z);
        }

        if (!TryBuildShellMesh(byId, facesEl, "OML", LayerHull, ShapeHullExt, exterior: true, path, sx, sy, sz, out oml))
            return false;
        // Manufacturer faces are loft strips only — close stem (and aft ring) so the bow is not an open tube.
        AppendManufacturerEndCaps(root, byId, oml, "OML");

        if (TryBuildShellMesh(byId, facesEl, "IML", LayerHull, ShapeHullInt, exterior: false, path, sx, sy, sz, out var imlMesh)
            || TryBuildShellMeshFromRings(root, byId, "IML", LayerHull, ShapeHullInt, exterior: false, path, sx, sy, sz, out imlMesh))
        {
            AppendManufacturerEndCaps(root, byId, imlMesh, "IML");
            iml = imlMesh;
        }

        return true;
    }

    /// <summary>
    /// Manufacturer JSON loft faces omit stem/aft end plates. Cap rings so orbit reads a closed hull,
    /// not a crushed open tube at the bow.
    /// </summary>
    private static void AppendManufacturerEndCaps(
        JsonElement root,
        Dictionary<string, Vector3> byId,
        CadEntity mesh,
        string shellName)
    {
        if (mesh.MeshVertices is null || mesh.MeshIndices is null)
            return;
        if (!root.TryGetProperty("rings", out var ringsRoot)
            || !ringsRoot.TryGetProperty(shellName, out var ringsEl)
            || ringsEl.ValueKind != JsonValueKind.Array)
            return;

        List<string>? stemIds = null;
        List<string>? aftIds = null;
        foreach (var ring in ringsEl.EnumerateArray())
        {
            var id = ring.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            if (!ring.TryGetProperty("vertIds", out var vids))
                continue;
            var ids = vids.EnumerateArray().Select(e => e.GetString()).Where(s => s is not null).Cast<string>().ToList();
            if (ids.Count < 3)
                continue;
            if (string.Equals(id, "ST0", StringComparison.OrdinalIgnoreCase)
                || ids.Exists(v => v.Contains(".ST0.", StringComparison.OrdinalIgnoreCase)))
                stemIds = ids;
            if (string.Equals(id, "AFT", StringComparison.OrdinalIgnoreCase)
                || ids.Exists(v => v.Contains(".AFT.", StringComparison.OrdinalIgnoreCase)))
                aftIds = ids;
        }

        var indexOf = new Dictionary<(int, int, int), int>();
        for (var i = 0; i < mesh.MeshVertices.Count; i++)
        {
            var v = mesh.MeshVertices[i];
            if (v.Length < 3)
                continue;
            indexOf[((int)MathF.Round(v[0] * 1000f), (int)MathF.Round(v[1] * 1000f), (int)MathF.Round(v[2] * 1000f))] = i;
        }

        int AddVert(Vector3 v)
        {
            var key = (
                (int)MathF.Round(v.X * 1000f),
                (int)MathF.Round(v.Y * 1000f),
                (int)MathF.Round(v.Z * 1000f));
            if (indexOf.TryGetValue(key, out var existing))
                return existing;
            var i = mesh.MeshVertices.Count;
            indexOf[key] = i;
            mesh.MeshVertices.Add([v.X, v.Y, v.Z]);
            return i;
        }

        void CapRing(IReadOnlyList<string> ids, Vector3 outwardHint)
        {
            var ring = new List<Vector3>(ids.Count);
            foreach (var vid in ids)
            {
                if (!byId.TryGetValue(vid, out var p))
                    return;
                ring.Add(p);
            }

            if (ring.Count < 3)
                return;

            if (CalypsoCad.Session.CalypsoInputs.UsesArr002 && outwardHint.Z < 0)
            {
                var door = root.GetProperty("door");
                var w = door.GetProperty("DOOR_W").GetSingle();
                var h = door.GetProperty("DOOR_H").GetSingle();
                var sill = door.GetProperty("SILL").GetSingle();
                const float x = 0;
                // Gross transom rebate. The fixed sill, keys and header reduce this to the clear aperture.

                var (points, triangles) = PolygonWithHolesExtrude.TriangulateOuterMinusRectHoles(
                    ring.Select(v => (v.X, v.Y)).ToList(),
                    Session.CalypsoInputs.Ramp ?
                    [[(-7.5f,-.31f),(-7.5f,.25f),(7.5f,.25f),(7.5f,-.31f)],
                     [(-8.02f,.25f),(-8.02f,8.75f),(8.02f,8.75f),(8.02f,.25f)],
                     [(-7.05f,8.75f),(-7.05f,9.35f),(7.05f,9.35f),(7.05f,8.75f)]] :
                    [[(x-w/2,sill), (x-w/2,sill+h), (x+w/2,sill+h), (x+w/2,sill)]], shellName);
                Vector3 At(int i) => new(points[i].Y, points[i].Up, ring[0].Z);
                foreach (var (a, b, c) in triangles)
                {
                    var normal = Vector3.Cross(At(b) - At(a), At(c) - At(a));
                    var same = Vector3.Dot(normal, outwardHint) >= 0;
                    mesh.MeshIndices.AddRange([AddVert(At(a)), AddVert(At(same ? b : c)), AddVert(At(same ? c : b))]);
                }
                return;
            }
            var centroid = Vector3.Zero;
            foreach (var p in ring)
                centroid += p;
            centroid /= ring.Count;

            var cIdx = AddVert(centroid);
            for (var i = 0; i < ring.Count; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % ring.Count];
                var n = Vector3.Cross(a - centroid, b - centroid);
                var iA = AddVert(a);
                var iB = AddVert(b);
                if (Vector3.Dot(n, outwardHint) >= 0f)
                {
                    mesh.MeshIndices.Add(cIdx);
                    mesh.MeshIndices.Add(iA);
                    mesh.MeshIndices.Add(iB);
                }
                else
                {
                    mesh.MeshIndices.Add(cIdx);
                    mesh.MeshIndices.Add(iB);
                    mesh.MeshIndices.Add(iA);
                }
            }
        }

        if (stemIds is not null)
            CapRing(stemIds, Vector3.UnitZ); // bow / +Z
        if (aftIds is not null)
            CapRing(aftIds, -Vector3.UnitZ); // stern / −Z (cargo door still punched by openings later)

        if (mesh.Properties is not null)
            mesh.Properties["triangleCount"] = JsonSerializer.SerializeToElement(mesh.MeshIndices.Count / 3);
    }

    /// <summary>
    /// Manufacturer JSON lofts OML faces only; IML is rings+points. Loft IML rings so interiors have a nest shell.
    /// </summary>
    private static bool TryBuildShellMeshFromRings(
        JsonElement root,
        Dictionary<string, Vector3> byId,
        string shellName,
        Guid layer,
        Guid shape,
        bool exterior,
        string sourcePath,
        float sx,
        float sy,
        float sz,
        out CadEntity mesh)
    {
        mesh = null!;
        if (!root.TryGetProperty("rings", out var ringsRoot)
            || !ringsRoot.TryGetProperty(shellName, out var ringsEl)
            || ringsEl.ValueKind != JsonValueKind.Array)
            return false;

        var rings = new List<List<string>>();
        foreach (var ring in ringsEl.EnumerateArray())
        {
            if (!ring.TryGetProperty("vertIds", out var vids))
                continue;
            var ids = vids.EnumerateArray().Select(e => e.GetString()).Where(s => s is not null).Cast<string>().ToList();
            if (ids.Count >= 3)
                rings.Add(ids);
        }

        if (rings.Count < 2)
            return false;

        var verts = new List<float[]>();
        var inds = new List<int>();
        var indexOf = new Dictionary<(int, int, int), int>();

        int AddVert(Vector3 v)
        {
            var key = (
                (int)MathF.Round(v.X * 1000f),
                (int)MathF.Round(v.Y * 1000f),
                (int)MathF.Round(v.Z * 1000f));
            if (indexOf.TryGetValue(key, out var existing))
                return existing;
            var i = verts.Count;
            indexOf[key] = i;
            verts.Add([v.X, v.Y, v.Z]);
            return i;
        }

        for (var r = 0; r < rings.Count - 1; r++)
        {
            var a = rings[r];
            var b = rings[r + 1];
            var n = Math.Min(a.Count, b.Count);
            for (var i = 0; i < n; i++)
            {
                var j = (i + 1) % n;
                if (!byId.TryGetValue(a[i], out var a0)
                    || !byId.TryGetValue(a[j], out var a1)
                    || !byId.TryGetValue(b[j], out var b1)
                    || !byId.TryGetValue(b[i], out var b0))
                    continue;
                var i0 = AddVert(a0);
                var i1 = AddVert(a1);
                var i2 = AddVert(b1);
                var i3 = AddVert(b0);
                inds.Add(i0); inds.Add(i1); inds.Add(i2);
                inds.Add(i0); inds.Add(i2); inds.Add(i3);
            }
        }

        if (inds.Count < 3)
            return false;

        mesh = new CadEntity
        {
            Kind = "mesh",
            Name = exterior ? "ext-oml-hull" : "int-iml-hull",
            LayerId = layer,
            ShapeId = shape,
            Color = exterior ? [0.42f, 0.50f, 0.58f] : [0.62f, 0.64f, 0.66f],
            MeshVertices = verts,
            MeshIndices = inds,
            Properties = new Dictionary<string, JsonElement>
            {
                [ShipPropertyKeys.Exterior] = JsonSerializer.SerializeToElement(exterior),
                ["source"] = JsonSerializer.SerializeToElement($"CAL-HULL-CAD-001.json {shellName} rings loft"),
                ["sourcePath"] = JsonSerializer.SerializeToElement(Path.GetFileName(sourcePath)),
                ["triangleCount"] = JsonSerializer.SerializeToElement(inds.Count / 3),
                ["scale"] = JsonSerializer.SerializeToElement(new[] { sx, sy, sz }),
                ["role"] = JsonSerializer.SerializeToElement(
                    exterior
                        ? "outer hull (manufacturer OML)"
                        : "inner mold line — interiors nest inside this"),
            },
        };
        return true;
    }

    private static bool TryBuildShellMesh(
        Dictionary<string, Vector3> byId,
        JsonElement facesEl,
        string shellName,
        Guid layer,
        Guid shape,
        bool exterior,
        string sourcePath,
        float sx,
        float sy,
        float sz,
        out CadEntity mesh)
    {
        mesh = null!;
        var verts = new List<float[]>();
        var inds = new List<int>();
        var indexOf = new Dictionary<(int, int, int), int>();

        int AddVert(Vector3 v)
        {
            var key = (
                (int)MathF.Round(v.X * 1000f),
                (int)MathF.Round(v.Y * 1000f),
                (int)MathF.Round(v.Z * 1000f));
            if (indexOf.TryGetValue(key, out var existing))
                return existing;
            var i = verts.Count;
            indexOf[key] = i;
            verts.Add([v.X, v.Y, v.Z]);
            return i;
        }

        foreach (var face in facesEl.EnumerateArray())
        {
            if (!face.TryGetProperty("shell", out var shell) ||
                !string.Equals(shell.GetString(), shellName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!face.TryGetProperty("verts", out var vids))
                continue;
            var ids = vids.EnumerateArray().Select(e => e.GetString()).Where(s => s is not null).Cast<string>().ToList();
            if (ids.Count < 3)
                continue;
            var poly = new List<Vector3>();
            foreach (var id in ids)
            {
                if (!byId.TryGetValue(id, out var v))
                {
                    poly.Clear();
                    break;
                }

                poly.Add(v);
            }

            if (poly.Count < 3)
                continue;

            var i0 = AddVert(poly[0]);
            for (var i = 1; i + 1 < poly.Count; i++)
            {
                inds.Add(i0);
                inds.Add(AddVert(poly[i]));
                inds.Add(AddVert(poly[i + 1]));
            }
        }

        if (inds.Count < 3)
            return false;

        var name = exterior ? "ext-oml-hull" : "int-iml-hull";
        mesh = new CadEntity
        {
            Kind = "mesh",
            Name = name,
            LayerId = layer,
            ShapeId = shape,
            Color = exterior ? [0.42f, 0.50f, 0.58f] : [0.62f, 0.64f, 0.66f],
            MeshVertices = verts,
            MeshIndices = inds,
            Properties = new Dictionary<string, JsonElement>
            {
                [ShipPropertyKeys.Exterior] = JsonSerializer.SerializeToElement(exterior),
                ["source"] = JsonSerializer.SerializeToElement($"CAL-HULL-CAD-001.json {shellName} faces"),
                ["sourcePath"] = JsonSerializer.SerializeToElement(Path.GetFileName(sourcePath)),
                ["triangleCount"] = JsonSerializer.SerializeToElement(inds.Count / 3),
                ["scale"] = JsonSerializer.SerializeToElement(new[] { sx, sy, sz }),
                ["role"] = JsonSerializer.SerializeToElement(
                    exterior
                        ? "outer hull (manufacturer OML)"
                        : "inner mold line — interiors nest inside this"),
            },
        };
        return true;
    }

    private static IEnumerable<string> CandidateHullCadPaths() => [CalypsoCad.Session.CalypsoInputs.Hull];

    /// <summary>Faceted octagon loft from lock hullLoft stations (self-contained when manufacturer JSON absent).</summary>
    private static bool TryBuildHullMeshesFromLockLoft(
        CalypsoLockDocument lockDoc,
        float loa,
        float oah,
        out CadEntity oml,
        out CadEntity? iml)
    {
        oml = null!;
        iml = null;
        var stations = lockDoc.HullLoft?.Stations;
        if (stations is not { Count: >= 2 })
            return false;

        oml = BuildLoftMeshFromStations(stations, loa, oah, inset: 0f, "ext-oml-hull", ShapeHullExt, exterior: true);
        iml = BuildLoftMeshFromStations(stations, loa, oah, inset: TShell, "int-iml-hull", ShapeHullInt, exterior: false);
        return true;
    }

    private static CadEntity BuildLoftMeshFromStations(
        List<LockHullStation> stations,
        float loa,
        float oah,
        float inset,
        string name,
        Guid shape,
        bool exterior)
    {
        var rings = new List<List<Vector3>>(stations.Count);
        foreach (var st in stations)
        {
            var hb = MathF.Max(0.15f, (float)st.HalfBeam - inset);
            var hh = MathF.Max(0.15f, (float)st.HalfHeight - inset);
            var z = (float)st.ZFromStem;
            var locals = st.Verts is { Count: >= 8 }
                ? st.Verts.Select(v => ScaleVertTowardCenter(v, (float)st.HalfBeam, (float)st.HalfHeight, inset, oah)).ToList()
                : OctagonVerts(hb, hh, oah);
            rings.Add(locals.Select(v => LockToWorld(v.X, v.Y, z, loa)).ToList());
        }

        var verts = new List<float[]>();
        var inds = new List<int>();
        var indexOf = new Dictionary<(int, int, int), int>();

        int AddVert(Vector3 v)
        {
            var key = (
                (int)MathF.Round(v.X * 1000f),
                (int)MathF.Round(v.Y * 1000f),
                (int)MathF.Round(v.Z * 1000f));
            if (indexOf.TryGetValue(key, out var existing))
                return existing;
            var i = verts.Count;
            indexOf[key] = i;
            verts.Add([v.X, v.Y, v.Z]);
            return i;
        }

        for (var r = 0; r + 1 < rings.Count; r++)
        {
            var a = rings[r];
            var b = rings[r + 1];
            var n = Math.Min(a.Count, b.Count);
            for (var i = 0; i < n; i++)
            {
                var i1 = (i + 1) % n;
                var a0 = AddVert(a[i]);
                var a1 = AddVert(a[i1]);
                var b0 = AddVert(b[i]);
                var b1 = AddVert(b[i1]);
                inds.Add(a0);
                inds.Add(b0);
                inds.Add(a1);
                inds.Add(a1);
                inds.Add(b0);
                inds.Add(b1);
            }
        }

        // Stem + aft caps (fan)
        void Cap(List<Vector3> ring, bool reverse)
        {
            if (ring.Count < 3)
                return;
            var i0 = AddVert(ring[0]);
            for (var i = 1; i + 1 < ring.Count; i++)
            {
                var ia = AddVert(ring[i]);
                var ib = AddVert(ring[i + 1]);
                if (reverse)
                {
                    inds.Add(i0);
                    inds.Add(ib);
                    inds.Add(ia);
                }
                else
                {
                    inds.Add(i0);
                    inds.Add(ia);
                    inds.Add(ib);
                }
            }
        }

        Cap(rings[0], reverse: true);
        Cap(rings[^1], reverse: false);

        return new CadEntity
        {
            Kind = "mesh",
            Name = name,
            LayerId = LayerHull,
            ShapeId = shape,
            Color = exterior ? [0.42f, 0.50f, 0.58f] : [0.62f, 0.64f, 0.66f],
            MeshVertices = verts,
            MeshIndices = inds,
            Properties = new Dictionary<string, JsonElement>
            {
                [ShipPropertyKeys.Exterior] = JsonSerializer.SerializeToElement(exterior),
                ["source"] = JsonSerializer.SerializeToElement("CAL-INT-GA-001.json hullLoft"),
                ["triangleCount"] = JsonSerializer.SerializeToElement(inds.Count / 3),
            },
        };
    }

    private static Vector2 ScaleVertTowardCenter(LockHullVert v, float halfBeam, float halfHeight, float inset, float oah)
    {
        var mid = oah * 0.5f;
        var sx = halfBeam > 1e-3f ? MathF.Max(0.15f, halfBeam - inset) / halfBeam : 1f;
        var sy = halfHeight > 1e-3f ? MathF.Max(0.15f, halfHeight - inset) / halfHeight : 1f;
        return new Vector2((float)v.Y * sx, mid + ((float)v.Up - mid) * sy);
    }

    private static List<Vector2> OctagonVerts(float halfBeam, float halfHeight, float oah)
    {
        var cx = MathF.Min(ActiveChamfer * (halfBeam * 2f / 20f), halfBeam * 0.45f);
        var cy = MathF.Min(ActiveChamfer * (halfHeight * 2f / 12f), halfHeight * 0.45f);
        var mid = oah * 0.5f;
        return
        [
            new(-halfBeam + cx, mid + halfHeight),
            new(halfBeam - cx, mid + halfHeight),
            new(halfBeam, mid + halfHeight - cy),
            new(halfBeam, mid - halfHeight + cy),
            new(halfBeam - cx, mid - halfHeight),
            new(-halfBeam + cx, mid - halfHeight),
            new(-halfBeam, mid - halfHeight + cy),
            new(-halfBeam, mid + halfHeight - cy),
        ];
    }

    public static string DescribeLock()
    {
        var doc = LoadLock();
        var env = doc.Envelope;
        string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        var lines = new List<string>
        {
            $"LOA={N(env?.Loa ?? 0)} BEAM={N(env?.Beam ?? 0)} OAH={N(env?.Oah ?? 0)}",
            $"decks m1={N(doc.Decks?.M1 ?? 0)} d0={N(doc.Decks?.D0 ?? 0)} d1={N(doc.Decks?.D1 ?? 0)} roomH={N(doc.Decks?.RoomH ?? 0)}",
            "compartments=" + string.Join(",", (doc.Compartments ?? []).Select(c => c.Id).Concat((doc.Airlocks ?? []).Select(a => a.Id))),
            "hatches=" + string.Join(",", (doc.Hatches ?? []).Select(h => h.Id)),
            "frames=" + string.Join(",", doc.Frames?.StationIds ?? doc.HullLoft?.Stations?.Select(s => s.Id) ?? []),
            "outfit=" + string.Join(",", (doc.Outfit ?? []).Select(o => $"{o.Compartment}:{o.Role}")),
        };
        var hold = doc.Hold;
        if (hold is not null)
            lines.Add($"door={N(hold.DoorW)}x{N(hold.DoorH)} sill={N(hold.Sill)}");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Embeds loft / decks / station keys into <see cref="CadDocument.Properties"/> so drafting
    /// consumers operate on one CAD model (lock remains generate input only).
    /// </summary>
    private static void StampDraftingAuthority(CadDocument cad, CalypsoLockDocument lockDoc)
    {
        cad.Properties ??= new Dictionary<string, JsonElement>();
        cad.Properties["decks"] = JsonSerializer.SerializeToElement(new
        {
            m1 = lockDoc.Decks?.M1 is > 0 ? lockDoc.Decks.M1 : 0.5,
            d0 = lockDoc.Decks?.D0 is > 0 ? lockDoc.Decks.D0 : 4.4,
            d1 = lockDoc.Decks?.D1 is > 0 ? lockDoc.Decks.D1 : 8.0,
            roomH = lockDoc.Decks?.RoomH is > 1 ? lockDoc.Decks.RoomH : 3.2,
            tPlate = lockDoc.Decks?.TPlate is > 0.02 ? lockDoc.Decks.TPlate : 0.1,
        });

        if (lockDoc.Stations is not null)
        {
            var stations = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            void Put(string key, double? value)
            {
                if (value is > 0)
                    stations[key] = value.Value;
            }

            Put("Z_BRIDGE_AFT", lockDoc.Stations.ZBridgeAft);
            Put("Z_CROSS_FORE", lockDoc.Stations.ZCrossFore);
            Put("Z_CROSS_AFT", lockDoc.Stations.ZCrossAft);
            Put("Z_CREW_AFT", lockDoc.Stations.ZCrewAft);
            Put("Z_ENG_FORE", lockDoc.Stations.ZEngFore);
            Put("Z_ENG_AFT", lockDoc.Stations.ZEngAft);
            if (stations.Count > 0)
                cad.Properties["stations"] = JsonSerializer.SerializeToElement(stations);
        }

        if (lockDoc.HullLoft?.Stations is { Count: > 0 } loftStations)
        {
            cad.Properties["hullLoft"] = JsonSerializer.SerializeToElement(new
            {
                stations = loftStations.Select(s => new
                {
                    id = s.Id,
                    zFromStem = s.ZFromStem,
                    halfBeam = s.HalfBeam,
                    halfHeight = s.HalfHeight,
                    verts = (s.Verts ?? []).Select(v => new { y = v.Y, up = v.Up }),
                }),
            });
        }

        cad.Properties["draftingModel"] = JsonSerializer.SerializeToElement("calypso.cadjson");
    }

    private static void UseLoftStations(CalypsoLockDocument lockDoc)
    {
        var envelope = lockDoc.Envelope
                       ?? throw new InvalidOperationException("Lock missing envelope");
        var oah = RequirePositive(envelope.Oah, "envelope.OAH");
        ActiveOahMid = (oah + (float)envelope.BottomUp * 2) * 0.5f;
        ActiveChamfer = envelope.Chamfer > 0d ? (float)envelope.Chamfer :
                        throw new InvalidOperationException("Lock missing envelope.CHAMFER");

        var stations = lockDoc.HullLoft?.Stations;
        if (stations is not { Count: >= 2 })
            throw new InvalidOperationException("Lock missing hullLoft.stations; no fallback hull is permitted");

        ActiveStations = stations
            .OrderBy(s => s.ZFromStem)
            .Select(s => ((float)s.ZFromStem, (float)(s.HalfBeam * 2.0), (float)(s.HalfHeight * 2.0)))
            .ToArray();

        // Semantic hull authority — generators should prefer Geometry.HullGeometry over these statics.
        Geometry.HullGeometry.SetActive(new Geometry.HullGeometry(ActiveStations, ActiveOahMid)
        {
            Sections = CalypsoCad.Session.CalypsoInputs.UsesArr002
                ? stations.OrderBy(s => s.ZFromStem).Select(s => s.Verts is { Count: 8 } verts
                    ? verts.Select(v => ((float)v.Y, (float)v.Up)).ToArray()
                    : throw new InvalidDataException($"Expected eight loft vertices at {s.Id}")).ToArray()
                : null
        });
    }

    private static StructuralTopology BuildStructuralTopology(CalypsoLockDocument lockDoc, float loa)
    {
        var web = lockDoc.Frames?.WebM is > 0 ? (float)lockDoc.Frames.WebM : 0.15f;
        var depth = lockDoc.Frames?.DepthM is > 0 ? (float)lockDoc.Frames.DepthM : 0.25f;
        var tBh = lockDoc.Structure?.TBh is > 0.05 ? (float)lockDoc.Structure.TBh : 0.15f;
        var frameBay = lockDoc.Frames?.BayM is > 0.5
            ? (float)lockDoc.Frames.BayM
            : CalypsoDrafting.DefaultFrameBayM;
        var tPlate = lockDoc.Decks?.TPlate is > 0.02 ? (float)lockDoc.Decks.TPlate : 0.1f;
        var deckUps = DeckStructureElevations(lockDoc);
        var circ = lockDoc.Circulation;
        var corrInner = circ?.CorrInner is > 0 ? (float)circ.CorrInner : 5f;
        var corrOuter = circ?.CorrOuter is > 0 ? (float)circ.CorrOuter : 7f;
        var corrW = circ?.CorrW is > 0 ? (float)circ.CorrW : 2f;

        var holdComp = lockDoc.Compartments?.FirstOrDefault(c =>
            string.Equals(c.Id, "HOLD", StringComparison.OrdinalIgnoreCase));
        if (holdComp is null)
            throw new InvalidOperationException("Lock missing HOLD compartment");
        var holdFore = lockDoc.Hold?.CatwalkFore is > 0
            ? (float)lockDoc.Hold.CatwalkFore
            : (float)holdComp.Z0;
        var holdAft = (float)holdComp.Z1;

        // Station-driven schedule: BH anchors first, ring frames fill spans (max pitch = bay).
        var bhFaces = CalypsoBulkheads.BuildSchedule(loa, BulkheadStationMap(lockDoc));
        var schedule = FrameSchedule.Create(
            loa,
            frameBay,
            bhFaces.Select(b => (b.Id, b.ZStem)).ToList());
        var frames = FrameSchedule.OrdinaryRingFrames(schedule)
            .Select(s => (s.Id, s.ZStem, BowAligned: s.ZStem < 18f))
            .ToList();

        return new StructuralTopology
        {
            Loa = loa,
            Web = web,
            Depth = depth,
            TBh = tBh,
            FrameBay = frameBay,
            TPlate = tPlate,
            DeckUps = deckUps,
            FrameStations = frames,
            OpenAtriumSpans = CollectOpenAtriumSpans(lockDoc),
            VerticalWellSpans = CollectVerticalWellSpans(lockDoc),
            CoreOpenings = CalypsoCad.Session.CalypsoInputs.UsesArr002
                ? lockDoc.Compartments!.Where(c => IsVerticalCoreSpace(c.Id)).OrderBy(c => c.Y0)
                    .Select(c => ((float)c.Z0, (float)c.Z1, (float)c.Y0, (float)c.Y1)).ToList()
                : [],
            HoldFore = holdFore,
            HoldAft = holdAft,
            HoldDoorBand = 1.5f,
            CorrInner = corrInner,
            CorrOuter = corrOuter,
            CorrW = corrW,
            ZStart = frameBay,
            ZEnd = loa - TShell - 0.2f,
            SandwichDecks =
            [
                (-1, deckUps[0]),
                (0, deckUps[1]),
                (1, deckUps[2]),
            ],
        };
    }

    private static List<StructuralJoint> AddStructure(
        List<CadEntity> entities, CalypsoLockDocument lockDoc, float loa, float beam, float oah)
    {
        _ = beam;
        _ = oah;
        ResetStructureMeshValidations();
        FrameContourEmitLog.Reset();
        var topo = BuildStructuralTopology(lockDoc, loa);
        var bhStationMap = BulkheadStationMap(lockDoc);
        var hold = lockDoc.Hold
                   ?? throw new InvalidOperationException("Lock missing hold access definition");
        var doorW = RequirePositive(hold.DoorW, "hold.DOOR_W");
        var doorH = RequirePositive(hold.DoorH, "hold.DOOR_H");
        var sill = RequirePositive(hold.Sill, "hold.SILL");
        var apron = Session.CalypsoInputs.Crown ? 0 : RequirePositive(hold.ApronD, "hold.APRON_D");

        // Layout before frame internals — walls may fabricate later from the same definitions.
        var compartmentLayout = BuildCompartmentLayout(lockDoc, topo, bhStationMap);

        // Semantic pipeline: define assemblies → generate geometry → validate → publish via entities list.
        return Generation.ShipGenerationPipeline.RunStructure(
            entities,
            loa,
            topo,
            bhStationMap,
            (z, margin) => CollectAthwartPassageGaps(lockDoc, z, margin),
            (z, margin) => CollectHatchWebPortals(lockDoc, z, margin, topo.DeckUps),
            doorW,
            doorH,
            sill,
            apron,
            TShell,
            compartmentLayout);
    }

    /// <summary>
    /// Shared compartment / circulation layout for structure + later partition emit.
    /// </summary>
    private static Layout.CompartmentLayout BuildCompartmentLayout(
        CalypsoLockDocument lockDoc,
        StructuralTopology topo,
        IReadOnlyDictionary<string, float> bhStationMap)
    {
        var circ = lockDoc.Circulation;
        var corrInner = circ?.CorrInner is > 0 ? (float)circ.CorrInner : 5f;
        var corrOuter = circ?.CorrOuter is > 0 ? (float)circ.CorrOuter : 7f;
        var corrW = circ?.CorrW is > 0 ? (float)circ.CorrW : 2f;
        var accessW = circ?.AccessW is > 0 ? (float)circ.AccessW : 2f;
        var roomH = lockDoc.Decks?.RoomH is > 1 ? (float)lockDoc.Decks.RoomH : 3.2f;
        var tPlate = topo.TPlate;

        var compartments = new List<Layout.CompartmentBound>();
        var longPart = new List<Layout.LongitudinalPartitionPath>();
        var transPart = new List<Layout.TransversePartitionPath>();
        var passages = new List<Layout.PassageEnvelope>();

        foreach (var comp in lockDoc.Compartments ?? [])
        {
            if (string.IsNullOrWhiteSpace(comp.Id))
                continue;
            var id = comp.Id!;
            var isPass = IsPassagewaySpace(id);
            var isHold = string.Equals(id, "HOLD", StringComparison.OrdinalIgnoreCase);
            var isEng = string.Equals(id, "ENG", StringComparison.OrdinalIgnoreCase);
            var deckNum = 0;
            if (comp.Deck.ValueKind == JsonValueKind.Number && comp.Deck.TryGetInt32(out var di))
                deckNum = di;
            else if (comp.Deck.ValueKind == JsonValueKind.String)
            {
                var ds = comp.Deck.GetString() ?? "";
                if (int.TryParse(ds, out var dn))
                    deckNum = dn;
            }

            var bound = new Layout.CompartmentBound(
                id,
                deckNum,
                (float)comp.Z0,
                (float)comp.Z1,
                (float)comp.Y0,
                (float)comp.Y1,
                (float)comp.Up0,
                (float)comp.Up1,
                isPass,
                isHold,
                isEng);
            compartments.Add(bound);

            if (isPass)
            {
                foreach (var (d, up0, up1) in ExpandDecks(comp, lockDoc))
                {
                    _ = d;
                    passages.Add(new Layout.PassageEnvelope(
                        id,
                        bound.Y0,
                        bound.Y1,
                        bound.Z0,
                        bound.Z1,
                        up0,
                        MathF.Abs(bound.Y1 - bound.Y0),
                        MathF.Min(roomH - 0.2f, MathF.Max(2.0f, up1 - up0 - 0.3f))));
                    longPart.Add(new Layout.LongitudinalPartitionPath(
                        $"{id}-d{d}-y0", bound.Y0, bound.Z0, bound.Z1, up0, up1, id, IsPassageBoundary: true));
                    longPart.Add(new Layout.LongitudinalPartitionPath(
                        $"{id}-d{d}-y1", bound.Y1, bound.Z0, bound.Z1, up0, up1, id, IsPassageBoundary: true));
                }

                continue;
            }

            if (isHold || isEng)
                continue;

            // Cabin / service longitudinal walls (Y faces).
            longPart.Add(new Layout.LongitudinalPartitionPath(
                $"{id}-y0", bound.Y0, bound.Z0, bound.Z1, bound.Up0, bound.Up1, id, IsPassageBoundary: false));
            longPart.Add(new Layout.LongitudinalPartitionPath(
                $"{id}-y1", bound.Y1, bound.Z0, bound.Z1, bound.Up0, bound.Up1, id, IsPassageBoundary: false));

            foreach (var zFace in new[] { bound.Z0, bound.Z1 })
            {
                var onBh = bhStationMap.Values.Any(bz => MathF.Abs(bz - zFace) < 0.35f);
                transPart.Add(new Layout.TransversePartitionPath(
                    $"{id}-z{zFace:0.#}",
                    zFace,
                    bound.Y0,
                    bound.Y1,
                    bound.Up0,
                    bound.Up1,
                    id,
                    onBh));
            }
        }

        // ACCESS on CL forward of CROSS when present in the lock but not expanded above.
        var accessComp = lockDoc.Compartments?.FirstOrDefault(c =>
            string.Equals(c.Id, "ACCESS", StringComparison.OrdinalIgnoreCase));
        if (accessComp is not null
            && !passages.Any(p => p.Id.StartsWith("ACCESS", StringComparison.OrdinalIgnoreCase)))
        {
            var half = accessW * 0.5f;
            passages.Add(new Layout.PassageEnvelope(
                "ACCESS", -half, half, (float)accessComp.Z0, (float)accessComp.Z1,
                topo.DeckUps.Count > 1 ? topo.DeckUps[1] : (float)accessComp.Up0,
                accessW, MathF.Min(roomH - 0.2f, 2.1f)));
        }

        _ = (corrInner, corrOuter, corrW);
        return new Layout.CompartmentLayout
        {
            Compartments = compartments,
            LongitudinalPartitions = longPart,
            TransversePartitions = transPart,
            Passages = passages,
            DeckUps = topo.DeckUps,
            TPlate = tPlate,
            RoomClearH = roomH,
            DoorClearH = 2.1f,
            CorrInner = corrInner,
            CorrOuter = corrOuter,
            CorrW = corrW,
        };
    }

    private static List<float> DeckStructureElevations(CalypsoLockDocument lockDoc)
    {
        var decks = lockDoc.Decks ?? throw new InvalidOperationException("Lock missing decks definition");
        var m1 = RequirePositive(decks.M1, "decks.m1");
        var d0 = RequirePositive(decks.D0, "decks.d0");
        var d1 = RequirePositive(decks.D1, "decks.d1");
        return [m1, d0, d1];
    }

    /// <summary>
    /// Multi-deck open cells (ENG atrium, HOLD cargo): upper sandwich/girders must not cross them.
    /// FloorTop = compartment up0 (= DK−1 plate top).
    /// </summary>
    private static List<(float Z0, float Z1, float FloorTop)> CollectOpenAtriumSpans(CalypsoLockDocument lockDoc)
    {
        var list = new List<(float Z0, float Z1, float FloorTop)>();
        foreach (var c in lockDoc.Compartments ?? [])
        {
            var isOpen =
                string.Equals(c.Id, "ENG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(c.Id, "HOLD", StringComparison.OrdinalIgnoreCase);
            if (!isOpen && c.Deck.ValueKind == JsonValueKind.String)
            {
                var s = c.Deck.GetString();
                isOpen = string.Equals(s, "atrium", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(s, "cargo", StringComparison.OrdinalIgnoreCase);
            }

            if (!isOpen)
                continue;

            list.Add(((float)c.Z0, (float)c.Z1, (float)c.Up0));
        }

        return list;
    }

    /// <summary>
    /// STAIRS_P and ELEV_S are vertical circulation cores: each keeps its
    /// DK−1 bearing floor while the upper deck plates are open through the well.
    /// This is separate from ENG/HOLD, whose upper-deck treatment is different.
    /// </summary>
    private static List<(float Z0, float Z1, float FloorTop)> CollectVerticalWellSpans(CalypsoLockDocument lockDoc)
    {
        return lockDoc.Compartments?
            .Where(c => IsVerticalCoreSpace(c.Id))
            .Select(c => ((float)c.Z0, (float)c.Z1, (float)c.Up0))
            .Distinct()
            .ToList()
            ?? [];
    }

    /// <summary>
    /// Athwart track clears for frame/BH webs. Authority: CAL-INT-DK-001 — ACCESS + CROSS + CORR
    /// are <b>one passageway</b>. Returns Y intervals only; <see cref="FrameWebPlateBuilder"/>
    /// expands them to per-deck portals (sill/head). Never cut ENG/HOLD room boxes or treat
    /// <c>CATWALK_D</c> as an athwart opening (it is longitudinal hold depth).
    /// </summary>
    private static List<(float Y0, float Y1)> CollectAthwartPassageGaps(
        CalypsoLockDocument lockDoc,
        float zStem,
        float margin)
    {
        var gaps = new List<(float Y0, float Y1)>();
        var circ = lockDoc.Circulation;
        // DK-001 note 4: spine corridors 2 m clear — stack ±5 → ±7.
        var corrInner = circ?.CorrInner is > 0 ? (float)circ.CorrInner : 5f;
        var corrOuter = circ?.CorrOuter is > 0 ? (float)circ.CorrOuter : 7f;
        var accessHalf = circ?.AccessW is > 0 ? (float)circ.AccessW * 0.5f : 1.0f;

        // One contiguous passageway (DK-001): ACCESS → CROSS → CORR_P/S.
        // Punch only the tracks that exist at that station — never swiss-cheese CROSS-FORE
        // with CORR holes or CROSS-AFT with a CL hole into ENG.
        var access = RequiredCompartment(lockDoc, "ACCESS");
        var crossing = RequiredCompartment(lockDoc, "CROSSING");
        var corridor = lockDoc.Compartments?.Where(c => c.Id is not null
                                                        && c.Id.StartsWith("CORR_", StringComparison.OrdinalIgnoreCase))
            .ToList() ?? [];
        if (corridor.Count == 0)
            throw new InvalidOperationException("Lock missing CORR_P/CORR_S compartments");
        var passageZ0 = MathF.Min((float)access.Z0, (float)crossing.Z0);
        var crossZ0 = (float)crossing.Z0;
        var crossZ1 = (float)crossing.Z1;
        var corrZ0 = corridor.Min(c => (float)c.Z0);
        var corrZ1 = corridor.Max(c => (float)c.Z1);
        var crossMid = (crossZ0 + crossZ1) * 0.5f;

        if (zStem >= passageZ0 - margin && zStem <= corrZ1 + margin)
        {
            if (zStem < crossZ0 - 0.15f)
            {
                // ACCESS on CL — spine-symmetric portal track.
                gaps.Add((-accessHalf - margin, accessHalf + margin));
            }
            else if (zStem < crossMid)
            {
                // CROSS-FORE face + forward CROSS: ACCESS CL only.
                gaps.Add((-accessHalf - margin, accessHalf + margin));
            }
            else if (zStem < corrZ0 - 0.15f)
            {
                // Aft CROSS bay (open frames): CL + both CORR tracks for the crossing floor.
                gaps.Add((-corrOuter - margin, -corrInner + margin));
                gaps.Add((corrInner - margin, corrOuter + margin));
                gaps.Add((-accessHalf - margin, accessHalf + margin));
            }
            else
            {
                // CROSS-AFT BH + CORR length: CORR_P/S only (CL is ENG/cabins).
                gaps.Add((-corrOuter - margin, -corrInner + margin));
                gaps.Add((corrInner - margin, corrOuter + margin));
            }
        }

        // Stern cargo door only (near aft coaming). CATWALK_D is z-extent, not a center cut.
        var hold = lockDoc.Hold;
        if (hold is not null)
        {
            var holdComp = RequiredCompartment(lockDoc, "HOLD");
            var hz1 = (float)holdComp.Z1;
            if (zStem >= hz1 - 1.5f)
            {
                var doorHalf = (hold.DoorW is > 0 ? (float)hold.DoorW : 14f) * 0.5f;
                gaps.Add((-doorHalf - margin, doorHalf + margin));
            }
        }

        gaps.Sort((a, b) => a.Y0.CompareTo(b.Y0));
        var merged = new List<(float Y0, float Y1)>();
        foreach (var g in gaps)
        {
            if (merged.Count == 0 || g.Y0 > merged[^1].Y1 + 0.05f)
                merged.Add(g);
            else
                merged[^1] = (merged[^1].Y0, MathF.Max(merged[^1].Y1, g.Y1));
        }

        return merged;
    }

    /// <summary>
    /// Fore/aft hatch leaves that pierce a transverse web/BH: real sill/head rectangles, not
    /// full-height slits. Side-facing (±Y) hatches belong on longitudinal walls, not webs.
    /// </summary>
    private static List<FrameWebPlateBuilder.WebPlatePortal> CollectHatchWebPortals(
        CalypsoLockDocument lockDoc,
        float zStem,
        float margin,
        IReadOnlyList<float> deckUps)
    {
        var portals = new List<FrameWebPlateBuilder.WebPlatePortal>();
        var roomH = lockDoc.Decks?.RoomH is > 1 ? (float)lockDoc.Decks.RoomH : 3.5f;

        // Recesses are blind, backed by the locker shells. The steel web
        // needs the same relief as the installed cases, including the 40 mm
        // contour inset applied by the web generator.
        if (Session.CalypsoInputs.Ramp && lockDoc.Arrangement is {} fit &&
            Math.Abs(zStem - BulkheadStationMap(lockDoc)["Z_CROSS_FORE"]) < .001f)
        {
            foreach (var x in fit.ArmoryCenters)
                portals.Add(new(x-fit.LockerWidth/2-.04f, x+fit.LockerWidth/2+.04f,
                    deckUps[1]-.04f, deckUps[1]+2.14f, CenterOnSpine:false));
        }

        // A dressing room straddles the forward crossing web. Its pressure
        // perimeter runs around the room, not down the middle of the bench.
        if (Session.CalypsoInputs.UsesArr002)
            foreach (var room in lockDoc.Airlocks!.Where(r=>r.Id!.StartsWith("AIRLOCK_A_") &&
                         r.Z0 < zStem-.1 && r.Z1 > zStem+.1))
                portals.Add(new((float)room.Y0-.04f,(float)room.Y1+.04f,
                    (float)room.Up0-.04f,(float)room.Up1+.04f,CenterOnSpine:false));

        // The stair and elevator are genuine vertical penetrations through
        // transverse webs. Give frame/BH fabrication one full-height portal at
        // each core instead of leaving a web or chord across the well.
        foreach (var core in lockDoc.Compartments?.Where(c => IsVerticalCoreSpace(c.Id)) ?? [])
        {
            // The core's fore/aft boundary bulkheads own the transition into the
            // circulation core.  Do not punch the full-height core footprint through
            // those bearing faces: doing so overlaps the adjacent passage opening and
            // turns a rectangular pressure-BH cut into a non-rectangular union.
            // Only interior transverse webs get the vertical-well portal.
            var inset = CalypsoCad.Session.CalypsoInputs.UsesArr002 ? 0.075f : 0.45f;
            if (zStem > (float)core.Z0 + inset
                && zStem < (float)core.Z1 - inset)
            {
                portals.Add(new FrameWebPlateBuilder.WebPlatePortal(
                    (float)core.Y0 - margin,
                    (float)core.Y1 + margin,
                    (float)core.Up0,
                    (float)core.Up1,
                    CenterOnSpine: false));
            }
        }

        foreach (var hatch in lockDoc.Hatches ?? [])
        {
            var id = hatch.Id ?? "";
            // Athwart CORR/ACCESS tracks come from CollectAthwartPassageGaps.  Hatch
            // openings that pierce a transverse web/BH are separate portals: they must
            // also cut any frame, bulkhead, chord, or deck beam that lands on the station.
            var cabin = Session.CalypsoInputs.UsesArr002 && (id.StartsWith("CREW") || id.StartsWith("PAX"));
            if (!cabin && !id.StartsWith("D1-", StringComparison.OrdinalIgnoreCase)
                && !id.StartsWith("D2-", StringComparison.OrdinalIgnoreCase)
                && !id.StartsWith("D3-", StringComparison.OrdinalIgnoreCase)
                && !id.StartsWith("HOLD-", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!HatchNormalFacesForeAft(hatch.Normal))
                continue;
            var hz = (float)hatch.Z;
            if (MathF.Abs(hz - zStem) > 0.45f)
                continue;

            var cw = hatch.ClearW > 0 ? (float)hatch.ClearW : 1f;
            var ch = hatch.ClearH > 0 ? (float)hatch.ClearH : 2.1f;
            var cy = (float)hatch.Y;
            var deckIdx = Math.Clamp(hatch.Deck + 1, 0, Math.Max(0, deckUps.Count - 1));
            var floor = deckUps[deckIdx];
            var midUp = floor + ch * 0.5f;
            if (deckIdx + 1 < deckUps.Count)
                midUp = MathF.Min(midUp, deckUps[deckIdx + 1] - 0.2f - ch * 0.5f);
            else
                midUp = MathF.Min(midUp, floor + roomH - 0.2f - ch * 0.5f);

            var sill = midUp - ch * 0.5f;
            // Restore the scheduled clear height after the 40 mm plate edge inset.
            var allowance = CalypsoCad.Session.CalypsoInputs.UsesArr002 && (cabin || id.StartsWith("D2-")) ? .04f : 0f;
            var head = Session.CalypsoInputs.UsesArr002 && id.StartsWith("D2-") ? (float)hatch.Up + ch/2 : midUp + ch * 0.5f;
            portals.Add(new FrameWebPlateBuilder.WebPlatePortal(
                cy - (cabin ? cw/2 + .06f : cw * 0.55f + margin),
                cy + (cabin ? cw/2 + .06f : cw * 0.55f + margin),
                sill - allowance,
                head + allowance));
        }

        // The stern cargo door is a lock-defined opening even though it is not a
        // personnel-hatch record.  Treat it as a portal at the aft frame so the
        // annular frame remains at the perimeter while chords/beams stop at the door.
        var hold = lockDoc.Hold;
        var holdComp = lockDoc.Compartments?.FirstOrDefault(c =>
            string.Equals(c.Id, "HOLD", StringComparison.OrdinalIgnoreCase));
        if (hold is not null && holdComp is not null
            && MathF.Abs((float)holdComp.Z1 - zStem) <= 0.45f)
        {
            var doorW = Session.CalypsoInputs.Ramp ? 15.52f : hold.DoorW > 0 ? (float)hold.DoorW : 14f;
            var doorH = hold.DoorH > 0 ? (float)hold.DoorH : 8.5f;
            var sill = hold.Sill > 0 ? (float)hold.Sill : 0.25f;
            portals.Add(new FrameWebPlateBuilder.WebPlatePortal(
                -doorW * 0.5f - margin,
                doorW * 0.5f + margin,
                sill,
                sill + doorH));
        }

        return portals;
    }

    /// <summary>Intervals of [min,max] minus gap list (gaps use Y0/Y1 as generic bounds).</summary>
    internal static List<(float A, float B)> SolidSpansPublic(
        float min,
        float max,
        IReadOnlyList<(float Y0, float Y1)> gaps) => SolidSpans(min, max, gaps);

    private static List<(float A, float B)> SolidSpans(
        float min,
        float max,
        IReadOnlyList<(float Y0, float Y1)> gaps)
    {
        var spans = new List<(float, float)> { (min, max) };
        foreach (var (g0, g1) in gaps)
        {
            var next = new List<(float, float)>();
            foreach (var (a, b) in spans)
            {
                if (g1 <= a + 1e-4f || g0 >= b - 1e-4f)
                {
                    next.Add((a, b));
                    continue;
                }

                if (g0 > a + 0.06f)
                    next.Add((a, MathF.Min(b, g0)));
                if (g1 < b - 0.06f)
                    next.Add((MathF.Max(a, g1), b));
            }

            spans = next;
        }

        return spans;
    }

    /// <returns>True when the bar was placed at the requested extents (no silent shrink).</returns>
    internal static bool TryAddStructureBar(
        List<CadEntity> entities,
        float loa,
        string name,
        float y,
        float up,
        float zFromStem,
        float halfY,
        float halfUp,
        float halfZ,
        string? fabPartId = null,
        StructuralSolidMeta? meta = null,
        float minHalf = 0.02f) =>
        TryAddBar(entities, loa, name, y, up, zFromStem, halfY, halfUp, halfZ, fabPartId, meta, minHalf);

    /// <summary>
    /// Adds a polygonal structure solid (<c>kind=mesh</c>) — used for heavy bulkhead plates.
    /// Bounding box is stored in Points for selection/broad-phase; mesh is authoritative.
    /// Rejects non-manifold / incomplete / open meshes — never stores invalid structure as success.
    /// </summary>
    internal static bool TryAddStructureMesh(
        List<CadEntity> entities,
        float loa,
        string name,
        float zFromStem,
        Novolis.Math.Geometry.EditableMesh mesh,
        string? fabPartId = null,
        StructuralSolidMeta? meta = null,
        PolygonWithHolesExtrude.ExtrudeReport? extrudeReport = null,
        int? expectedOpenings = null)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(mesh);
        _ = loa;

        var validation = StructureMeshValidation.Validate(
            name, zFromStem, mesh, extrudeReport, expectedOpenings);
        LastStructureMeshValidations.Add(validation);
        if (!validation.Passed)
        {
            var detail = string.Join("; ", validation.Failures);
            StructurePlacementLog.Record(
                name, 0f, 0f, zFromStem, 0f, 0f, 0f,
                $"structure mesh validation failed: {detail}");
            Console.Error.WriteLine($"  FAIL {name} @zStem={zFromStem:0.##}: {detail}");
            return false;
        }

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var v in mesh.Vertices)
        {
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
        }

        var center = (min + max) * 0.5f;
        var half = (max - min) * 0.5f;
        half = new Vector3(
            MathF.Max(0.02f, half.X),
            MathF.Max(0.02f, half.Y),
            MathF.Max(0.02f, half.Z));

        var resolved = meta ?? InferStructuralMeta(name, zFromStem, center.Y);
        var entity = MakeSolid(
            name, LayerStruct, ShapeHullInt, center, half,
            [0.66f, 0.36f, 0.22f], "structure", fabPartId, resolved);
        entity.Kind = "mesh";
        entity.MeshVertices = mesh.Vertices.Select(v => new[] { v.X, v.Y, v.Z }).ToList();
        entity.MeshIndices = mesh.Indices.ToList();
        entities.Add(entity);
        return true;
    }

    /// <summary>Validation results for the most recent generate pass (bulkhead geometry gate).</summary>
    internal static List<StructureMeshValidation.Result> LastStructureMeshValidations { get; } = [];

    internal static void ResetStructureMeshValidations() => LastStructureMeshValidations.Clear();

    /// <summary>
    /// Oriented structure bar in the Y–Up plane: local +X along the edge after <paramref name="orientZ"/>
    /// (world +Z rotation). Does not silently shorten the edge — fails closed if the center cannot fit.
    /// </summary>
    internal static bool TryAddOrientedStructureBar(
        List<CadEntity> entities,
        float loa,
        string name,
        float y,
        float up,
        float zFromStem,
        float halfAlongEdge,
        float halfFlange,
        float halfDepthZ,
        float orientZ,
        string? fabPartId = null,
        StructuralSolidMeta? meta = null)
    {
        var ha = MathF.Abs(halfAlongEdge);
        var hf = MathF.Abs(halfFlange);
        var hz = MathF.Abs(halfDepthZ);
        if (ha < 0.05f || hf < 0.02f || hz < 0.02f)
            return false;

        // Fail closed — never silently shrink flange/edge to pass containment.
        if (!BoxFits(y, up, zFromStem, hf + 0.02f, hf + 0.02f, hz))
            return false;

        var center = LockToWorld(y, up, zFromStem, loa);
        var resolved = meta ?? InferStructuralMeta(name, zFromStem, up);
        // Local half-extents: X along edge, Y flange, Z web depth.
        var entity = MakeSolid(
            name, LayerStruct, ShapeHullInt, center,
            new Vector3(ha, hf, hz),
            [0.55f, 0.58f, 0.62f], "structure", fabPartId, resolved);
        entity.Properties ??= new Dictionary<string, JsonElement>();
        entity.Properties["orientZ"] = JsonSerializer.SerializeToElement(orientZ);
        entity.Properties["edgeLength"] = JsonSerializer.SerializeToElement(ha * 2f);
        entities.Add(entity);
        return true;
    }

    private static bool TryAddBar(
        List<CadEntity> entities,
        float loa,
        string name,
        float y,
        float up,
        float zFromStem,
        float halfY,
        float halfUp,
        float halfZ,
        string? fabPartId = null,
        StructuralSolidMeta? meta = null,
        float minHalf = 0.02f)
    {
        var hy = MathF.Abs(halfY);
        var hu = MathF.Abs(halfUp);
        var hz = MathF.Abs(halfZ);
        var floor = MathF.Max(0.01f, minHalf);
        if (hy < floor || hu < floor || hz < floor)
            return false;

        // Shipbuilding 102: primary steel must not silently shrink until BoxFits — that breaks
        // end-to-end continuity (girder gaps, free ring ends). Fail closed; caller repositions.
        var primary = IsPrimaryStructureName(name);
        if (primary)
        {
            if (!BoxFits(y, up, zFromStem, hy, hu, hz))
                return false;
            AddFrameBar(entities, loa, name, y, up, zFromStem, hy, hu, hz, fabPartId, meta);
            return true;
        }

        // Outfit / non-primary: limited shrink is still allowed.
        var keepHeight = name.Contains("-face-", StringComparison.OrdinalIgnoreCase)
                         || name.Contains("-rib-", StringComparison.OrdinalIgnoreCase)
                         || name.Contains("-peri-", StringComparison.OrdinalIgnoreCase);
        for (var n = 0; n < 10; n++)
        {
            if (BoxFits(y, up, zFromStem, hy, hu, hz))
            {
                AddFrameBar(entities, loa, name, y, up, zFromStem, hy, hu, hz, fabPartId, meta);
                return true;
            }

            hy *= 0.8f;
            if (!keepHeight)
                hu *= 0.8f;
            if (hy < floor * 2f || hu < floor * 2f)
                return false;
        }

        return false;
    }

    private static bool IsPrimaryStructureName(string name) =>
        name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("girder-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("primary-keel", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("thrust-spine", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("cargo-floor-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("deck-edge-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("stringer-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("shell-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("deck-sandwich-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("bh-", StringComparison.OrdinalIgnoreCase)
        || name.Contains("-join-", StringComparison.OrdinalIgnoreCase)
        || name.Contains("web-solid", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("coaming-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("ramp-aft", StringComparison.OrdinalIgnoreCase);

    private static void AddFrameBar(
        List<CadEntity> entities,
        float loa,
        string name,
        float y,
        float up,
        float zFromStem,
        float halfY,
        float halfUp,
        float halfZ,
        string? fabPartId = null,
        StructuralSolidMeta? meta = null)
    {
        var center = LockToWorld(y, up, zFromStem, loa);
        var resolved = meta ?? InferStructuralMeta(name, zFromStem, up);
        entities.Add(MakeSolid(
            name, LayerStruct, ShapeHullInt, center,
            new Vector3(MathF.Abs(halfY), MathF.Abs(halfUp), MathF.Abs(halfZ)),
            [0.55f, 0.58f, 0.62f], "structure", fabPartId, resolved));
    }

    internal static StructuralSolidMeta InferStructuralMeta(string name, float zFromStem, float up)
    {
        // Prefer shared StructuralRoleMap — no silent invention of new roles for unknown names.
        var classified = Model.StructuralRoleMap.TryClassifyFromName(name);
        if (classified is { } c)
        {
            return new StructuralSolidMeta(c.LegacyRole, c.Assembly, StationZ: zFromStem, DeckUp: up);
        }

        // Non-primary emit (outfit hatches, furniture): do not invent a structural role.
        // Primary-looking names that miss the map are reported unclassified.
        if (IsPrimaryStructureName(name))
            Publication.CadDocumentAdapter.Active.ReportUnclassified(name);

        return new StructuralSolidMeta("", name, StationZ: zFromStem, DeckUp: up);
    }

    private static void AddOutfit(List<CadEntity> entities, CalypsoLockDocument lockDoc, float loa)
    {
        foreach (var item in lockDoc.Outfit ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Compartment) || string.IsNullOrWhiteSpace(item.Role))
                continue;
            var space = FindSpace(entities, item.Compartment);
            if (space is null || !TrySpaceAabb(space, loa, out var minY, out var maxY, out var floor, out var ceil, out var minStem, out var maxStem))
                continue;
            var y = (minY + maxY) * 0.5f + (float)item.Dx;
            var up = floor + (float)item.Dy;
            var zStem = (minStem + maxStem) * 0.5f + (float)item.Dz;
            var hy = MathF.Max(0.05f, (float)item.Sx * 0.5f);
            var hu = MathF.Max(0.05f, (float)item.Sy * 0.5f);
            var hz = MathF.Max(0.05f, (float)item.Sz * 0.5f);

            // The GA outfit record is a semantic "leaf" marker, not a
            // mid-chamber furniture item.  D1 is the inboard A-chamber
            // boundary, so derive its actual world placement from the
            // opening footprint and rotate the leaf to the hatch plane.
            // Leaving the legacy sx/sy/sz orientation here put the leaf in
            // the middle of AIRLOCK_A and made the chamber look blocked.
            if (string.Equals(item.Role, "leaf", StringComparison.OrdinalIgnoreCase)
                && item.Compartment.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase))
            {
                var side = item.Compartment.EndsWith("_stbd", StringComparison.OrdinalIgnoreCase) ? "S" : "P";
                var d1 = entities.FirstOrDefault(e =>
                    e.Kind == "opening"
                    && string.Equals(e.Name, $"D1-{side}", StringComparison.OrdinalIgnoreCase));
                if (d1?.Footprint is { Count: >= 3 } footprint)
                {
                    var minX = footprint.Min(p => p[0]);
                    var maxX = footprint.Max(p => p[0]);
                    var minZ = footprint.Min(p => p[2]);
                    var maxZ = footprint.Max(p => p[2]);
                    // The live opening owns the actual closed door leaf.  Keep
                    // this installation marker at the D1 head, outside the
                    // clear rectangle, so the outfit record cannot become a
                    // second solid door intersecting the hatch volume.
                    y = (minX + maxX) * 0.5f;
                    var markerZ = maxZ + 0.18f;
                    zStem = loa * 0.5f - markerZ;
                    hy = 0.04f;
                    hu = 0.12f;
                    hz = 0.08f;
                }
            }
            PlaceInSpace(entities, loa, space, $"outfit-{item.Compartment}-{item.Role}", y, up, zStem, hy, hu, hz, [0.42f, 0.46f, 0.5f], "outfit");
        }
    }

    /// <summary>DK0 bridge fitout from the lock's Rev I spatial reference.</summary>
    private static void AddBridgeOutfit(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float floor,
        float ceil,
        float minY,
        float maxY,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ,
        LockBridgeFitout bridge)
    {
        var midY = (minY + maxY) * 0.5f;
        var midStem = (minStem + maxStem) * 0.5f;
        var forwardToStem = (float localForward) => midStem - localForward;
        var console = new[] { 0.42f, 0.46f, 0.52f };
        var seat = new[] { 0.55f, 0.38f, 0.28f }; // warm taupe — readable against gray bulkheads
        var glow = new[] { 0.45f, 0.72f, 0.82f };
        var display = new[] { 0.18f, 0.42f, 0.56f };
        var utility = new[] { 0.62f, 0.64f, 0.62f };

        // Reference video wall: ten flat columns × two rows, following the source quadratic chord.
        var wall = bridge.VideoWall ?? throw new InvalidOperationException("Lock bridgeFitout.videoWall is missing");
        var wallRows = wall.Rows > 0 ? wall.Rows : throw new InvalidOperationException("Lock bridgeFitout.videoWall.rows must be positive");
        var wallColumns = wall.Columns > 0 ? wall.Columns : throw new InvalidOperationException("Lock bridgeFitout.videoWall.columns must be positive");
        var wallHeight = RequirePositive(wall.ZHigh - wall.ZLow, "bridgeFitout.videoWall.height");
        for (var column = 0; column < wallColumns; column++)
        {
            var t0 = column / (float)wallColumns;
            var t1 = (column + 1) / (float)wallColumns;
            var x0 = (float)(wall.X0 + (wall.X1 - wall.X0) * t0);
            var x1 = (float)(wall.X0 + (wall.X1 - wall.X0) * t1);
            var y0 = (float)(wall.ForwardBase + wall.ForwardBulge * t0 * (1f - t0));
            var y1 = (float)(wall.ForwardBase + wall.ForwardBulge * t1 * (1f - t1));
            var xMid = (x0 + x1) * 0.5f;
            var yMid = (y0 + y1) * 0.5f;
            var chordWidth = MathF.Max(0.05f, MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) - (float)wall.Seam);
            for (var row = 0; row < wallRows; row++)
            {
                var panelH = wallHeight / wallRows - 0.006f;
                PlaceInSpace(
                    entities, loa, space, $"outfit-BRIDGE-video-panel-{column + 1:00}-{row + 1:00}",
                    midY + xMid,
                    floor + (float)wall.ZLow + (row + 0.5f) * wallHeight / wallRows,
                    forwardToStem(yMid),
                    chordWidth * 0.5f,
                    panelH * 0.5f,
                    0.0225f,
                    display,
                    "outfit");
            }
        }

        // Four generic station modules: two 1.2 m stations on each continuous 2.4 m side bank.
        var banks = bridge.StationBanks ?? throw new InvalidOperationException("Lock bridgeFitout.stationBanks is missing");
        var stationForward = banks.PivotForward?.ToArray() ?? throw new InvalidOperationException("Lock bridgeFitout.stationBanks.pivotForward is missing");
        var stationCount = banks.CountPerSide > 0 ? banks.CountPerSide : throw new InvalidOperationException("Lock bridgeFitout.stationBanks.countPerSide must be positive");
        for (var side = -1; side <= 1; side += 2)
        {
            var sideName = side < 0 ? "port" : "stbd";
            var bankX = midY + side * (float)(bridge.ClearWidth * 0.5 - banks.Width * 0.5);
            for (var i = 0; i < stationCount; i++)
            {
                var localForward = i < stationForward.Length
                    ? (float)stationForward[i]
                    : (float)stationForward[^1] + (i - stationForward.Length + 1) * (float)banks.StationDepth;
                var stem = forwardToStem(localForward);
                var tag = $"outfit-BRIDGE-bank-{sideName}-{i + 1}";
                PlaceInSpace(entities, loa, space, tag, bankX, floor + 0.695f, stem, (float)banks.StationDepth * 0.5f, 0.055f, (float)banks.Depth * 0.5f, console, "outfit");
                PlaceInSpace(entities, loa, space, $"{tag}-display", bankX + side * 0.08f, floor + 1.20f, stem, 0.11f, 0.25f, 0.42f, display, "outfit");
                PlaceInSpace(entities, loa, space, $"{tag}-seat", midY + side * (float)banks.PivotX, floor + 0.40f, stem, 0.34f, 0.04f, 0.36f, seat, "outfit");
                PlaceInSpace(entities, loa, space, $"{tag}-back", midY + side * (float)banks.PivotX, floor + 0.80f, stem + side * 0.08f, 0.28f, 0.36f, 0.045f, seat, "outfit");
            }
        }

        var pilot = bridge.PilotConsole ?? throw new InvalidOperationException("Lock bridgeFitout.pilotConsole is missing");
        var pilotStem = forwardToStem((float)pilot.Forward);
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-console", midY, floor + (float)pilot.Top - 0.08f, pilotStem,
            (float)pilot.Width * 0.5f, 0.08f, (float)pilot.Depth * 0.5f, console, "outfit");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-console-glow", midY, floor + (float)pilot.Top + 0.01f, pilotStem,
            MathF.Max(0.35f, (float)pilot.Width * 0.36f), 0.025f, 0.04f, glow, "outfit");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-pilot-port", minY + spanY * 0.22f, floor + 0.72f, pilotStem, 0.55f, 0.48f, 0.38f, console, "outfit");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-pilot-stbd", maxY - spanY * 0.22f, floor + 0.72f, pilotStem, 0.55f, 0.48f, 0.38f, console, "outfit");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-pilot-seat", midY, floor + (float)pilot.SeatZ, forwardToStem((float)pilot.SeatForward), 0.425f, 0.04f, 0.455f, seat, "outfit");

        var dais = bridge.CommandDais ?? throw new InvalidOperationException("Lock bridgeFitout.commandDais is missing");
        var daisStem = forwardToStem((float)dais.Forward);
        var daisHeight = RequirePositive(dais.Height, "bridgeFitout.commandDais.height");
        var daisBaseHeight = daisHeight * 0.67f;
        AddBridgeCylinder(entities, loa, "outfit-BRIDGE-command-dais", midY, floor + daisBaseHeight * 0.5f, daisStem,
            RequirePositive(dais.OuterDiameter, "bridgeFitout.commandDais.outerDiameter") * 0.5f, daisBaseHeight, [0.48f, 0.55f, 0.68f]);
        var daisTopHeight = daisHeight - daisBaseHeight;
        if (daisTopHeight > 0.001f)
        {
            AddBridgeCylinder(entities, loa, "outfit-BRIDGE-command-dais-top", midY, floor + daisBaseHeight + daisTopHeight * 0.5f, daisStem,
                RequirePositive(dais.TopDiameter, "bridgeFitout.commandDais.topDiameter") * 0.5f, daisTopHeight, [0.55f, 0.62f, 0.78f]);
        }
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-captain-chair", midY, floor + (float)dais.SeatHeight, forwardToStem((float)dais.SeatForward), 0.45f, 0.04f, 0.40f, seat, "outfit");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-command-back", midY, floor + (float)dais.SeatHeight + 0.42f, forwardToStem((float)dais.SeatForward) + 0.42f, 0.33f, 0.40f, 0.045f, seat, "outfit");

        var owner = bridge.OwnerLock ?? throw new InvalidOperationException("Lock bridgeFitout.ownerLock is missing");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-owner-lock-cover", midY, floor + 0.006f, forwardToStem((float)owner.Forward),
            (float)owner.Width * 0.5f, 0.003f, (float)owner.Depth * 0.5f, [0.67f, 0.46f, 0.25f], "outfit");

        var jump = bridge.JumpSeats ?? throw new InvalidOperationException("Lock bridgeFitout.jumpSeats is missing");
        foreach (var (localForward, i) in (jump.Forward ?? []).Select((value, index) => ((float)value, index + 1)))
        {
            foreach (var side in new[] { -1, 1 })
            {
                var sideName = side < 0 ? "port" : "stbd";
                PlaceInSpace(entities, loa, space, $"outfit-BRIDGE-jumpseat-{sideName}-{i}", midY + side * (float)jump.Athwart, floor + 0.45f, forwardToStem(localForward), 0.095f, 0.425f, 0.26f, seat, "outfit");
            }
        }

        var lockers = bridge.Lockers ?? throw new InvalidOperationException("Lock bridgeFitout.lockers is missing");
        foreach (var (width, i) in (lockers.Widths ?? []).Select((value, index) => ((float)value, index + 1)))
        {
            var x = midY + (i <= 2 ? -1 : 1) * (i <= 2 ? 2.0f + (i - 1) * 0.75f : 1.35f + (i - 3) * 0.79f);
            PlaceInSpace(entities, loa, space, $"outfit-BRIDGE-locker-{i}", x, floor + (float)lockers.Height * 0.5f, forwardToStem((float)lockers.Forward), width * 0.5f, (float)lockers.Height * 0.5f, 0.25f, utility, "outfit");
        }

        var wc = bridge.Wc ?? throw new InvalidOperationException("Lock bridgeFitout.wc is missing");
        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-wc-enclosure", midY + (float)wc.Athwart, floor + (float)wc.Height * 0.5f, forwardToStem((float)wc.Forward), (float)wc.Width * 0.5f, (float)wc.Height * 0.5f, (float)wc.Depth * 0.5f, utility, "outfit");

        PlaceInSpace(entities, loa, space, "outfit-BRIDGE-overhead", midY, ceil - 0.12f, midStem, MathF.Min(0.8f, spanY * 0.3f), 0.04f, MathF.Min(0.5f, spanZ * 0.25f), [0.4f, 0.42f, 0.46f], "outfit");
    }

    private static void AddBridgeCylinder(
        List<CadEntity> entities,
        float loa,
        string name,
        float y,
        float up,
        float zStem,
        float radius,
        float height,
        float[] color)
    {
        var center = LockToWorld(y, up, zStem, loa);
        entities.Add(new CadEntity
        {
            Kind = "cylinder",
            Name = name,
            LayerId = LayerHab,
            ShapeId = ShapeHab,
            Center = [center.X, center.Y, center.Z],
            Radius = radius,
            Height = height,
            Color = color,
            Properties = new Dictionary<string, JsonElement>
            {
                ["interiorOnly"] = JsonSerializer.SerializeToElement(true),
                ["exterior"] = JsonSerializer.SerializeToElement(false),
                ["role"] = JsonSerializer.SerializeToElement("outfit"),
            },
        });
    }

    /// <summary>Furnishings the lock lists once per role, repeated across the cabin band and service spaces.</summary>
    private static void AddInteriorDetail(List<CadEntity> entities, CalypsoLockDocument lockDoc, float loa)
    {
        foreach (var space in entities.Where(e => string.Equals(e.Kind, "space", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var name = space.Name ?? "";
            if (!TrySpaceAabb(space, loa, out var minY, out var maxY, out var floor, out var ceil, out var minStem, out var maxStem))
                continue;
            var midY = (minY + maxY) * 0.5f;
            var midZ = (minStem + maxStem) * 0.5f;
            var spanY = maxY - minY;
            var spanZ = maxStem - minStem;
            var prefix = $"outfit-{name}";

            if (name.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase))
            {
                var isPassenger = name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase);
                var cabinSpec = isPassenger
                    ? (lockDoc.LivingFitout?.PassengerCabin ?? new LockCabinFitout())
                    : (lockDoc.LivingFitout?.CrewCabin ?? new LockCabinFitout());
                var requestedCabinClearHeight = cabinSpec.CabinClearHeight > 0
                    ? (float)cabinSpec.CabinClearHeight
                    : (float)InternalsLockCabinPatch.CabinClearH;
                if (MathF.Abs((ceil - floor) - requestedCabinClearHeight) > 0.05f)
                {
                    throw new InvalidOperationException(
                        $"{name} clear height {(ceil - floor):0.###} m does not match livingFitout cabinClearHeight {requestedCabinClearHeight:0.###} m");
                }
                space.Properties ??= new Dictionary<string, JsonElement>();
                space.Properties["cabinClearHeightM"] = JsonSerializer.SerializeToElement(requestedCabinClearHeight);
                space.Properties["bookLayoutReference"] = JsonSerializer.SerializeToElement(
                    cabinSpec.BookLayoutReference
                    ?? "Assets/ships/calypso/Assets/images/calypso-deckplans_revG_details_extended.svg");
                space.Properties["bookLayoutSheet"] = JsonSerializer.SerializeToElement("CALYPSO-BOOK-CABIN-01");
                space.Properties["bookClearPathM"] = JsonSerializer.SerializeToElement(cabinSpec.ClearPath > 0 ? cabinSpec.ClearPath : 0.70);
                space.Properties["bookLayoutDirection"] = JsonSerializer.SerializeToElement(
                    isPassenger
                        ? "fore entry; port locker; starboard berth; aft services by deck"
                        : "fore entry; port full-height lockers and writing table; starboard double-height bunks; aft port wet unit; adjacent starboard emergency utilities box");
                if (isPassenger)
                    space.Properties["bookLayoutDirection"] = JsonSerializer.SerializeToElement(
                        "fore entry; starboard berths; port aisle; aft port wet unit; adjacent starboard emergency utilities box");
                AddCabinLivingFitout(
                    entities,
                    loa,
                    space,
                    minY,
                    maxY,
                    floor,
                    ceil,
                    minStem,
                    maxStem,
                    spanY,
                    spanZ,
                    !isPassenger,
                    cabinSpec);
            }
            else if (name.StartsWith("STAIRS", StringComparison.OrdinalIgnoreCase))
            {
                if (space.Level == -1)
                    AddVerticalStairFitout(entities, lockDoc, loa, space, minY, maxY, minStem, maxStem, spanY, spanZ);
            }
            else if (name.StartsWith("CORR_", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(name, "ACCESS", StringComparison.OrdinalIgnoreCase))
            {
                var walkHalfY = MathF.Min(0.32f, spanY * 0.22f);
                if (!Session.CalypsoInputs.UsesArr002)
                    PlaceInSpace(entities, loa, space, $"{prefix}-walk-deck", midY, floor + 0.03f, midZ, walkHalfY, 0.025f, spanZ * 0.46f, [0.38f, 0.4f, 0.44f], "outfit");
                // Split each rail at the actual doors, including the shared atrium.
                foreach (var (side, edge) in new[] { ("inboard", minY + .1f), ("outboard", maxY - .1f) })
                {
                    var start = midZ - spanZ * .44f;
                    var end = midZ + spanZ * .44f;
                    if (Session.CalypsoInputs.UsesArr002 && name.StartsWith("CORR_"))
                        end = MathF.Min(end, maxStem - 2.4f);
                    var segment = 0;
                    void Rail(float a, float b)
                    {
                        if (b - a <= .1f) return;
                        var suffix = segment++ == 0 ? "" : "-" + segment;
                        PlaceInSpace(entities, loa, space, $"{prefix}-rail-{side}{suffix}", edge, floor + .88f,
                            (a+b)/2, .035f, .035f, (b-a)/2, [.58f,.6f,.64f], "outfit");
                    }
                    if (Session.CalypsoInputs.UsesArr002)
                    {
                        foreach (var door in lockDoc.Hatches!.Where(h => h.Deck == space.Level &&
                            (h.From == name || h.To == name) && Math.Abs(h.Y - edge) < .4).OrderBy(h => h.Z))
                        {
                            var pad = (float)door.ClearW / 2 + .15f;
                            Rail(start, Math.Min(end, (float)door.Z - pad));
                            start = Math.Max(start, (float)door.Z + pad);
                        }
                    }
                    if (Session.CalypsoInputs.UsesArr002 && name == "ACCESS" && edge > 0)
                    {
                        var core = RequiredCompartment(lockDoc, "ELEV_S");
                        var opening = (float)(core.Z0 + core.Z1)/2 - lockDoc.Arrangement!.LiftDoorOffset;
                        Rail(start,opening-.7f);
                        start = opening+.7f;
                    }
                    if (Session.CalypsoInputs.UsesArr002 && name == "CORR_S" && edge > 6 && space.Level == 0)
                    {
                        var rack = lockDoc.Arrangement!.RackStation;
                        Rail(start,rack-.6f);
                        start = rack+.6f;
                    }
                    Rail(start, end);
                }

                var count = Math.Max(2, (int)(spanZ / 3.5f));
                for (var i = 0; i < count; i++)
                {
                    var t = (i + 0.5f) / count;
                    PlaceInSpace(entities, loa, space, $"{prefix}-trunk-{i}", midY, ceil - 0.16f, minStem + spanZ * t, 0.09f, 0.035f, MathF.Min(0.7f, spanZ / count * 0.4f), [0.5f, 0.52f, 0.55f], "outfit");
                }

                if (string.Equals(name, "ACCESS", StringComparison.OrdinalIgnoreCase) && space.Level == -1)
                    AddLowerDeckAccessFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            }
            else if (string.Equals(name, "CROSSING", StringComparison.OrdinalIgnoreCase))
            {
                // Cosmetic finish snaps to sandwich plate top (floor = lock plate top).
                PlaceInSpace(entities, loa, space, $"{prefix}-deck-plate", midY, floor, midZ, spanY * 0.42f, 0.01f, spanZ * 0.42f, [0.4f, 0.42f, 0.46f], "outfit");
                if (space.Level == -1)
                    AddLowerDeckCrossingFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            }
            else if (string.Equals(name, "FUEL", StringComparison.OrdinalIgnoreCase) && space.Level == -1)
            {
                AddLowerDeckFuelFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            }
            else if (string.Equals(name, "UTILITY_M1", StringComparison.OrdinalIgnoreCase) && space.Level == -1)
            {
                AddLowerDeckUtilityFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            }
            else if (string.Equals(name, "ELEV_S", StringComparison.OrdinalIgnoreCase))
            {
                AddElevatorFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            }
            else if (name.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase) && space.Level == 0)
            {
                AddAirlockFitout(entities, loa, space, name, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            }
            else if (string.Equals(name, "BRIDGE", StringComparison.OrdinalIgnoreCase) && space.Level == 0)
            {
                AddBridgeOutfit(entities, loa, space, floor, ceil, minY, maxY, minStem, maxStem, spanY, spanZ,
                    lockDoc.BridgeFitout ?? throw new InvalidOperationException("Lock missing bridgeFitout definition"));
            }
            else if (string.Equals(name, "ENG", StringComparison.OrdinalIgnoreCase))
            {
                PlaceInSpace(entities, loa, space, $"{prefix}-tank-port", minY + 0.5f, floor + 1.1f, minStem + spanZ * 0.3f, 0.28f, 0.7f, 0.28f, [0.48f, 0.34f, 0.28f], "outfit");
                PlaceInSpace(entities, loa, space, $"{prefix}-tank-stbd", maxY - 0.5f, floor + 1.1f, minStem + spanZ * 0.3f, 0.28f, 0.7f, 0.28f, [0.48f, 0.34f, 0.28f], "outfit");
                PlaceInSpace(entities, loa, space, $"{prefix}-set-aft", midY, floor + 0.7f, maxStem - 0.8f, MathF.Min(0.6f, spanY * 0.25f), 0.45f, 0.35f, [0.4f, 0.42f, 0.44f], "outfit");
            }
            else if (string.Equals(name, "GALLEY", StringComparison.OrdinalIgnoreCase))
            {
                AddGalleyLivingFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ,
                    lockDoc.LivingFitout?.Galley ?? new LockGalleyFitout());
            }
            else if (string.Equals(name, "INFIRMARY", StringComparison.OrdinalIgnoreCase))
            {
                AddInfirmaryLivingFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ,
                    lockDoc.LivingFitout?.Infirmary ?? new LockInfirmaryFitout());
            }
            else if (string.Equals(name, "LOUNGE", StringComparison.OrdinalIgnoreCase))
            {
                AddLoungeLivingFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ,
                    lockDoc.LivingFitout?.Lounge ?? new LockLoungeFitout());
            }
            else if (string.Equals(name, "HOLD", StringComparison.OrdinalIgnoreCase))
            {
                // HOLD remains an open cargo pressure volume. Its catwalks and
                // ladder access are emitted by AddCargoCatwalks; no fixed cargo
                // handling structure is invented inside the C40 envelope.
            }
        }
    }

    /// <summary>
    /// Emit the pressure-transition hardware for one side's A/B airlock pair.
    ///
    /// The lock is deliberately arranged as a side-mounted service installation:
    /// lockers, controls, bench, and handrail stay on the outboard wall while the
    /// centreline remains a continuous person-sized route between D1, D2, and D3.
    /// Thresholds are low bearing details, not blocks across the hatch clear height.
    /// </summary>
    private static void AddAirlockFitoutRevH(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var isPort = name.EndsWith("_port", StringComparison.OrdinalIgnoreCase);
        var isStageA = name.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase);
        var side = isPort ? "port" : "stbd";
        var stage = isStageA ? "A" : "B";
        var prefix = $"outfit-{name}";
        var midY = (minY + maxY) * 0.5f;
        var midStem = (minStem + maxStem) * 0.5f;
        // The outboard wall is the low-X wall on port and the high-X wall on
        // starboard.  In both cases the service installation points toward
        // the pressure volume, not away from it.
        var inward = isPort ? 1f : -1f;
        var outboardY = isPort ? minY : maxY;
        var inboardY = isPort ? maxY : minY;
        var wallY = outboardY + inward * 0.22f;
        var outboardRailY = outboardY + inward * 0.10f;
        var controlY = outboardY + inward * 0.29f;
        var deckColor = new[] { 0.28f, 0.32f, 0.38f };
        var thresholdColor = new[] { 0.56f, 0.48f, 0.30f };
        var lockerColor = new[] { 0.32f, 0.40f, 0.48f };
        var panelColor = new[] { 0.20f, 0.54f, 0.64f };
        var safetyColor = new[] { 0.74f, 0.48f, 0.20f };
        var lightColor = new[] { 0.44f, 0.72f, 0.82f };

        space.Properties ??= new Dictionary<string, JsonElement>();
        space.Properties["pressureTransition"] = JsonSerializer.SerializeToElement(true);
        space.Properties["airlockStage"] = JsonSerializer.SerializeToElement(stage);
        space.Properties["airlockSide"] = JsonSerializer.SerializeToElement(side);
        space.Properties["airlockFunction"] = JsonSerializer.SerializeToElement(
            isStageA ? "crew transfer / suit preparation chamber" : "EVA suit and vacuum transition chamber");
        space.Properties["clearWalkWidthM"] = JsonSerializer.SerializeToElement(MathF.Max(0.75f, spanY - 0.50f));
        space.Properties["hatchSequence"] = JsonSerializer.SerializeToElement(
            isStageA ? $"D1-{(isPort ? "P" : "S")} -> D2-{(isPort ? "P" : "S")}" :
            $"D2-{(isPort ? "P" : "S")} -> D3-{(isPort ? "P" : "S")}");

        // A thin, anti-skid floor finish gives the chamber a readable boundary
        // without becoming the old raised slab across the hatch openings.
        PlaceInSpace(entities, loa, space, $"{prefix}-deck", midY, floor + 0.025f, midStem,
            MathF.Max(0.25f, spanY * 0.45f), 0.025f, MathF.Max(0.35f, spanZ * 0.45f),
            deckColor, "airlock anti-skid deck finish");

        // D1 is the athwartship access hatch; D2/D3 are fore/aft pressure doors.
        // Keep all thresholds below the equipment-clear start height (80 mm).
        if (isStageA)
        {
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-inner",
                inboardY - inward * 0.10f, floor + 0.035f, minStem + spanZ * 0.50f,
                0.075f, 0.035f, 0.54f, thresholdColor, "D1 pressure-hatch threshold");
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-interstage",
                midY, floor + 0.035f, minStem + 0.05f,
                MathF.Min(0.54f, spanY * 0.40f), 0.035f, 0.065f,
                thresholdColor, "D2 pressure-hatch threshold");
        }
        else
        {
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-interstage",
                midY, floor + 0.035f, maxStem - 0.05f,
                MathF.Min(0.54f, spanY * 0.40f), 0.035f, 0.065f,
                thresholdColor, "D2 pressure-hatch threshold");
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-outer",
                midY, floor + 0.035f, minStem + 0.05f,
                MathF.Min(0.54f, spanY * 0.40f), 0.035f, 0.065f,
                thresholdColor, "D3 vacuum-hatch threshold");
        }

        // A wall-mounted pressure control is provided at every interface.  It
        // is offset from the clear aperture, so a closed leaf can seal without
        // a control box becoming a hidden obstruction.
        var controlPositions = isStageA
            ? new[] { minStem + spanZ * 0.50f, minStem + 0.34f }
            : new[] { maxStem - 0.34f, minStem + 0.34f };
        var controlLabels = isStageA ? new[] { "inner", "interstage" } : new[] { "interstage", "outer" };
        for (var i = 0; i < controlPositions.Length; i++)
        {
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-control-{controlLabels[i]}",
                controlY, floor + 1.25f, controlPositions[i],
                0.045f, 0.34f, 0.16f, panelColor,
                $"{controlLabels[i]} pressure-door control panel", "airlock pressure control", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-status-lamp-{controlLabels[i]}",
                controlY + inward * 0.055f, floor + 1.74f, controlPositions[i],
                0.035f, 0.08f, 0.08f, safetyColor,
                $"{controlLabels[i]} hatch status lamp", "airlock indication", LayerUtil, ShapeUtil);
        }

        // A-stage suit preparation: fold-down bench and restrained equipment
        // panel on the outboard wall.  The bench is deliberately forward of D1
        // and leaves the D1-to-D2 route open.
        if (isStageA)
        {
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-prep-bench",
                wallY, floor + 0.46f, minStem + MathF.Min(0.72f, spanZ * 0.20f),
                MathF.Min(0.20f, spanY * 0.15f), 0.045f, MathF.Min(0.52f, spanZ * 0.14f),
                lockerColor, "fold-down EVA preparation bench", "airlock suit preparation", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-prep-bench-pad",
                wallY, floor + 0.54f, minStem + MathF.Min(0.72f, spanZ * 0.20f),
                MathF.Min(0.17f, spanY * 0.13f), 0.035f, MathF.Min(0.46f, spanZ * 0.12f),
                [0.48f, 0.52f, 0.58f], "bench restraint pad", "airlock suit preparation", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-suit-service-panel",
                wallY, floor + 1.36f, minStem + spanZ * 0.30f,
                0.045f, 0.36f, 0.28f, lockerColor,
                "EVA umbilical and suit service panel", "airlock suit preparation", LayerUtil, ShapeUtil);
        }
        else
        {
            // B-stage outer chamber: the rack and fold-down perch are mounted
            // on the shell-side wall, leaving a full-width central standing bay.
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-suit-rack",
                wallY, floor + 1.05f, minStem + MathF.Min(0.70f, spanZ * 0.20f),
                MathF.Min(0.18f, spanY * 0.14f), 0.76f, MathF.Min(0.28f, spanZ * 0.09f),
                lockerColor, "restrained EVA suit rack", "airlock EVA equipment", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-donning-bench",
                wallY, floor + 0.44f, minStem + spanZ * 0.57f,
                MathF.Min(0.20f, spanY * 0.15f), 0.045f, MathF.Min(0.42f, spanZ * 0.12f),
                lockerColor, "fold-down EVA donning perch", "airlock EVA equipment", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-umbilical-dock",
                wallY + inward * 0.06f, floor + 1.46f, minStem + spanZ * 0.70f,
                0.13f, 0.13f, 0.15f, panelColor,
                "EVA umbilical and suit restraint dock", "airlock EVA equipment", LayerUtil, ShapeUtil);
        }

        // One continuous handrail on the service wall is enough in a 1.6 m
        // chamber; duplicate rails on the hatch wall were the source of the
        // old bar forest and could cross the D1 aperture.
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-handhold-outboard",
            outboardRailY, floor + 1.38f, midStem,
            0.035f, 0.035f, MathF.Min(1.05f, MathF.Max(0.50f, (spanZ - 1.20f) * 0.5f)),
            safetyColor, "continuous handhold rail", "airlock crew restraint", LayerUtil, ShapeUtil);

        // Flush overhead luminaires make the narrow chamber readable without
        // reducing the 3.2 m pressure-volume height or hanging a beam across it.
        var lightCount = spanZ > 3.7f ? 2 : 1;
        for (var i = 0; i < lightCount; i++)
        {
            var t = lightCount == 1 ? 0.5f : (i == 0 ? 0.28f : 0.72f);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-overhead-light-{i + 1}",
                midY, ceil - 0.08f, minStem + spanZ * t,
                MathF.Min(0.16f, spanY * 0.10f), 0.035f, 0.22f,
                lightColor, "flush airlock overhead luminaire", "airlock lighting", LayerUtil, ShapeUtil);
        }
    }

    private static void AddAirlockFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        if (!CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            AddAirlockFitoutRevH(entities, loa, space, name, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            return;
        }

        var isPort = name.EndsWith("_port", StringComparison.OrdinalIgnoreCase);
        var isStageA = name.StartsWith("AIRLOCK_A_", StringComparison.OrdinalIgnoreCase);
        var side = isPort ? "port" : "stbd";
        var stage = isStageA ? "A" : "B";
        var prefix = $"outfit-{name}";
        var midY = (minY + maxY) * 0.5f;
        var midStem = (minStem + maxStem) * 0.5f;
        // The outboard wall is the low-X wall on port and the high-X wall on
        // starboard.  In both cases the service installation points toward
        // the pressure volume, not away from it.
        var inward = isPort ? 1f : -1f;
        var outboardY = isPort ? minY : maxY;
        var inboardY = isPort ? maxY : minY;
        var wallY = outboardY + inward * 0.22f;
        var outboardRailY = isStageA ? outboardY + inward * 0.10f : inboardY - inward * 0.10f;
        var controlY = isStageA ? outboardY + inward * 0.29f : inboardY - inward * 0.10f;
        var deckColor = new[] { 0.28f, 0.32f, 0.38f };
        var thresholdColor = new[] { 0.56f, 0.48f, 0.30f };
        var lockerColor = new[] { 0.32f, 0.40f, 0.48f };
        var panelColor = new[] { 0.20f, 0.54f, 0.64f };
        var safetyColor = new[] { 0.74f, 0.48f, 0.20f };
        var lightColor = new[] { 0.44f, 0.72f, 0.82f };

        space.Properties ??= new Dictionary<string, JsonElement>();
        space.Properties["pressureTransition"] = JsonSerializer.SerializeToElement(true);
        space.Properties["airlockStage"] = JsonSerializer.SerializeToElement(stage);
        space.Properties["airlockSide"] = JsonSerializer.SerializeToElement(side);
        space.Properties["airlockFunction"] = JsonSerializer.SerializeToElement(
            isStageA ? "normally pressurized EVA dressing room" : "compact vacuum transition chamber");
        space.Properties["clearWalkWidthM"] = JsonSerializer.SerializeToElement(MathF.Max(0.75f, spanY - 0.50f));
        space.Properties["hatchSequence"] = JsonSerializer.SerializeToElement(
            isStageA ? $"D1-{(isPort ? "P" : "S")} -> D2-{(isPort ? "P" : "S")}" :
            $"D2-{(isPort ? "P" : "S")} -> D3-{(isPort ? "P" : "S")}");

        // A thin, anti-skid floor finish gives the chamber a readable boundary
        // without becoming the old raised slab across the hatch openings.
        PlaceInSpace(entities, loa, space, $"{prefix}-deck", midY, floor - 0.025f, midStem,
            MathF.Max(0.25f, spanY * 0.45f), 0.025f, MathF.Max(0.35f, spanZ * 0.45f),
            deckColor, "airlock anti-skid deck finish");

        // D1 is the athwartship access hatch; D2 faces aft and D3 faces outboard.
        // Keep all thresholds below the equipment-clear start height (80 mm).
        if (isStageA)
        {
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-inner",
                inboardY - inward * 0.10f, floor + 0.0075f, (float)LoadLock().Hatches!.Single(h=>h.Id=="D1-"+(isPort?"P":"S")).Z,
                0.05f, 0.0075f, 0.60f, thresholdColor, "D1 pressure-hatch threshold");
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-interstage",
                (float)LoadLock().Hatches!.Single(h=>h.Id=="D2-"+(isPort?"P":"S")).Y, floor + 0.0075f, maxStem - 0.07f,
                MathF.Min(0.60f, spanY * 0.40f), 0.0075f, 0.065f,
                thresholdColor, "D2 pressure-hatch threshold");
        }
        else
        {
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-interstage",
                (float)LoadLock().Hatches!.Single(h=>h.Id=="D2-"+(isPort?"P":"S")).Y, floor + 0.0075f, minStem + 0.07f,
                MathF.Min(0.60f, spanY * 0.40f), 0.0075f, 0.065f,
                thresholdColor, "D2 pressure-hatch threshold");
            PlaceInSpace(entities, loa, space, $"{prefix}-threshold-outer",
                outboardY + inward * 0.07f, floor + 0.0075f, midStem,
                0.065f, 0.0075f, MathF.Min(0.60f, spanZ * 0.40f),
                thresholdColor, "D3 vacuum-hatch threshold");
        }

        // A wall-mounted pressure control is provided at every interface.  It
        // is offset from the clear aperture, so a closed leaf can seal without
        // a control box becoming a hidden obstruction.
        var controlPositions = isStageA
            ? new[] { minStem + spanZ * 0.50f, maxStem - 1.54f }
            : new[] { maxStem - 0.34f, minStem + 0.34f };
        var controlLabels = isStageA ? new[] { "inner", "interstage" } : new[] { "interstage", "outer" };
        for (var i = 0; i < controlPositions.Length; i++)
        {
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-control-{controlLabels[i]}",
                controlY, floor + 1.25f, controlPositions[i],
                0.045f, 0.34f, 0.16f, panelColor,
                $"{controlLabels[i]} pressure-door control panel", "airlock pressure control", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-status-lamp-{controlLabels[i]}",
                controlY + inward * 0.055f, floor + 1.74f, controlPositions[i],
                0.035f, 0.08f, 0.08f, safetyColor,
                $"{controlLabels[i]} hatch status lamp", "airlock indication", LayerUtil, ShapeUtil);
        }

        // Removable bench over independent emergency gas assemblies.
        if (isStageA)
        {
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-suit-lockers",
                midY, floor + 1.15f, minStem + 0.48f,
                MathF.Max(0.6f, spanY * 0.5f - 0.18f), 1.15f, 0.30f,
                lockerColor, "EVA suit lockers", "airlock suit preparation", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-prep-bench",
                outboardY + inward * 0.40f, floor + 0.46f, minStem + 2.30f,
                0.225f, 0.045f, 1.50f,
                lockerColor, "removable EVA preparation bench", "airlock suit preparation", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-prep-bench-pad",
                outboardY + inward * 0.40f, floor + 0.54f, minStem + spanZ * 0.425f,
                MathF.Min(0.17f, spanY * 0.13f), 0.035f, MathF.Min(0.46f, spanZ * 0.12f),
                [0.48f, 0.52f, 0.58f], "bench restraint pad", "airlock suit preparation", LayerUtil, ShapeUtil);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-suit-service-panel",
                wallY, floor + 1.36f, minStem + spanZ * 0.30f,
                0.045f, 0.36f, 0.28f, lockerColor,
                "EVA umbilical and suit service panel", "airlock suit preparation", LayerUtil, ShapeUtil);
        }
        // One continuous handrail on the service wall is enough in a 1.6 m
        // chamber; duplicate rails on the hatch wall were the source of the
        // old bar forest and could cross the D1 aperture.
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-handhold-outboard",
            outboardRailY, floor + 1.38f, midStem,
            0.035f, 0.035f, MathF.Min(1.05f, MathF.Max(0.50f, (spanZ - 1.20f) * 0.5f)),
            safetyColor, "continuous handhold rail", "airlock crew restraint", LayerUtil, ShapeUtil);

        if (!isStageA) ceil = floor + LoadLock().Arrangement!.ChamberCeiling;
        // Keep lights below the chamber pressure ceiling.
        var lightCount = spanZ > 3.7f ? 2 : 1;
        for (var i = 0; i < lightCount; i++)
        {
            var t = lightCount == 1 ? 0.5f : (i == 0 ? 0.28f : 0.72f);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-overhead-light-{i + 1}",
                midY, ceil - 0.08f, minStem + spanZ * t,
                MathF.Min(0.16f, spanY * 0.10f), 0.035f, 0.22f,
                lightColor, "flush airlock overhead luminaire", "airlock lighting", LayerUtil, ShapeUtil);
        }
    }

    private static void AddLowerDeckAccessFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var prefix = "outfit-ACCESS";
        var midY = (minY + maxY) * 0.5f;
        var midStem = (minStem + maxStem) * 0.5f;
        var panel = new[] { 0.18f, 0.48f, 0.58f };
        var light = new[] { 0.42f, 0.62f, 0.68f };

        // ACCESS is a two-metre-wide vertical circulation trunk.  Keep its
        // centreline empty; the service panels and cableways belong on the
        // side boundaries rather than becoming another row of obstructions.
        foreach (var side in new[] { -1f, 1f })
        {
            var y = side < 0f ? minY + 0.07f : maxY - 0.07f;
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-panel-{(side < 0f ? "port" : "stbd")}",
                y, floor + 1.05f, Session.CalypsoInputs.UsesArr002 ? midStem - .8f : midStem, 0.025f, 0.34f, MathF.Min(0.34f, spanZ * 0.18f),
                panel, "access trunk service panel", "access trunk", LayerCorr, ShapeCorridor);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-cableway-{(side < 0f ? "port" : "stbd")}",
                y, ceil - 0.22f, midStem, 0.05f, 0.07f, MathF.Min(0.65f, spanZ * 0.28f),
                [0.36f, 0.40f, 0.44f], "access trunk cableway", "access trunk", LayerCorr, ShapeCorridor);
        }

        var lightCount = Math.Max(2, (int)MathF.Round(spanZ / 2.8f));
        for (var i = 0; i < lightCount; i++)
        {
            var t = (i + 0.5f) / lightCount;
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-light-{i}",
                midY, ceil - 0.10f, minStem + spanZ * t, MathF.Min(0.16f, spanY * 0.10f), 0.035f, 0.12f,
                light, "access trunk luminaire", "access trunk", LayerCorr, ShapeCorridor);
        }
    }

    private static void AddLowerDeckCrossingFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var prefix = "outfit-CROSSING";
        var midStem = (minStem + maxStem) * 0.5f;
        var panel = new[] { 0.20f, 0.42f, 0.50f };
        var light = new[] { 0.42f, 0.62f, 0.68f };

        // CROSSING is the broad transverse junction.  The overhead modules
        // are deliberately short and flush; no transverse beam is allowed to
        // span the hatch or the clear walking envelope.
        var lightCount = 4;
        for (var i = 0; i < lightCount; i++)
        {
            var t = (i + 0.5f) / lightCount;
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-light-{i}",
                minY + spanY * t, ceil - 0.10f, midStem, 0.32f, 0.035f, 0.08f,
                light, "crossing luminaire", "crossing", LayerCorr, ShapeCorridor);
        }

        foreach (var side in new[] { -1f, 1f })
        {
            var y = side < 0f ? minY + 0.10f : maxY - 0.10f;
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-service-panel-{(side < 0f ? "port" : "stbd")}",
                y, floor + 1.28f, midStem, 0.04f, 0.48f, MathF.Min(0.34f, spanZ * 0.30f),
                panel, "crossing service panel", "crossing", LayerCorr, ShapeCorridor);
        }

        // A pair of low edge strips gives the junction a readable boundary in
        // the viewer without turning the open centre into a rail maze.
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-edge-strip-port",
            minY + 0.28f, floor + 0.06f, midStem, 0.10f, 0.018f, spanZ * 0.34f,
            [0.28f, 0.34f, 0.40f], "crossing edge protection", "crossing", LayerCorr, ShapeCorridor);
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-edge-strip-stbd",
            maxY - 0.28f, floor + 0.06f, midStem, 0.10f, 0.018f, spanZ * 0.34f,
            [0.28f, 0.34f, 0.40f], "crossing edge protection", "crossing", LayerCorr, ShapeCorridor);
    }

    private static void AddLowerDeckFuelFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var prefix = "outfit-FUEL";
        var midY = (minY + maxY) * 0.5f;
        var lch4Y = minY + spanY * 0.28f;
        var loxY = minY + spanY * 0.72f;
        var lch4Stem = minStem + spanZ * 0.30f;
        var rcsStem = minStem + spanZ * 0.76f;

        // This is a low service volume, not a shirtsleeves room.  The fit-out
        // is therefore tank saddles, isolation hardware, and side-mounted
        // pipe runs, leaving a central technician crawl route between them.
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-lch4-saddle",
            lch4Y, floor + 0.12f, lch4Stem, 0.78f, 0.10f, 0.30f,
            [0.34f, 0.26f, 0.22f], "LCH4 tank saddle", "propellant service", LayerUtil, ShapeUtil);
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-lox-saddle",
            loxY, floor + 0.12f, lch4Stem, 0.78f, 0.10f, 0.30f,
            [0.24f, 0.34f, 0.44f], "LOX tank saddle", "propellant service", LayerUtil, ShapeUtil);
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-rcs-saddle",
            midY, floor + 0.12f, rcsStem, 0.58f, 0.10f, 0.26f,
            [0.32f, 0.34f, 0.38f], "RCS tank saddle", "propellant service", LayerUtil, ShapeUtil);

        var trunk = new[] { 0.44f, 0.48f, 0.54f };
        foreach (var side in new[] { -1f, 1f })
        {
            var y = side < 0f ? minY + 0.24f : maxY - 0.24f;
            for (var i = 0; i < 3; i++)
            {
                var t = 0.18f + i * 0.30f;
                PlaceTechnicalFitout(entities, loa, space, $"{prefix}-trunk-{(side < 0f ? "port" : "stbd")}-{i}",
                    y, ceil - 0.13f, minStem + spanZ * t, 0.08f, 0.06f, MathF.Min(0.48f, spanZ * 0.14f),
                    trunk, "propellant service trunk", "propellant service", LayerUtil, ShapeUtil);
            }
        }

        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-isolation-panel",
            midY, floor + 0.72f, minStem + spanZ * 0.92f, 0.44f, 0.18f, 0.28f,
            [0.62f, 0.38f, 0.18f], "propellant isolation panel", "propellant service", LayerUtil, ShapeUtil);
        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-service-rail",
            midY, floor + 0.08f, minStem + spanZ * 0.92f, MathF.Min(0.8f, spanY * 0.30f), 0.035f, 0.06f,
            [0.56f, 0.48f, 0.28f], "propellant service threshold", "propellant service", LayerUtil, ShapeUtil);
    }

    private static void AddLowerDeckUtilityFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var prefix = "outfit-UTILITY_M1";
        var rackColor = new[] { 0.26f, 0.32f, 0.38f };
        var panelColor = new[] { 0.20f, 0.52f, 0.62f };
        var trayColor = new[] { 0.36f, 0.42f, 0.48f };

        // Two maintainable equipment banks run fore/aft.  Their inboard faces
        // stay outside the seven-metre central aisle, so systems remain
        // serviceable without converting the room into an obstacle course.
        for (var i = 0; i < 4; i++)
        {
            var t = (i + 0.5f) / 4f;
            var zStem = minStem + spanZ * t;
            foreach (var side in new[] { -1f, 1f })
            {
                if (CalypsoCad.Session.CalypsoInputs.UsesArr002 && i == 2)
                    continue; // leave both utility working bays clear
                var y = side < 0f ? minY + 0.70f : maxY - 0.70f;
                var label = side < 0f ? "port" : "stbd";
                PlaceTechnicalFitout(entities, loa, space, $"{prefix}-rack-{label}-{i}",
                    y, floor + 0.92f, zStem, 0.42f, 0.64f, MathF.Min(0.62f, spanZ * 0.10f),
                    rackColor, "utility equipment rack", "utility M1", LayerUtil, ShapeUtil);
                PlaceTechnicalFitout(entities, loa, space, $"{prefix}-panel-{label}-{i}",
                    // Put the controls on the inboard rack faces.  The
                    // outboard faces are shell-side service voids and are
                    // not reachable from the clear centre aisle.
                    side < 0f ? minY + 1.185f : maxY - 1.185f, floor + 1.04f, zStem,
                    0.055f, 0.24f, MathF.Min(0.28f, spanZ * 0.055f),
                    panelColor, "utility rack control panel", "utility M1", LayerUtil, ShapeUtil);
            }
        }

        for (var i = 0; i < 4; i++)
        {
            var zStem = minStem + spanZ * ((i + 0.5f) / 4f);
            PlaceTechnicalFitout(entities, loa, space, $"{prefix}-overhead-tray-{i}",
                (minY + maxY) * 0.5f, ceil - 0.12f, zStem, 0.10f, 0.06f, MathF.Min(0.52f, spanZ * 0.10f),
                trayColor, "utility overhead cable tray", "utility M1", LayerUtil, ShapeUtil);
        }

        PlaceTechnicalFitout(entities, loa, space, $"{prefix}-aft-manifold",
            (minY + maxY) * 0.5f, floor + 1.24f, minStem + spanZ * 0.92f,
            MathF.Min(0.75f, spanY * 0.20f), 0.48f, 0.08f,
            [0.26f, 0.40f, 0.50f], "utility aft service manifold", "utility M1", LayerUtil, ShapeUtil);
    }

    private static void AddVerticalStairFitoutRevH(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var prefix = "outfit-STAIRS_P";
        var deckUps = DeckStructureElevations(lockDoc);
        var clearWidth = MathF.Min(1.25f, MathF.Max(0.90f, spanY - 0.80f));
        var stairYPort = minY + clearWidth * 0.5f;
        var stairYStbd = maxY - clearWidth * 0.5f;
        var landingY = (minY + maxY) * 0.5f;
        var landingHalfY = MathF.Max(clearWidth * 0.5f, spanY * 0.5f - 0.08f);
        var nearStem = minStem + MathF.Max(0.42f, MathF.Min(0.55f, spanZ * 0.10f));
        var halfRise = MathF.Min(deckUps[1] - deckUps[0], deckUps[2] - deckUps[1]) * 0.5f;
        var risersPerFlight = Math.Max(2, (int)MathF.Ceiling(halfRise / 0.19f));
        // Keep each flight in the forward/aft part of the shaft.  The 0.12 m
        // allowance is consumed by the flight helper, so the clear run still
        // lands on a usable 0.24–0.32 m tread rather than becoming a ladder.
        var run = risersPerFlight * 0.28f + 0.12f;
        var farStem = nearStem + run;
        if (farStem > maxStem - 0.42f)
        {
            farStem = maxStem - 0.42f;
            run = farStem - nearStem;
        }
        if (run < risersPerFlight * 0.22f + 0.12f)
            return;

        var mid01 = (deckUps[0] + deckUps[1]) * 0.5f;
        var mid12 = (deckUps[1] + deckUps[2]) * 0.5f;
        // Shared landings span both parallel flights.  They are small stair
        // platforms, not deck plates: the shaft remains open around them.
        PlaceStairSolid(entities, loa, $"{prefix}-landing-dm1", landingY, deckUps[0] + 0.045f,
            nearStem, landingHalfY, 0.045f, 0.38f,
            [0.42f, 0.47f, 0.52f], "landing", -1);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-mid-dm1-d0", landingY, mid01 + 0.045f,
            farStem, landingHalfY, 0.045f, 0.38f,
            [0.42f, 0.47f, 0.52f], "landing", -1);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-d0", landingY, deckUps[1] + 0.045f,
            nearStem, landingHalfY, 0.045f, 0.38f,
            [0.42f, 0.47f, 0.52f], "landing", 0);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-mid-d0-dp1", landingY, mid12 + 0.045f,
            farStem, landingHalfY, 0.045f, 0.38f,
            [0.42f, 0.47f, 0.52f], "landing", 0);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-dp1", landingY, deckUps[2] + 0.045f,
            nearStem, landingHalfY, 0.045f, 0.38f,
            [0.42f, 0.47f, 0.52f], "landing", 1);

        // Each deck rise is a compact U-shaped switchback: two flights turn
        // around an intermediate landing, keeping the tread pitch and head
        // clearance credible in the narrow vertical core.
        AddVerticalStairFlight(
            entities, loa, prefix, "dm1-mid", deckUps[0], mid01,
            nearStem, farStem, 1f, stairYPort, clearWidth, -1);
        AddVerticalStairFlight(
            entities, loa, prefix, "mid-d0", mid01, deckUps[1],
            farStem, nearStem, -1f, stairYStbd, clearWidth, -1);
        AddVerticalStairFlight(
            entities, loa, prefix, "d0-mid", deckUps[1], mid12,
            nearStem, farStem, 1f, stairYPort, clearWidth, 0);
        AddVerticalStairFlight(
            entities, loa, prefix, "mid-dp1", mid12, deckUps[2],
            farStem, nearStem, -1f, stairYStbd, clearWidth, 0);
    }

    private static void AddVerticalStairFitout(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        if (!CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            AddVerticalStairFitoutRevH(entities, lockDoc, loa, space, minY, maxY, minStem, maxStem, spanY, spanZ);
            return;
        }

        var prefix = "outfit-STAIRS_P";
        var deckUps = DeckStructureElevations(lockDoc);
        var clearWidth = MathF.Min(1.25f, MathF.Max(0.90f, spanY - 0.80f));
        var stairYPort = minY + clearWidth * 0.5f + (Session.CalypsoInputs.Ramp ? .21f : .12f);
        var stairYStbd = maxY - clearWidth * 0.5f - (Session.CalypsoInputs.Ramp ? .21f : .12f);
        var landingY = (minY + maxY) * 0.5f;
        var landingHalfY = MathF.Max(clearWidth * 0.5f, spanY * 0.5f - (Session.CalypsoInputs.Ramp ? .17f : .08f));
        const float landingDepth = 1.2f;
        const float run = 2.8f;
        if(Session.CalypsoInputs.Ramp) minStem+=.125f;
        var nearStem = minStem + landingDepth * 0.5f;
        var farStem = minStem + landingDepth * 1.5f + run;
        if (farStem + landingDepth * 0.5f > maxStem + 0.001f)
            throw new InvalidOperationException("Stair shaft cannot accommodate the required treads and landings.");
        var mid01 = (deckUps[0] + deckUps[1]) * 0.5f;
        var mid12 = (deckUps[1] + deckUps[2]) * 0.5f;
        // Shared landings span both parallel flights.  They are small stair
        // platforms, not deck plates: the shaft remains open around them.
        PlaceStairSolid(entities, loa, $"{prefix}-landing-dm1", landingY, deckUps[0] + 0.025f,
            nearStem, landingHalfY, 0.025f, landingDepth * 0.5f,
            [0.42f, 0.47f, 0.52f], "landing", -1);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-mid-dm1-d0", landingY, mid01 - 0.045f,
            farStem, landingHalfY, 0.045f, landingDepth * 0.5f,
            [0.42f, 0.47f, 0.52f], "landing", -1);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-d0", landingY, deckUps[1] + 0.025f,
            nearStem, landingHalfY, 0.025f, landingDepth * 0.5f,
            [0.42f, 0.47f, 0.52f], "landing", 0);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-mid-d0-dp1", landingY, mid12 - 0.045f,
            farStem, landingHalfY, 0.045f, landingDepth * 0.5f,
            [0.42f, 0.47f, 0.52f], "landing", 0);
        PlaceStairSolid(entities, loa, $"{prefix}-landing-dp1", landingY, deckUps[2] + 0.025f,
            nearStem, landingHalfY, 0.025f, landingDepth * 0.5f,
            [0.42f, 0.47f, 0.52f], "landing", 1);

        // Each deck rise is a compact U-shaped switchback: two flights turn
        // around an intermediate landing, keeping the tread pitch and head
        // clearance credible in the narrow vertical core.
        AddVerticalStairFlight(
            entities, loa, prefix, "dm1-mid", deckUps[0], mid01,
            nearStem + landingDepth * 0.5f, farStem - landingDepth * 0.5f, 1f, stairYPort, clearWidth, -1);
        AddVerticalStairFlight(
            entities, loa, prefix, "mid-d0", mid01, deckUps[1],
            farStem - landingDepth * 0.5f, nearStem + landingDepth * 0.5f, -1f, stairYStbd, clearWidth, -1);
        AddVerticalStairFlight(
            entities, loa, prefix, "d0-mid", deckUps[1], mid12,
            nearStem + landingDepth * 0.5f, farStem - landingDepth * 0.5f, 1f, stairYPort, clearWidth, 0);
        AddVerticalStairFlight(
            entities, loa, prefix, "mid-dp1", mid12, deckUps[2],
            farStem - landingDepth * 0.5f, nearStem + landingDepth * 0.5f, -1f, stairYStbd, clearWidth, 0);
    }

    private static void AddVerticalStairFlight(
        List<CadEntity> entities,
        float loa,
        string prefix,
        string flight,
        float lowFloor,
        float highFloor,
        float firstStem,
        float lastStem,
        float direction,
        float stairY,
        float clearWidth,
        int deck)
    {
        var rise = highFloor - lowFloor;
        if (rise < 1.0f)
            return;

        var availableRun = MathF.Abs(lastStem - firstStem) - (Session.CalypsoInputs.UsesArr002 ? 0f : 0.12f);
        var risers = CalypsoCad.Session.CalypsoInputs.UsesArr002 ? 10 : Math.Max(2, (int)MathF.Ceiling(rise / 0.19f));
        var treadDepth = availableRun / risers;
        if (treadDepth < 0.20f || treadDepth > 0.34f)
            return;

        var riserHeight = rise / risers;
        var treadColor = new[] { 0.70f, 0.52f, 0.26f };
        var riserColor = new[] { 0.43f, 0.48f, 0.54f };
        var railColor = new[] { 0.60f, 0.66f, 0.72f };
        var stringerColor = new[] { 0.31f, 0.36f, 0.42f };

        for (var i = 0; i < risers; i++)
        {
            var z = firstStem + direction * (treadDepth * (i + 0.5f));
            var top = lowFloor + riserHeight * (i + 1);
            var treadUp = top - 0.045f;
            PlaceStairSolid(entities, loa, $"{prefix}-flight-{flight}-tread-{i + 1:00}",
                stairY, treadUp, z, clearWidth * 0.5f, 0.045f, treadDepth * 0.5f,
                treadColor, "tread", deck);

            // Closed riser face and two side stringer blocks make the flight a
            // structural stair assembly rather than a row of floating shelves.
            var riserStem = firstStem + direction * (Session.CalypsoInputs.Ramp ? treadDepth*i+.035f : treadDepth*(i+1));
            var faceHeight=Session.CalypsoInputs.Ramp ? riserHeight-.09f : riserHeight;
            var riserUp = lowFloor + riserHeight*i + faceHeight/2;
            PlaceStairSolid(entities, loa, $"{prefix}-flight-{flight}-riser-{i + 1:00}",
                stairY, riserUp, riserStem, clearWidth * 0.5f, faceHeight * 0.5f, 0.035f,
                riserColor, "riser", deck);
            foreach (var side in new[] { -1f, 1f })
            {
                var y = stairY + side * (clearWidth * 0.5f - 0.08f);
                PlaceStairSolid(entities, loa, $"{prefix}-flight-{flight}-stringer-{(side < 0f ? "port" : "stbd")}-{i + 1:00}",
                    y, top - (Session.CalypsoInputs.Ramp ? .135f : .15f), z + (Session.CalypsoInputs.Ramp ? direction*.035f : 0),
                    .06f, Session.CalypsoInputs.Ramp ? .045f : .08f, Session.CalypsoInputs.Ramp ? (treadDepth-.07f)/2 : treadDepth*.43f,
                    stringerColor, "stringer", deck);
            }
        }

        // Guardrails follow the stair pitch as a stepped rail.  The side
        // clear width remains the named 1.25 m walking width.
        // These are compact switchback flights. Keep both handrails inside
        // the canonical core boundary; an outward offset would turn the
        // guardrail into an orphan outside STAIRS_P in the compartment map.
        var railHalf=Session.CalypsoInputs.Ramp ? .02f : .035f;
        var railOffset = Session.CalypsoInputs.UsesArr002 ? clearWidth / 2 + railHalf : MathF.Max(0.07f, clearWidth * 0.5f - 0.06f);
        for (var sideIndex = 0; sideIndex < 2; sideIndex++)
        {
            var side = sideIndex == 0 ? -1f : 1f;
            var y = stairY + side * railOffset;
            for (var i = 0; i < risers; i += Session.CalypsoInputs.Ramp && i==risers-2 ? 1 : 2)
            {
                var z = firstStem + direction * (treadDepth * (i + 0.5f));
                var top = lowFloor + riserHeight * (i + 1);
                var postHeight = 1.02f;
                PlaceStairSolid(entities, loa, $"{prefix}-flight-{flight}-post-{(side < 0f ? "port" : "stbd")}-{i + 1:00}",
                    y, top + postHeight * 0.5f, z, railHalf, postHeight * 0.5f, railHalf,
                    railColor, "guard-post", deck);

                var next = Math.Min(risers - 1, i + 2);
                if (next <= i)
                    continue;
                var nextZ = firstStem + direction * (treadDepth * (next + 0.5f));
                var nextTop = lowFloor + riserHeight * (next + 1);
                var halfZ = MathF.Abs(nextZ - z) * 0.5f + (Session.CalypsoInputs.Ramp ? -railHalf : railHalf);
                var railUp = Session.CalypsoInputs.Ramp ? top + postHeight : (top + nextTop) * 0.5f + postHeight;
                PlaceStairSolid(entities, loa, $"{prefix}-flight-{flight}-handrail-{(side < 0f ? "port" : "stbd")}-{i + 1:00}",
                    y, railUp, (z + nextZ) * 0.5f, railHalf, railHalf, halfZ,
                    railColor, "handrail", deck);
            }
        }
    }

    private static void PlaceStairSolid(
        List<CadEntity> entities,
        float loa,
        string name,
        float y,
        float up,
        float zStem,
        float halfY,
        float halfUp,
        float halfZ,
        float[] color,
        string component,
        int deck)
    {
        halfY = MathF.Abs(halfY);
        halfUp = MathF.Abs(halfUp);
        halfZ = MathF.Abs(halfZ);
        if (halfY < 0.02f || halfUp < 0.02f || halfZ < 0.02f
            || !BoxFits(y, up, zStem, halfY, halfUp, halfZ))
            return;

        var entity = MakeSolid(
            name,
            LayerHab,
            ShapeHab,
            LockToWorld(y, up, zStem, loa),
            new Vector3(halfY, halfUp, halfZ),
            color,
            "outfit");
        entity.Level = deck;
        entity.Properties!["functional"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["verticalCore"] = JsonSerializer.SerializeToElement("STAIRS_P");
        entity.Properties["deckIndependent"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["stairComponent"] = JsonSerializer.SerializeToElement(component);
        entity.Properties["minimumAccessClearanceM"] = JsonSerializer.SerializeToElement(1.25f);
        entities.Add(entity);
    }

    private static void AddElevatorFitoutRevH(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        var prefix = "outfit-ELEV_S";
        var midY = (minY + maxY) * 0.5f;
        var midStem = (minStem + maxStem) * 0.5f;
        var doorStem = maxStem - 0.08f;
        var doorHalfY = 0.50f;
        var doorHalfUp = 1.05f;
        var doorColor = new[] { 0.43f, 0.48f, 0.55f };
        var guideColor = new[] { 0.54f, 0.60f, 0.68f };
        var sillColor = new[] { 0.66f, 0.57f, 0.34f };
        var carColor = new[] { 0.34f, 0.40f, 0.47f };

        // Every deck gets a recognisable landing: sill, split sliding door,
        // jambs, lintel, and a local call/control panel. The landing door is
        // aligned with the generated ELEV-S-DOOR-* opening at the aft end of
        // the shaft, rather than floating in the middle of the room.
        PlaceElevatorSolid(entities, loa, space, $"{prefix}-door-sill-d{space.Level}",
            midY, floor + 0.06f, doorStem, doorHalfY + 0.04f, 0.06f, 0.07f,
            sillColor, "landing-sill");
        foreach (var side in new[] { -1f, 1f })
        {
            var sideName = side < 0f ? "port" : "stbd";
            PlaceElevatorSolid(entities, loa, space, $"{prefix}-door-frame-{sideName}-d{space.Level}",
                midY + side * (doorHalfY + 0.07f), floor + doorHalfUp, doorStem,
                0.055f, doorHalfUp, 0.055f, doorColor, "landing-door-frame");
            PlaceElevatorSolid(entities, loa, space, $"{prefix}-door-leaf-{sideName}-d{space.Level}",
                midY + side * 0.25f, floor + doorHalfUp, doorStem,
                0.245f, doorHalfUp - 0.04f, 0.025f, doorColor, "landing-door-leaf");

            // The rails are segmented by deck for fabrication, but together
            // form a continuous guide system from DK−1 through DK+1.
            var railY = side < 0f ? minY + 0.22f : maxY - 0.22f;
            foreach (var foreAft in new[] { minStem + 0.22f, maxStem - 0.22f })
            {
                PlaceElevatorSolid(entities, loa, space,
                    $"{prefix}-guide-{sideName}-{(foreAft < midStem ? "fore" : "aft")}-d{space.Level}",
                    railY, (floor + ceil) * 0.5f, foreAft,
                    0.04f, MathF.Max(0.55f, (ceil - floor) * 0.45f), 0.04f,
                    guideColor, "guide-rail");
            }
        }

        PlaceElevatorSolid(entities, loa, space, $"{prefix}-lintel-d{space.Level}",
            midY, floor + doorHalfUp * 2f + 0.06f, doorStem,
            doorHalfY + 0.07f, 0.055f, 0.055f, doorColor, "landing-door-frame");
        PlaceElevatorSolid(entities, loa, space, $"{prefix}-call-panel-d{space.Level}",
            maxY - 0.22f, floor + 1.20f, maxStem - 0.48f,
            0.045f, 0.28f, 0.10f, [0.20f, 0.45f, 0.56f], "landing-call-panel");

        // A simple car shell is parked at D0 so the model defines an actual
        // lift car, not merely a generic block on the lower deck. The aft
        // face remains the split door; the other faces and ceiling define the
        // passenger volume while preserving a visible clear interior.
        if (space.Level == 0)
        {
            var carHalfY = MathF.Min(0.95f, spanY * 0.34f);
            var carHalfZ = MathF.Min(0.72f, spanZ * 0.25f);
            var carStem = doorStem - carHalfZ;
            var carHalfUp = 1.04f;
            var carFloor = floor + 0.08f;
            PlaceElevatorSolid(entities, loa, space, $"{prefix}-car-floor",
                midY, carFloor, carStem, carHalfY, 0.07f, carHalfZ, carColor, "car-floor");
            PlaceElevatorSolid(entities, loa, space, $"{prefix}-car-ceiling",
                midY, carFloor + carHalfUp * 2f, carStem, carHalfY, 0.045f, carHalfZ, carColor, "car-ceiling");
            foreach (var side in new[] { -1f, 1f })
            {
                var sideName = side < 0f ? "port" : "stbd";
                PlaceElevatorSolid(entities, loa, space, $"{prefix}-car-side-{sideName}",
                    midY + side * (carHalfY - 0.045f), carFloor + carHalfUp, carStem,
                    0.045f, carHalfUp, carHalfZ, carColor, "car-side-wall");
                PlaceElevatorSolid(entities, loa, space, $"{prefix}-car-door-leaf-{sideName}",
                    midY + side * 0.25f, carFloor + carHalfUp, doorStem - 0.04f,
                    0.245f, carHalfUp - 0.04f, 0.025f, doorColor, "car-door-leaf");
            }
            PlaceElevatorSolid(entities, loa, space, $"{prefix}-car-rear",
                midY, carFloor + carHalfUp, carStem - carHalfZ + 0.045f,
                carHalfY, carHalfUp, 0.045f, carColor, "car-rear-wall");
        }
    }

    private static void AddElevatorFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ)
    {
        if (!CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            AddElevatorFitoutRevH(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ);
            return;
        }

        // Work in a local frame where the landing faces aft, then rotate it to face the central access.
        var actualMinY = minY;
        var actualMaxY = maxY;
        var actualMinStem = minStem;
        var actualMaxStem = maxStem;
        var yCenter = (actualMinY + actualMaxY) * 0.5f;
        var zCenter = (actualMinStem + actualMaxStem) * 0.5f;
        (spanY, spanZ) = (spanZ, spanY);
        minY = yCenter - spanY * 0.5f;
        maxY = yCenter + spanY * 0.5f;
        minStem = zCenter - spanZ * 0.5f;
        maxStem = zCenter + spanZ * 0.5f;
        void Place(string name, float y, float up, float z, float hy, float hu, float hz, float[] color, string component) =>
            PlaceElevatorSolid(entities, loa, space, name, yCenter - (z - zCenter), up, zCenter + (y - yCenter),
                hz, hu, hy, color, component);
        var prefix = "outfit-ELEV_S";
        var midY = (minY + maxY) * 0.5f;
        var midStem = (minStem + maxStem) * 0.5f;
        var doorMid = midY - LoadLock().Arrangement!.LiftDoorOffset;
        var doorStem = maxStem - 0.08f;
        var doorHalfY = 0.50f;
        var doorHalfUp = 1.05f;
        var doorColor = new[] { 0.43f, 0.48f, 0.55f };
        var guideColor = new[] { 0.54f, 0.60f, 0.68f };
        var sillColor = new[] { 0.66f, 0.57f, 0.34f };
        var carColor = new[] { 0.34f, 0.40f, 0.47f };

        // Every deck gets a recognisable landing: sill, split sliding door,
        // jambs, lintel, and a local call/control panel. The landing door is
        // aligned with the generated ELEV-S-DOOR-* opening at the inboard side of
        // the shaft, rather than floating in the middle of the room.
        Place($"{prefix}-door-sill-d{space.Level}",
            doorMid, floor - 0.07f, doorStem, doorHalfY + 0.04f, 0.07f, 0.07f,
            sillColor, "landing-sill");
        foreach (var side in new[] { -1f, 1f })
        {
            var sideName = side < 0f ? "port" : "stbd";
            Place($"{prefix}-door-frame-{sideName}-d{space.Level}",
                doorMid + side * (doorHalfY + 0.07f), floor + doorHalfUp, doorStem,
                0.055f, doorHalfUp, 0.015f, doorColor, "landing-door-frame");
            Place($"{prefix}-door-leaf-{sideName}-d{space.Level}",
                doorMid + side * 0.25f, floor + doorHalfUp, doorStem - (side < 0 ? .034f : .069f),
                0.245f, doorHalfUp - 0.04f, 0.015f, doorColor, "landing-door-leaf");

            // The rails are segmented by deck for fabrication, but together
            // form a continuous guide system from DK−1 through DK+1.
            var railY = side < 0f ? minY + 0.22f : maxY - 0.22f;
            foreach (var foreAft in new[] { minStem + 0.22f, maxStem - 0.22f })
            {
                Place($"{prefix}-guide-{sideName}-{(foreAft < midStem ? "fore" : "aft")}-d{space.Level}",
                    railY, (floor + ceil) * 0.5f, foreAft,
                    0.04f, MathF.Max(0.55f, (ceil - floor) * 0.45f), 0.04f,
                    guideColor, "guide-rail");
            }
        }

        Place($"{prefix}-lintel-d{space.Level}",
            doorMid, floor + doorHalfUp * 2f + 0.06f, doorStem,
            doorHalfY + 0.07f, 0.055f, 0.055f, doorColor, "landing-door-frame");
        Place($"{prefix}-call-panel-d{space.Level}",
            maxY - 0.22f, floor + 1.20f, maxStem - 0.48f,
            0.045f, 0.28f, 0.10f, [0.20f, 0.45f, 0.56f], "landing-call-panel");

        // A simple car shell is parked at D0 so the model defines an actual
        // lift car, not merely a generic block on the lower deck. The aft
        // face remains the split door; the other faces and ceiling define the
        // passenger volume while preserving a visible clear interior.
        if (space.Level == 0)
        {
            var carHalfY = 0.90f;
            var carHalfZ = 1.0f;
            var carStem = doorStem - 0.10f - carHalfZ;
            var carHalfUp = 1.14f;
            var carFloor = floor - 0.07f;
            Place($"{prefix}-car-floor",
                midY, carFloor, carStem, carHalfY, 0.07f, carHalfZ, carColor, "car-floor");
            Place($"{prefix}-car-ceiling",
                midY, carFloor + carHalfUp * 2f, carStem, carHalfY, 0.045f, carHalfZ, carColor, "car-ceiling");
            foreach (var side in new[] { -1f, 1f })
            {
                var sideName = side < 0f ? "port" : "stbd";
                Place($"{prefix}-car-side-{sideName}",
                    midY + side * (carHalfY - 0.045f), carFloor + carHalfUp, carStem - .04f,
                    0.045f, carHalfUp, carHalfZ - .04f, carColor, "car-side-wall");
                Place($"{prefix}-car-door-leaf-{sideName}",
                    doorMid + side * 0.25f, carFloor + carHalfUp, doorStem - (side < 0 ? .12f : .155f),
                    0.245f, carHalfUp - 0.08f, 0.015f, doorColor, "car-door-leaf");
            }
            Place($"{prefix}-car-rear",
                midY, carFloor + carHalfUp, carStem - carHalfZ + 0.045f,
                carHalfY, carHalfUp, 0.045f, carColor, "car-rear-wall");
        }
    }

    private static void PlaceElevatorSolid(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        float y,
        float up,
        float zStem,
        float halfY,
        float halfUp,
        float halfZ,
        float[] color,
        string component)
    {
        var before = entities.Count;
        PlaceTechnicalFitout(entities, loa, space, name, y, up, zStem, halfY, halfUp, halfZ,
            color, component, "vertical circulation", LayerHab, ShapeHab);
        if (entities.Count <= before)
            return;

        var entity = entities[^1];
        entity.Properties ??= new Dictionary<string, JsonElement>();
        entity.Properties["verticalCore"] = JsonSerializer.SerializeToElement("ELEV_S");
        if (CalypsoCad.Session.CalypsoInputs.UsesArr002 && component is "car-floor" or "landing-sill")
            entity.Points![0][1] = up; // Recess into the pit below the finished landing.
        entity.Properties["elevatorAssembly"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["elevatorComponent"] = JsonSerializer.SerializeToElement(component);
        entity.Properties["deckIndependent"] = JsonSerializer.SerializeToElement(component is "guide-rail");
    }

    private static void PlaceTechnicalFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        float y,
        float up,
        float zStem,
        float halfY,
        float halfUp,
        float halfZ,
        float[] color,
        string function,
        string serviceZone,
        Guid layer,
        Guid shape)
    {
        var before = entities.Count;
        PlaceInSpace(entities, loa, space, name, y, up, zStem, halfY, halfUp, halfZ, color, "technical fitout");
        if (entities.Count <= before)
            return;

        var entity = entities[^1];
        entity.LayerId = layer;
        entity.ShapeId = shape;
        entity.Properties ??= new Dictionary<string, JsonElement>();
        entity.Properties["functional"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["technicalFitout"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["fitoutFunction"] = JsonSerializer.SerializeToElement(function);
        entity.Properties["serviceZone"] = JsonSerializer.SerializeToElement(serviceZone);
        entity.Properties["maintainable"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["minimumAccessClearanceM"] = JsonSerializer.SerializeToElement(0.75f);
    }

    private static void AddCabinLivingFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ,
        bool bookCrewLayout,
        LockCabinFitout spec)
    {
        var name = space.Name ?? "CABIN";
        var prefix = $"outfit-{name}";
        var berthCount = Math.Clamp(spec.Berths, 1, 2);
        var berthWidth = Math.Clamp(RequirePositive(spec.BerthWidth, $"livingFitout.{name}.berthWidth"), 0.45f, spanY * 0.42f);
        var berthLength = Math.Clamp(RequirePositive(spec.BerthLength, $"livingFitout.{name}.berthLength"), 1.6f, spanZ * 0.38f);
        var berthDeckUp = Math.Clamp(RequirePositive(spec.BerthDeckUp, $"livingFitout.{name}.berthDeckUp"), 0.25f, MathF.Max(0.35f, ceil - floor - 0.65f));
        var doorClear = Math.Clamp(RequirePositive(spec.DoorClear, $"livingFitout.{name}.doorClear"), 0.85f, spanZ * 0.3f);
        // The book cabin detail is oriented fore at the entry and aft at the
        // wet-wall: bunks run on the starboard side, lockers and the worktop
        // sit on the port side.  The old CAD fit-out had these mirrored.
        var berthY = maxY - berthWidth * 0.5f - 0.08f;
        var berthZ = minStem + MathF.Min(2.20f, spanZ * 0.31f);
        var padColor = name.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase)
            ? new[] { 0.68f, 0.74f, 0.82f }
            : new[] { 0.82f, 0.80f, 0.74f };
        var bunkStackPitch = MathF.Min(1.05f, MathF.Max(0.90f, ceil - floor - 1.40f));
        // A 2.10 m C0n ceiling leaves a compact but usable 0.90 m vertical
        // berth pitch. Keep the upper berth below the ceiling rather than
        // letting its headboard become an impossible overhead obstruction.
        var headboardHalfUp = MathF.Min(0.25f, MathF.Max(0.16f, (ceil - floor) * 0.12f));

        for (var i = 0; i < berthCount; i++)
        {
            var up = floor + berthDeckUp + i * bunkStackPitch;
            var headboardUp = MathF.Min(up + 0.30f, ceil - headboardHalfUp - 0.04f);
            var suffix = i == 0 ? "berth" : $"berth-{i + 1}";
            PlaceLivingFixture(entities, loa, space, $"{prefix}-{suffix}",
                berthY, up, berthZ, berthWidth * 0.5f, 0.075f, berthLength * 0.5f,
                [0.32f, 0.34f, 0.38f], "sleeping berth", "habitation", 0.60f);
            PlaceLivingFixture(entities, loa, space, $"{prefix}-{suffix}-pad",
                berthY, up + 0.11f, berthZ, MathF.Max(0.18f, berthWidth * 0.5f - 0.035f), 0.045f,
                MathF.Max(0.65f, berthLength * 0.5f - 0.05f), padColor, "mattress and restraint pad", "habitation", 0.60f);
            PlaceLivingFixture(entities, loa, space, $"{prefix}-{suffix}-headboard",
                berthY, headboardUp, berthZ - berthLength * 0.5f + 0.06f,
                berthWidth * 0.5f, headboardHalfUp, 0.045f, [0.38f, 0.40f, 0.44f], "berth headboard", "habitation", 0.60f);
            PlaceLivingFixture(entities, loa, space, $"{prefix}-{suffix}-restraint",
                berthY - berthWidth * 0.5f + 0.04f, up + 0.18f, berthZ,
                0.025f, 0.06f, berthLength * 0.42f, [0.54f, 0.42f, 0.28f], "microgravity restraint rail", "habitation", 0.60f);
        }

        PlaceLivingFixture(entities, loa, space, $"{prefix}-berth-storage",
            berthY, floor + 0.34f, berthZ, berthWidth * 0.5f - 0.04f, 0.18f, berthLength * 0.42f,
            [0.24f, 0.28f, 0.32f], "under-berth storage", "habitation", 0.60f);

        var lockerWidth = Math.Clamp(RequirePositive(spec.LockerWidth, $"livingFitout.{name}.lockerWidth"), 0.30f, spanY * 0.35f);
        var lockerLength = Math.Clamp(RequirePositive(spec.LockerDepth, $"livingFitout.{name}.lockerLength"), 0.60f, spanZ * 0.35f);
        var lockerHeight = Math.Clamp(RequirePositive(spec.LockerHeight, $"livingFitout.{name}.lockerHeight"), 1.80f, MathF.Max(1.90f, ceil - floor - 0.12f));
        var lockerY = minY + lockerWidth * 0.5f + 0.08f;
        // Keep the entire port locker beyond the centered door sweep.
        var setback = Session.CalypsoInputs.Ramp ? doorClear + .10f : .20f;
        var lockerZ = minStem + lockerLength * 0.5f + setback;
        PlaceLivingFixture(entities, loa, space, $"{prefix}-locker",
            lockerY, floor + lockerHeight * 0.5f, lockerZ, lockerWidth * 0.5f, lockerHeight * 0.5f, lockerLength * 0.5f,
            [0.28f, 0.32f, 0.37f], "full-height personal effects locker", "habitation", 0.60f);

        var deskClear = MathF.Max(0.70f, (float)(spec.ClearPath > 0 ? spec.ClearPath : 0.70));
        // The book calls for a 1.20 m port worktop.  Cap it by the named
        // circulation datum instead of the old generic 40% beam heuristic:
        // in a 1.92 m cabin this gives 1.20 m and leaves the required 0.70 m
        // approach when the seat is stowed.
        var deskWidth = Math.Clamp(RequirePositive(spec.DeskWidth, $"livingFitout.{name}.deskWidth"), 0.40f,
            MathF.Max(0.40f, spanY - deskClear - 0.02f));
        var deskDepth = Math.Clamp(RequirePositive(spec.DeskDepth, $"livingFitout.{name}.deskDepth"), 0.28f, spanZ * 0.2f);
        var deskY = minY + deskWidth * 0.5f + 0.08f;
        var deskZ = MathF.Min(maxStem - deskDepth * 0.5f - 1.65f, minStem + MathF.Max(2.80f, spanZ * 0.50f));
        PlaceLivingFixture(entities, loa, space, $"{prefix}-worktop",
            deskY, floor + 0.78f, deskZ, deskWidth * 0.5f, 0.045f, deskDepth * 0.5f,
            [0.45f, 0.40f, 0.34f], "fold-down personal workstation", "habitation", 0.60f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-worktop-seat",
            deskY + MathF.Min(0.18f, deskWidth * 0.15f), floor + 0.38f, deskZ,
            0.20f, 0.16f, MathF.Min(0.20f, deskDepth * 0.5f),
            [0.40f, 0.42f, 0.46f], "fold-down work seat, stowed under worktop", "habitation", 0.60f);

        if (spec.WetUnit)
            AddBookWetUnitAndEmergencyUtilityFitout(entities, loa, space, minY, maxY, floor, ceil, minStem, maxStem, spanY, spanZ, spec);

        PlaceLivingFixture(entities, loa, space, $"{prefix}-utility-panel",
            maxY - 0.09f, floor + 1.58f, minStem + MathF.Min(0.55f, doorClear * 0.55f),
            0.055f, 0.22f, 0.18f, [0.24f, 0.48f, 0.54f], "crew services panel", "ECLSS and power", 0.60f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-overhead-light",
            (minY + maxY) * 0.5f, ceil - 0.08f, minStem + doorClear + 0.60f,
            MathF.Min(0.20f, spanY * 0.12f), 0.025f, 0.28f, [0.70f, 0.78f, 0.82f], "sleeping-cell light", "habitation", 0.60f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-supply-diffuser",
            minY + 0.14f, ceil - 0.14f, minStem + doorClear + 0.42f,
            0.10f, 0.045f, 0.20f, [0.46f, 0.58f, 0.62f], "conditioned-air diffuser", "ECLSS", 0.60f);

        // Book detail: bunk-head lamp/outlet on starboard, ventilation on the
        // opposite port wall.  Keep both on the fore end of the bunk so they
        // do not turn the central circulation strip into a service chase.
        PlaceLivingFixture(entities, loa, space, $"{prefix}-bunk-lamp-outlet",
            maxY - 0.13f, floor + 1.42f, berthZ - berthLength * 0.5f + 0.18f,
            0.05f, 0.08f, 0.12f, [0.72f, 0.78f, 0.82f], "bunk-head lamp and power/data outlet", "habitation and power", 0.60f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-bunk-vent",
            minY + 0.13f, ceil - 0.32f, berthZ - berthLength * 0.5f + 0.18f,
            0.05f, 0.12f, 0.14f, [0.46f, 0.58f, 0.62f], "bunk-head ventilation diffuser", "ECLSS", 0.60f);
    }

    private static void AddBookWetUnitAndEmergencyUtilityFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ,
        LockCabinFitout spec)
    {
        var prefix = $"outfit-{space.Name}";
        var width = spec.WetUnitWidth > 0 ? spec.WetUnitWidth : spec.WetUnitSize;
        var depth = spec.WetUnitDepth > 0 ? spec.WetUnitDepth : spec.WetUnitSize;
        width = Math.Clamp(RequirePositive(width, "livingFitout.cabin.wetUnitWidth"), 0.70f, spanY - 0.20f);
        depth = Math.Clamp(RequirePositive(depth, "livingFitout.cabin.wetUnitDepth"), 0.90f, MathF.Min(spanZ * 0.28f, spanZ - 0.60f));
        var sideMargin = 0.06f;
        var utilityGap = Math.Clamp(RequirePositive(spec.EmergencyUtilityBoxGap, "livingFitout.cabin.emergencyUtilityBoxGap"), 0.04f, 0.16f);
        var utilityWidthRequested = Math.Clamp(RequirePositive(spec.EmergencyUtilityBoxWidth, "livingFitout.cabin.emergencyUtilityBoxWidth"), 0.28f, spanY * 0.34f);
        var utilityWidth = MathF.Min(utilityWidthRequested, MathF.Max(0.28f, spanY - sideMargin * 2f - (float)width - utilityGap));
        var wetOnPort = string.Equals(spec.WetUnitSide, "port", StringComparison.OrdinalIgnoreCase);
        var wetY0 = wetOnPort ? minY + sideMargin : maxY - sideMargin - (float)width;
        var wetY1 = wetY0 + (float)width;
        var wetZ1 = maxStem - 0.24f;
        var wetZ0 = MathF.Max(minStem + 0.30f, wetZ1 - (float)depth);
        var wetY = (wetY0 + wetY1) * 0.5f;
        var wetZ = (wetZ0 + wetZ1) * 0.5f;
        PendingWetUnits.Add((space.Name ?? "CABIN", space.Level, LockToWorld(wetY, floor, wetZ, loa), spec.WetUnitSource));

        if (!spec.EmergencyUtilityBox)
            return;

        var utilityDepth = Math.Clamp(RequirePositive(spec.EmergencyUtilityBoxDepth, "livingFitout.cabin.emergencyUtilityBoxDepth"), 0.60f, MathF.Min(spanZ * 0.28f, wetZ1 - minStem - 0.30f));
        var utilityHeight = MathF.Min(RequirePositive(spec.EmergencyUtilityBoxHeight, "livingFitout.cabin.emergencyUtilityBoxHeight"), ceil - floor - 0.16f);
        var utilityY0 = wetOnPort ? wetY1 + utilityGap : wetY0 - utilityGap - utilityWidth;
        var utilityY1 = utilityY0 + utilityWidth;
        var utilityY = (utilityY0 + utilityY1) * 0.5f;
        var utilityZ1 = wetZ1;
        var utilityZ0 = utilityZ1 - utilityDepth;
        var utilityZ = (utilityZ0 + utilityZ1) * 0.5f;
        var emergencyColor = new[] { 0.74f, 0.40f, 0.12f };

        PlaceLivingFixture(entities, loa, space, $"{prefix}-emergency-utilities-box",
            utilityY, floor + utilityHeight * 0.5f, utilityZ,
            utilityWidth * 0.5f, utilityHeight * 0.5f, utilityDepth * 0.5f,
            emergencyColor, "emergency utilities cabinet adjacent to wet unit", "emergency and ECLSS", 0.60f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-emergency-utilities-box-access",
            utilityY, floor + MathF.Min(1.22f, utilityHeight * 0.56f), utilityZ0 + 0.035f,
            MathF.Max(0.10f, utilityWidth * 0.32f), MathF.Min(0.54f, utilityHeight * 0.24f), 0.025f,
            [0.88f, 0.62f, 0.18f], "emergency utilities access panel", "emergency and ECLSS", 0.60f);
    }

    private static readonly List<(string Cabin, int Deck, Vector3 Center, string? Source)> PendingWetUnits = [];

    private static void PlaceCanonicalCabinWetUnits(List<CadEntity> entities)
    {
        if (PendingWetUnits.Count == 0)
            return;

        var sourceDir = Path.GetDirectoryName(GetLockPath())
                        ?? throw new InvalidOperationException("Lock path has no directory.");
        var cache = new Dictionary<string, CadDocument>(StringComparer.OrdinalIgnoreCase);
        foreach (var pending in PendingWetUnits)
        {
            var relative = string.IsNullOrWhiteSpace(pending.Source)
                ? "crew-wet-stall/stall.cadjson"
                : pending.Source.Replace('/', Path.DirectorySeparatorChar);
            var unitPath = Path.GetFullPath(Path.Combine(sourceDir, relative));
            if (!cache.TryGetValue(unitPath, out var unit))
            {
                if (!File.Exists(unitPath))
                    throw new FileNotFoundException("Canonical cabin wet unit missing.", unitPath);
                unit = CadDocumentFile.Open(unitPath);
                cache[unitPath] = unit;
            }

            var host = new CadDocument { Layers = [], Entities = entities };
            var before = entities.Count;
            CadDocumentMerge.Merge(
                host,
                unit,
                new CadTransform { Center = [pending.Center.X, pending.Center.Y, pending.Center.Z], RotationY = 0f },
                $"outfit-{pending.Cabin}-wet-unit");
            for (var i = before; i < entities.Count; i++)
            {
                var entity = entities[i];
                entity.LayerId = LayerHab;
                entity.Level = pending.Deck;
                EncodeShipBox(entity);
                entity.Properties ??= new Dictionary<string, JsonElement>();
                entity.Properties["interiorOnly"] = JsonSerializer.SerializeToElement(true);
                entity.Properties["role"] = JsonSerializer.SerializeToElement("outfit");
                entity.Properties["livingFunction"] = JsonSerializer.SerializeToElement("canonical cabin wet unit");
            }

            var tray = entities.Single(e => e.Name == $"outfit-{pending.Cabin}-wet-unit/tray");
            var floorHost = entities
                .Where(e => e.Name?.Contains("-face-top") == true && e.Points is { Count: >= 2 }
                            && Math.Abs(e.Points[0][1] + e.Points[1][1] - pending.Center.Y) < 0.02f
                            && Math.Abs(e.Points[0][0] - pending.Center.X) < e.Points[1][0] + 0.2f
                            && Math.Abs(e.Points[0][2] - pending.Center.Z) < e.Points[1][2] + 0.2f)
                .OrderBy(e => Math.Abs(e.Points![0][0] - pending.Center.X) + Math.Abs(e.Points[0][2] - pending.Center.Z))
                .First();
            RelateWetUnitPart(tray, floorHost);
            foreach (var entity in entities.Where(e => e.Name?.StartsWith($"outfit-{pending.Cabin}-wet-unit/", StringComparison.OrdinalIgnoreCase) == true && e.Id != tray.Id))
                RelateWetUnitPart(entity, tray);
            SeatEmergencyBoxBesideWetUnit(entities, pending.Cabin, tray);
        }

        PendingWetUnits.Clear();
    }

    private static void SeatEmergencyBoxBesideWetUnit(List<CadEntity> entities, string cabin, CadEntity tray)
    {
        if (tray.Points is not { Count: >= 2 })
            return;
        var trayX1 = tray.Points[0][0] + tray.Points[1][0];
        foreach (var name in new[] { $"outfit-{cabin}-emergency-utilities-box", $"outfit-{cabin}-emergency-utilities-box-access" })
        {
            var box = entities.FirstOrDefault(e => e.Name == name);
            if (box?.Points is not { Count: >= 2 })
                continue;
            var gap = box.Points[0][0] - box.Points[1][0] - trayX1;
            if (gap >= 0.02f && gap <= 0.18f)
                continue;
            var targetX0 = trayX1 + 0.06f;
            var dx = targetX0 - (box.Points[0][0] - box.Points[1][0]);
            box.Points[0][0] += dx;
        }
    }

    private static void RelateWetUnitPart(CadEntity entity, CadEntity parent)
    {
        entity.Properties ??= new Dictionary<string, JsonElement>();
        entity.Properties["physicalRelationship"] = JsonSerializer.SerializeToElement(new
        {
            parent = parent.Id,
            relation = "canonical wet unit part",
            constraint = "canonical assembly",
            offsetM = WetUnitOffset(entity, parent),
        });
    }

    private static float[] WetUnitOffset(CadEntity entity, CadEntity parent)
    {
        var a = WetUnitCenter(entity);
        var b = WetUnitCenter(parent);
        return [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
    }

    private static float[] WetUnitCenter(CadEntity entity)
    {
        if (CadBoxGeometry.TryGetBox(entity, out var center, out _))
            return [center.X, center.Y, center.Z];
        if (entity.MeshVertices is { Count: > 0 } verts)
            return [
                (verts.Min(v => v[0]) + verts.Max(v => v[0])) * 0.5f,
                (verts.Min(v => v[1]) + verts.Max(v => v[1])) * 0.5f,
                (verts.Min(v => v[2]) + verts.Max(v => v[2])) * 0.5f];
        if (entity.Center is { Length: >= 3 } c)
            return [c[0], c[1], c[2]];
        throw new InvalidOperationException($"No center for {entity.Name}");
    }

    private static void EncodeShipBox(CadEntity entity)
    {
        if (!string.Equals(entity.Kind, "box", StringComparison.OrdinalIgnoreCase))
            return;
        if (!CadBoxGeometry.TryGetBox(entity, out var center, out var halfExtents))
            return;
        entity.Points = [[center.X, center.Y, center.Z], [halfExtents.X, halfExtents.Y, halfExtents.Z]];
    }

    private static void AddGalleyLivingFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ,
        LockGalleyFitout spec)
    {
        var prefix = "outfit-GALLEY";
        var counterDepth = Math.Clamp(RequirePositive(spec.CounterDepth, "livingFitout.galley.counterDepth"), 0.45f, spanY * 0.28f);
        var counterHeight = Math.Clamp(RequirePositive(spec.CounterHeight, "livingFitout.galley.counterHeight"), 0.75f, MathF.Max(0.9f, ceil - floor - 0.7f));
        var applianceDepth = Math.Clamp(RequirePositive(spec.ApplianceDepth, "livingFitout.galley.applianceDepth"), 0.40f, spanY * 0.25f);
        var lineY = minY + counterDepth * 0.5f + 0.18f;
        var lineHalfZ = MathF.Min(3.7f, spanZ * 0.34f);
        var lineZ = (minStem + maxStem) * 0.5f;
        var counterUp = floor + counterHeight * 0.5f;
        PlaceLivingFixture(entities, loa, space, $"{prefix}-counter",
            lineY, counterUp, lineZ, counterDepth * 0.5f, counterHeight * 0.5f, lineHalfZ,
            [0.62f, 0.65f, 0.68f], "galley work line", "food service", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-counter-top",
            lineY, floor + counterHeight + 0.025f, lineZ, counterDepth * 0.5f, 0.025f, lineHalfZ,
            [0.78f, 0.80f, 0.82f], "food-preparation surface", "food service", 1.10f);

        var applianceY = lineY;
        PlaceLivingFixture(entities, loa, space, $"{prefix}-sink",
            applianceY, floor + counterHeight + 0.08f, minStem + spanZ * 0.26f,
            applianceDepth * 0.5f, 0.06f, 0.42f, [0.72f, 0.77f, 0.80f], "potable-water sink", "water and waste", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-cooktop",
            applianceY, floor + counterHeight + 0.075f, minStem + spanZ * 0.425f,
            applianceDepth * 0.5f, 0.055f, 0.48f, [0.28f, 0.30f, 0.32f], "induction cooktop", "food service", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-cold-store",
            applianceY, floor + 0.88f, minStem + spanZ * 0.78f,
            applianceDepth * 0.5f, 0.82f, 0.48f, [0.44f, 0.55f, 0.62f], "refrigerated food store", "food service", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-pantry",
            applianceY, floor + 1.25f, minStem + spanZ * 0.10f,
            applianceDepth * 0.5f, 1.20f, 0.38f, [0.50f, 0.40f, 0.28f], "dry-goods pantry", "food service", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-waste-sorter",
            applianceY, floor + 0.48f, minStem + spanZ * 0.90f,
            applianceDepth * 0.5f, 0.42f, 0.30f, [0.36f, 0.40f, 0.42f], "galley waste and grey-water sorter", "water and waste", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-hood",
            lineY, ceil - 0.20f, lineZ, MathF.Min(0.34f, applianceDepth * 0.5f), 0.08f, lineHalfZ,
            [0.38f, 0.42f, 0.46f], "galley vapour and particulate hood", "ECLSS", 1.10f);

        var tableWidth = Math.Clamp(RequirePositive(spec.TableWidth, "livingFitout.galley.tableWidth"), 0.70f, spanY * 0.30f);
        var tableDepth = Math.Clamp(RequirePositive(spec.TableDepth, "livingFitout.galley.tableDepth"), 0.45f, spanZ * 0.22f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-fold-table",
            maxY - tableWidth * 0.5f - 0.30f, floor + 0.76f, minStem + MathF.Min(1.65f, spanZ * 0.18f),
            tableWidth * 0.5f, 0.045f, tableDepth * 0.5f, [0.42f, 0.36f, 0.30f],
            "fold-down meal table", "habitation", 1.10f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-service-panel",
            maxY - 0.13f, floor + 1.55f, minStem + spanZ * (Session.CalypsoInputs.UsesArr002 ? .68f : .52f),
            0.07f, 0.24f, 0.28f, [0.26f, 0.48f, 0.54f], "galley service isolation panel", "ECLSS and power", 1.10f);
    }

    private static void AddLoungeLivingFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ,
        LockLoungeFitout spec)
    {
        var prefix = "outfit-LOUNGE";
        var tableWidth = FitLivingDimension(spec.TableWidth, "livingFitout.lounge.tableWidth", spanY * 0.35f);
        var tableDepth = FitLivingDimension(spec.TableDepth, "livingFitout.lounge.tableDepth", spanZ * 0.22f);
        var tableZ = minStem + spanZ * 0.54f;
        PlaceLivingFixture(entities, loa, space, $"{prefix}-dining-table",
            (minY + maxY) * 0.5f, floor + 0.78f, tableZ, tableWidth * 0.5f, 0.045f, tableDepth * 0.5f,
            [0.42f, 0.36f, 0.30f], "restraint dining table", "habitation", 0.85f);

        var seatDepth = FitLivingDimension(spec.SeatDepth, "livingFitout.lounge.seatDepth", spanY * 0.24f);
        var seatHeight = FitLivingDimension(spec.SeatHeight, "livingFitout.lounge.seatHeight", 0.70f);
        var seatHalfZ = MathF.Min(1.25f, spanZ * 0.16f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-sofa-port",
            minY + seatDepth * 0.5f + 0.22f, floor + seatHeight * 0.5f, tableZ,
            seatDepth * 0.5f, seatHeight * 0.5f, seatHalfZ, [0.34f, 0.40f, 0.46f],
            "port restraint sofa", "habitation", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-sofa-stbd",
            maxY - seatDepth * 0.5f - 0.22f, floor + seatHeight * 0.5f, tableZ,
            seatDepth * 0.5f, seatHeight * 0.5f, seatHalfZ, [0.34f, 0.40f, 0.46f],
            "starboard restraint sofa", "habitation", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-media-console",
            (minY + maxY) * 0.5f, floor + 0.62f, minStem + 0.72f,
            MathF.Min(1.1f, spanY * 0.25f), 0.58f, MathF.Min(0.28f, spanZ * 0.08f),
            [0.28f, 0.34f, 0.40f], "shared communications and recreation console", "habitation and comms", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-storage",
            (minY + maxY) * 0.5f, floor + 0.78f, maxStem - 0.72f,
            MathF.Min(1.1f, spanY * 0.25f), 0.72f, MathF.Min(0.28f, spanZ * 0.08f),
            [0.42f, 0.36f, 0.30f], "shared stores and tableware cabinet", "habitation", 0.85f);
        foreach (var side in new[] { ("port", minY + 0.16f), ("stbd", maxY - 0.16f) })
        {
            PlaceLivingFixture(entities, loa, space, $"{prefix}-handhold-{side.Item1}",
                side.Item2, floor + 1.36f, tableZ, 0.045f, 0.045f, MathF.Min(0.65f, spanZ * 0.12f),
                [0.58f, 0.60f, 0.64f], "microgravity handhold", "habitation", 0.85f);
        }
    }

    private static void AddInfirmaryLivingFitout(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        float minY,
        float maxY,
        float floor,
        float ceil,
        float minStem,
        float maxStem,
        float spanY,
        float spanZ,
        LockInfirmaryFitout spec)
    {
        var prefix = "outfit-INFIRMARY";
        var bedWidth = Math.Clamp(RequirePositive(spec.BedWidth, "livingFitout.infirmary.bedWidth"), 0.65f, spanY * 0.32f);
        var bedLength = Math.Clamp(RequirePositive(spec.BedLength, "livingFitout.infirmary.bedLength"), 1.75f, spanZ * 0.32f);
        var bedHeight = Math.Clamp(RequirePositive(spec.BedHeight, "livingFitout.infirmary.bedHeight"), 0.40f, 0.80f);
        var bedY = maxY - bedWidth * 0.5f - 0.72f;
        var bedZ = minStem + spanZ * 0.56f;
        PlaceLivingFixture(entities, loa, space, $"{prefix}-exam-bed",
            bedY, floor + bedHeight, bedZ, bedWidth * 0.5f, 0.10f, bedLength * 0.5f,
            [0.72f, 0.78f, 0.82f], "restrained medical exam bed", "medical", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-exam-pad",
            bedY, floor + bedHeight + 0.13f, bedZ, MathF.Max(0.25f, bedWidth * 0.5f - 0.04f), 0.055f,
            MathF.Max(0.75f, bedLength * 0.5f - 0.06f), [0.88f, 0.90f, 0.92f], "medical restraint pad", "medical", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-restraint-port",
            bedY - bedWidth * 0.5f + 0.04f, floor + bedHeight + 0.30f, bedZ,
            0.035f, 0.22f, bedLength * 0.42f, [0.46f, 0.50f, 0.54f], "patient restraint rail", "medical", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-restraint-stbd",
            bedY + bedWidth * 0.5f - 0.04f, floor + bedHeight + 0.30f, bedZ,
            0.035f, 0.22f, bedLength * 0.42f, [0.46f, 0.50f, 0.54f], "patient restraint rail", "medical", 0.85f);

        PlaceLivingFixture(entities, loa, space, $"{prefix}-medication-cabinet",
            maxY - 0.30f, floor + 1.02f, minStem + 1.15f,
            0.24f, 0.96f, 0.36f, [0.34f, 0.46f, 0.52f], "medication and consumables cabinet", "medical", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-diagnostic-rack",
            maxY - 0.30f, floor + 1.05f, maxStem - 1.00f,
            0.24f, 0.98f, 0.38f, [0.28f, 0.44f, 0.54f], "diagnostic and monitoring rack", "medical and power", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-hand-wash",
            maxY - 0.32f, floor + 0.92f, maxStem - 0.28f,
            0.24f, 0.05f, 0.36f, [0.72f, 0.77f, 0.80f], "medical hand-wash basin", "water and waste", 0.85f);
        PlaceLivingFixture(entities, loa, space, $"{prefix}-overhead-service",
            bedY, ceil - 0.16f, bedZ, MathF.Min(0.42f, bedWidth * 0.45f), 0.06f, MathF.Min(0.68f, bedLength * 0.35f),
            [0.40f, 0.52f, 0.58f], "medical oxygen, power, and data service panel", "medical and ECLSS", 0.85f);
    }

    private static void PlaceLivingFixture(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        float y,
        float up,
        float zStem,
        float halfY,
        float halfUp,
        float halfZ,
        float[] color,
        string function,
        string serviceZone,
        float requiredClearance)
    {
        var before = entities.Count;
        PlaceInSpace(entities, loa, space, name, y, up, zStem, halfY, halfUp, halfZ, color, "outfit");
        if (entities.Count <= before)
            return;

        var entity = entities[^1];
        entity.Properties ??= new Dictionary<string, JsonElement>();
        entity.Properties["functional"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["livingFunction"] = JsonSerializer.SerializeToElement(function);
        entity.Properties["serviceZone"] = JsonSerializer.SerializeToElement(serviceZone);
        entity.Properties["minimumAccessClearanceM"] = JsonSerializer.SerializeToElement(requiredClearance);
        entity.Properties["maintainable"] = JsonSerializer.SerializeToElement(true);
    }

    private static float FitLivingDimension(double value, string name, float maximum)
    {
        var requested = RequirePositive(value, name);
        return MathF.Min(requested, MathF.Max(0.06f, maximum));
    }

    private static CadEntity? FindSpace(List<CadEntity> entities, string name) =>
        entities.FirstOrDefault(e =>
            string.Equals(e.Kind, "space", StringComparison.OrdinalIgnoreCase)
            && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    private static bool HasNamed(List<CadEntity> entities, string name) =>
        entities.Any(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    private static bool TrySpaceAabb(
        CadEntity space,
        float loa,
        out float minY,
        out float maxY,
        out float floor,
        out float ceil,
        out float minStem,
        out float maxStem)
    {
        minY = float.PositiveInfinity;
        maxY = float.NegativeInfinity;
        minStem = float.PositiveInfinity;
        maxStem = float.NegativeInfinity;
        floor = 0f;
        ceil = 0f;
        if (space.Points is not { Count: >= 3 } pts)
            return false;
        floor = pts[0][1];
        foreach (var p in pts)
        {
            minY = MathF.Min(minY, p[0]);
            maxY = MathF.Max(maxY, p[0]);
            var stem = loa * 0.5f - p[2];
            minStem = MathF.Min(minStem, stem);
            maxStem = MathF.Max(maxStem, stem);
        }

        ceil = floor + MathF.Max(0.4f, space.Height);
        return maxY - minY > 0.2f && maxStem - minStem > 0.2f && ceil > floor;
    }

    private static void PlaceInSpace(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        float y,
        float up,
        float zStem,
        float hy,
        float hu,
        float hz,
        float[] color,
        string role)
    {
        if (!TrySpaceAabb(space, loa, out var minY, out var maxY, out var floor, out var ceil, out var minStem, out var maxStem))
            return;
        hy = MathF.Min(MathF.Abs(hy), MathF.Max(0.04f, (maxY - minY) * 0.45f));
        hu = MathF.Min(MathF.Abs(hu), MathF.Max(0.04f, (ceil - floor) * 0.45f));
        hz = MathF.Min(MathF.Abs(hz), MathF.Max(0.04f, (maxStem - minStem) * 0.45f));
        var yLo = minY + hy + 0.02f;
        var yHi = maxY - hy - 0.02f;
        var finish = Session.CalypsoInputs.UsesArr002 && (name.StartsWith("outfit-AIRLOCK_") &&
            (name.EndsWith("-deck") || name.Contains("-threshold-")) || name=="outfit-CROSSING-deck-plate");
        var uLo = finish ? floor-hu : floor + hu + 0.02f;
        if (finish && !name.Contains("-threshold-")) up = uLo;
        var uHi = ceil - hu - 0.02f;
        var zLo = minStem + hz + 0.02f;
        var zHi = maxStem - hz - 0.02f;
        if (yHi < yLo || uHi < uLo || zHi < zLo)
            return;
        y = Math.Clamp(y, yLo, yHi);
        up = Math.Clamp(up, uLo, uHi);
        zStem = Math.Clamp(zStem, zLo, zHi);
        for (var n = 0; n < 8 && !BoxFits(y, up, zStem, hy, hu, hz); n++)
        {
            hy *= 0.8f;
            hu *= 0.8f;
            hz *= 0.8f;
            if (hy < 0.04f || hu < 0.04f || hz < 0.04f)
                return;
        }

        if (!BoxFits(y, up, zStem, hy, hu, hz))
            return;
        var center = LockToWorld(y, up, zStem, loa);
        var solid = MakeSolid(name, LayerHab, ShapeHab, center, new Vector3(hy, hu, hz), color, role);
        // Outfit placement is owned by the space that supplied the datum.  Do
        // not leave the historical default (D0) on DK-1/DK+1 furnishings: a
        // deck filter, exporter, or downstream CAD consumer must be able to
        // answer where the object belongs without re-deriving it from its X/Z
        // coordinates.
        solid.Level = space.Level;
        entities.Add(solid);
    }

    internal static bool BoxFitsPublic(float y, float up, float zFromStem, float hy, float hu, float hz) =>
        BoxFits(y, up, zFromStem, hy, hu, hz);

    /// <summary>
    /// Shrink athwart/fore-aft half-extents until the AABB sits inside the IML (fail-closed sizing).
    /// </summary>
    internal static bool TryFitBoxHalfExtents(
        float y,
        float up,
        float zFromStem,
        ref float halfY,
        float halfUp,
        ref float halfZ,
        float minHalf = 0.012f)
    {
        var hy = MathF.Abs(halfY);
        var hz = MathF.Abs(halfZ);
        var hu = MathF.Abs(halfUp);
        for (var n = 0; n < 20; n++)
        {
            if (hy < minHalf || hz < minHalf)
                return false;
            if (BoxFits(y, up, zFromStem, hy, hu, hz))
            {
                halfY = hy;
                halfZ = hz;
                return true;
            }

            hy *= 0.92f;
            hz *= 0.96f;
        }

        return false;
    }

    private static bool BoxFits(float y, float up, float zFromStem, float hy, float hu, float hz)
    {
        for (var ix = -1; ix <= 1; ix += 2)
        for (var iy = -1; iy <= 1; iy += 2)
        for (var iz = -1; iz <= 1; iz += 2)
        {
            if (!InsideHull(y + ix * hy, up + iy * hu, zFromStem + iz * hz, -0.005f))
                return false;
        }

        return true;
    }

    private static void ClampAllBoxesInside(List<CadEntity> entities, float loa)
    {
        foreach (var box in entities.Where(e => string.Equals(e.Kind, "box", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            if (box.Points is not { Count: >= 2 })
                continue;
            var c = box.Points[0];
            var h = box.Points[1];
            var y = c[0];
            var up = c[1];
            var zStem = loa * 0.5f - c[2];
            var hy = MathF.Abs(h[0]);
            var hu = MathF.Abs(h[1]);
            var hz = MathF.Abs(h[2]);
            var name = box.Name ?? "";
            // Steel structure must keep its station/alignment — never warp toward centerline.
            // Shrink in place; drop the bar if it still pokes the IML.
            var isStructure = name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
                              || name.StartsWith("bh-", StringComparison.OrdinalIgnoreCase)
                              || name.StartsWith("girder-", StringComparison.OrdinalIgnoreCase)
                              || name.StartsWith("coaming-", StringComparison.OrdinalIgnoreCase)
                              || name.StartsWith("ramp-", StringComparison.OrdinalIgnoreCase);
            // Full-depth webs/BHs are ship plates — keep hu; only trim athwart into the IML.
            var keepPlateHeight = name.Contains("web-solid", StringComparison.OrdinalIgnoreCase)
                                  || name.StartsWith("bh-", StringComparison.OrdinalIgnoreCase);
            var ok = BoxFits(y, up, zStem, hy, hu, hz);
            if (!ok && box.Properties?.GetValueOrDefault("role").ToString() == "arrangement-fitout")
                throw new InvalidDataException($"ARR-002 fixture {name} exceeds hull clearance.");
            for (var n = 0; n < 12 && !ok; n++)
            {
                hy *= 0.82f;
                if (!keepPlateHeight)
                    hu *= 0.82f;
                if (!isStructure)
                {
                    hz *= 0.82f;
                    var mid = HullHeightAt(zStem) * 0.5f;
                    y *= 0.8f;
                    up = mid + (up - mid) * 0.8f;
                    zStem = Math.Clamp(zStem, 0.25f, loa - 0.25f);
                }

                ok = hy >= 0.03f && hu >= 0.03f && hz >= 0.03f && BoxFits(y, up, zStem, hy, hu, hz);
            }

            if (!ok)
            {
                entities.Remove(box);
                continue;
            }

            var w = LockToWorld(y, up, zStem, loa);
            box.Points[0] = [w.X, w.Y, w.Z];
            box.Points[1] = [hy, hu, hz];
            box.Height = hu * 2f;
            box.Thickness = hy * 2f;
        }
    }

    /// <summary>
    /// Emit the lock-defined internal equipment as installation solids. These are deliberately
    /// simple maintainable boxes, but every box has a subsystem, boundary, and fabrication id so
    /// the arrangement is more than untracked furniture.
    /// </summary>
    private static void AddFunctionalInternalSystems(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        IReadOnlyDictionary<string, CadEntity> spaces,
        float loa)
    {
        var systems = lockDoc.Systems
                      ?? throw new InvalidOperationException("Lock missing functional systems");
        var propulsion = systems.Propulsion
                         ?? throw new InvalidOperationException("Lock missing propulsion systems");

        var fuel = FindSpace(spaces, "FUEL", -1);
        if (fuel is not null)
        {
            PlaceSystemRelative(entities, loa, fuel, "sys-tank-lch4", "propulsion", "propellant-lch4",
                0.28f, 0.50f, 0.30f, new Vector3(1.12f, 0.92f, 1.72f), [0.46f, 0.32f, 0.28f], LayerUtil, ShapeUtil,
                "P-SYS-TANK-LCH4");
            PlaceSystemRelative(entities, loa, fuel, "sys-tank-lox", "propulsion", "propellant-lox",
                0.72f, 0.50f, 0.30f, new Vector3(1.12f, 0.92f, 1.72f), [0.32f, 0.42f, 0.54f], LayerUtil, ShapeUtil,
                "P-SYS-TANK-LOX");
            PlaceSystemRelative(entities, loa, fuel, "sys-tank-rcs", "propulsion", "propellant-rcs",
                0.50f, 0.50f, 0.76f, new Vector3(0.72f, 0.72f, 0.88f), [0.40f, 0.40f, 0.44f], LayerUtil, ShapeUtil,
                "P-SYS-TANK-RCS");
            PlaceSystemRelative(entities, loa, fuel, "sys-fuel-service-panel", "propulsion", "propellant-service",
                0.50f, 0.20f, 0.92f, new Vector3(0.68f, 0.22f, 0.58f), [0.56f, 0.42f, 0.24f], LayerUtil, ShapeUtil,
                "P-SYS-FUEL-SERVICE-PANEL");
        }

        var eng = FindSpace(spaces, "ENG", 0);
        if (eng is not null)
        {
            PlaceSystemRelative(entities, loa, eng, "sys-reactor", "power", "reactor",
                0.50f, 0.58f, 0.50f, new Vector3(1.18f, 1.25f, 1.30f), [0.62f, 0.43f, 0.28f], LayerEng, ShapeEng,
                "P-SYS-REACTOR");
            PlaceSystemRelative(entities, loa, eng, "sys-engine-mount-port", "propulsion", "main-engine-mount-port",
                0.20f, 0.50f, 0.22f, new Vector3(0.34f, 0.52f, 1.18f), [0.32f, 0.34f, 0.38f], LayerEng, ShapeEng,
                "P-SYS-ENGINE-MOUNT-P");
            PlaceSystemRelative(entities, loa, eng, "sys-engine-mount-stbd", "propulsion", "main-engine-mount-stbd",
                0.80f, 0.50f, 0.22f, new Vector3(0.34f, 0.52f, 1.18f), [0.32f, 0.34f, 0.38f], LayerEng, ShapeEng,
                "P-SYS-ENGINE-MOUNT-S");
            PlaceSystemRelative(entities, loa, eng, "sys-power-bus-port", "power", "bus-port",
                0.22f, 0.52f, 0.18f, new Vector3(0.42f, 0.62f, 1.0f), [0.30f, 0.38f, 0.48f], LayerEng, ShapeEng,
                "P-SYS-POWER-BUS-P");
            PlaceSystemRelative(entities, loa, eng, "sys-power-bus-stbd", "power", "bus-stbd",
                0.78f, 0.52f, 0.18f, new Vector3(0.42f, 0.62f, 1.0f), [0.30f, 0.38f, 0.48f], LayerEng, ShapeEng,
                "P-SYS-POWER-BUS-S");
            PlaceSystemRelative(entities, loa, eng, "sys-battery-port", "power", "battery-port",
                0.25f, 0.22f, 0.78f, new Vector3(0.62f, 0.52f, 0.72f), [0.27f, 0.33f, 0.42f], LayerEng, ShapeEng,
                "P-SYS-BATTERY-P");
            PlaceSystemRelative(entities, loa, eng, "sys-battery-stbd", "power", "battery-stbd",
                0.75f, 0.22f, 0.78f, new Vector3(0.62f, 0.52f, 0.72f), [0.27f, 0.33f, 0.42f], LayerEng, ShapeEng,
                "P-SYS-BATTERY-S");
            PlaceSystemRelative(entities, loa, eng, "sys-eclss-air", "life-support", "air-revitalization",
                0.23f, 0.78f, 0.56f, new Vector3(0.52f, 0.48f, 0.72f), [0.40f, 0.54f, 0.58f], LayerEng, ShapeEng,
                "P-SYS-ECLSS-AIR");
            PlaceSystemRelative(entities, loa, eng, "sys-eclss-water", "life-support", "water-processing",
                0.50f, 0.78f, 0.56f, new Vector3(0.52f, 0.48f, 0.72f), [0.32f, 0.50f, 0.58f], LayerEng, ShapeEng,
                "P-SYS-ECLSS-WATER");
            PlaceSystemRelative(entities, loa, eng, "sys-eclss-waste", "life-support", "waste-processing",
                0.77f, 0.78f, 0.56f, new Vector3(0.52f, 0.48f, 0.72f), [0.44f, 0.40f, 0.46f], LayerEng, ShapeEng,
                "P-SYS-ECLSS-WASTE");
            PlaceSystemRelative(entities, loa, eng, "sys-avionics-flight", "avionics", "flight-computers",
                0.23f, 0.82f, Session.CalypsoInputs.UsesArr002 ? .9f : .84f, new Vector3(0.50f, 0.45f, 0.62f), [0.28f, 0.46f, 0.58f], LayerEng, ShapeEng,
                "P-SYS-AVIONICS-FLIGHT");
            PlaceSystemRelative(entities, loa, eng, "sys-avionics-nav", "avionics", "navigation",
                0.50f, 0.82f, Session.CalypsoInputs.UsesArr002 ? .9f : .84f, new Vector3(0.50f, 0.45f, 0.62f), [0.28f, 0.46f, 0.58f], LayerEng, ShapeEng,
                "P-SYS-AVIONICS-NAV");
            PlaceSystemRelative(entities, loa, eng, "sys-avionics-comm", "avionics", "communications",
                0.77f, 0.82f, Session.CalypsoInputs.UsesArr002 ? .9f : .84f, new Vector3(0.50f, 0.45f, 0.62f), [0.28f, 0.46f, 0.58f], LayerEng, ShapeEng,
                "P-SYS-AVIONICS-COMM");
            PlaceSystemRelative(entities, loa, eng, "sys-thermal-manifold", "thermal", "primary-manifold",
                0.50f, 0.24f, 0.50f, new Vector3(0.72f, 0.28f, 1.45f), [0.50f, 0.28f, 0.24f], LayerEng, ShapeEng,
                "P-SYS-THERMAL-MANIFOLD");
        }

        var utility = FindSpace(spaces, "UTILITY_M1", -1);
        if (utility is not null)
        {
            PlaceSystemRelative(entities, loa, utility, "sys-utility-power-port", "power", "distribution-port",
                0.22f, 0.56f, 0.24f, new Vector3(0.38f, 0.50f, 1.15f), [0.28f, 0.36f, 0.48f], LayerUtil, ShapeUtil,
                "P-SYS-UTILITY-POWER-P");
            PlaceSystemRelative(entities, loa, utility, "sys-utility-power-stbd", "power", "distribution-stbd",
                0.78f, 0.56f, 0.24f, new Vector3(0.38f, 0.50f, 1.15f), [0.28f, 0.36f, 0.48f], LayerUtil, ShapeUtil,
                "P-SYS-UTILITY-POWER-S");
            PlaceSystemRelative(entities, loa, utility, "sys-thermal-loop-port", "thermal", "loop-port",
                0.25f, 0.20f, 0.72f, new Vector3(0.48f, 0.34f, 1.10f), [0.26f, 0.42f, 0.48f], LayerUtil, ShapeUtil,
                "P-SYS-THERMAL-LOOP-P");
            PlaceSystemRelative(entities, loa, utility, "sys-thermal-loop-stbd", "thermal", "loop-stbd",
                0.75f, 0.20f, 0.72f, new Vector3(0.48f, 0.34f, 1.10f), [0.26f, 0.42f, 0.48f], LayerUtil, ShapeUtil,
                "P-SYS-THERMAL-LOOP-S");
            PlaceSystemRelative(entities, loa, utility, "sys-fire-isolation-port", "safety", "fire-isolation-port",
                0.22f, 0.82f, 0.72f, new Vector3(0.40f, 0.35f, 0.80f), [0.58f, 0.24f, 0.20f], LayerUtil, ShapeUtil,
                "P-SYS-FIRE-ISOLATION-P");
            PlaceSystemRelative(entities, loa, utility, "sys-fire-isolation-stbd", "safety", "fire-isolation-stbd",
                0.78f, 0.82f, 0.72f, new Vector3(0.40f, 0.35f, 0.80f), [0.58f, 0.24f, 0.20f], LayerUtil, ShapeUtil,
                "P-SYS-FIRE-ISOLATION-S");
        }

        var store = FindSpace(spaces, "STORE_P1", 1);
        if (store is not null)
        {
            PlaceSystemRelative(entities, loa, store, "sys-workshop", "maintenance", "workshop",
                0.25f, 0.28f, 0.28f, new Vector3(0.82f, 0.62f, 1.20f), [0.38f, 0.40f, 0.44f], LayerUtil, ShapeUtil,
                "P-SYS-WORKSHOP");
            PlaceSystemRelative(entities, loa, store, "sys-spares", "maintenance", "spares",
                0.72f, 0.50f, 0.55f, new Vector3(0.78f, 1.0f, 0.82f), [0.48f, 0.40f, 0.28f], LayerUtil, ShapeUtil,
                "P-SYS-SPARES");
        }

        var bridge = FindSpace(spaces, "BRIDGE", 0);
        if (bridge is not null)
        {
            PlaceSystemRelative(entities, loa, bridge, "sys-bridge-avionics", "avionics", "bridge-interface",
                0.50f, 0.28f, 0.45f, new Vector3(0.72f, 0.34f, 0.72f), [0.24f, 0.42f, 0.52f], LayerBridge, ShapeBridge,
                "P-SYS-BRIDGE-AVIONICS");
        }

        var airlockPort = FindSpace(spaces, "AIRLOCK_A_port", 0);
        var airlockStbd = FindSpace(spaces, "AIRLOCK_A_stbd", 0);
        if (airlockPort is not null)
            PlaceSystemRelative(entities, loa, airlockPort, "sys-eva-locker-port", "maintenance", "eva-locker-port",
                0.16f, 0.50f, 0.24f, new Vector3(0.18f, 0.62f, 0.28f), [0.54f, 0.46f, 0.28f], LayerUtil, ShapeUtil,
                "P-SYS-EVA-LOCKER-P");
        if (airlockStbd is not null)
            PlaceSystemRelative(entities, loa, airlockStbd, "sys-eva-locker-stbd", "maintenance", "eva-locker-stbd",
                0.84f, 0.50f, 0.24f, new Vector3(0.18f, 0.62f, 0.28f), [0.54f, 0.46f, 0.28f], LayerUtil, ShapeUtil,
                "P-SYS-EVA-LOCKER-S");

        // Keep the placement tied to the lock records even if a future system grows a new
        // propulsion field; fail early when a required subsystem has no geometry source.
        _ = propulsion;
    }

    private static CadEntity? FindSpace(IReadOnlyDictionary<string, CadEntity> spaces, string id, int deck)
    {
        if (spaces.TryGetValue(SpaceKey(id, deck), out var exact))
            return exact;
        return spaces.Values.FirstOrDefault(s => string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase));
    }

    private static void PlaceSystemRelative(
        List<CadEntity> entities,
        float loa,
        CadEntity space,
        string name,
        string system,
        string subsystem,
        float yFraction,
        float upFraction,
        float zFraction,
        Vector3 half,
        float[] color,
        Guid layer,
        Guid shape,
        string fabPartId)
    {
        if (!TrySpaceAabb(space, loa, out var minY, out var maxY, out var floor, out var ceil, out var minStem, out var maxStem))
            return;
        var y = minY + (maxY - minY) * Math.Clamp(yFraction, 0f, 1f);
        var up = floor + (ceil - floor) * Math.Clamp(upFraction, 0f, 1f);
        var zStem = minStem + (maxStem - minStem) * Math.Clamp(zFraction, 0f, 1f);
        var first = entities.Count;
        PlaceInSpace(entities, loa, space, name, y, up, zStem, half.X, half.Y, half.Z, color, "system");
        if (entities.Count <= first)
            return;
        var entity = entities[first];
        entity.LayerId = layer;
        entity.ShapeId = shape;
        StampSystem(entity, system, subsystem, exterior: false, "internal pressure-zone installation", fabPartId);
    }

    private static CadEntity MakeSolid(
        string name,
        Guid layer,
        Guid shape,
        Vector3 center,
        Vector3 half,
        float[] color,
        string role,
        string? fabPartId = null,
        StructuralSolidMeta? structural = null)
    {
        var props = new Dictionary<string, JsonElement>
        {
            ["interiorOnly"] = JsonSerializer.SerializeToElement(true),
            ["exterior"] = JsonSerializer.SerializeToElement(false),
            ["role"] = JsonSerializer.SerializeToElement(role),
        };
        if (!string.IsNullOrEmpty(fabPartId))
            props[ShipPropertyKeys.FabPartId] = JsonSerializer.SerializeToElement(fabPartId);
        if (structural is { } meta)
        {
            props["structuralRole"] = JsonSerializer.SerializeToElement(meta.Role);
            props["assembly"] = JsonSerializer.SerializeToElement(meta.Assembly);
            if (meta.StationZ is { } sz)
                props["stationZ"] = JsonSerializer.SerializeToElement(sz);
            if (meta.DeckUp is { } du)
                props["deckUp"] = JsonSerializer.SerializeToElement(du);
            if (meta.Joins is { Count: > 0 } joins)
                props["joins"] = JsonSerializer.SerializeToElement(joins);
        }

        var entity = new CadEntity
        {
            Kind = "box",
            Name = name,
            LayerId = layer,
            ShapeId = shape,
            Color = color,
            Points =
            [
                [center.X, center.Y, center.Z],
                [half.X, half.Y, half.Z],
            ],
            Height = half.Y * 2f,
            Thickness = half.X * 2f,
            Properties = props,
        };

        // Only stamp classified structure — empty Role means non-primary / unclassified emit.
        if (structural is { Role.Length: > 0 } stamped)
        {
            Publication.CadDocumentAdapter.StampAndRegister(
                entity,
                name,
                stamped.Role,
                stamped.Assembly,
                stamped.StationZ,
                stamped.DeckUp,
                fabPartId);
        }

        return entity;
    }

    /// <summary>Emit lock-defined functional exterior hardware outside the manufacturer OML.</summary>
    private static void AddExteriorFromLock(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa,
        float beam,
        float oah)
    {
        _ = beam;
        _ = oah;
        var systems = lockDoc.Systems
                      ?? throw new InvalidOperationException("Lock missing functional systems");
        var propulsion = systems.Propulsion
                         ?? throw new InvalidOperationException("Lock missing propulsion systems");
        var main = propulsion.Main
                   ?? throw new InvalidOperationException("Lock missing main propulsion definition");
        var mounts = lockDoc.Exterior?.Nacelles
                     ?? throw new InvalidOperationException("Lock missing main-engine mount references");
        if (mounts.Count < main.Count)
            throw new InvalidOperationException($"Lock has {mounts.Count} engine mounts but requires {main.Count}");

        for (var i = 0; i < main.Count; i++)
        {
            var mount = mounts[i];
            var side = mount.Id?.Contains("port", StringComparison.OrdinalIgnoreCase) == true ? "port" : "stbd";
            var entity = MakeSystemBox(
                $"sys-main-engine-{side}",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)mount.Y, (float)mount.Up, (float)mount.ZFromStem, loa),
                new Vector3((float)mount.Radius, (float)mount.Radius, (float)mount.Length * 0.5f),
                [0.22f, 0.27f, 0.32f],
                "propulsion",
                "main-engine",
                exterior: true,
                "external thrust module",
                $"P-SYS-MAIN-ENGINE-{side.ToUpperInvariant()}");
            entity.Properties!["thrustKN"] = JsonSerializer.SerializeToElement(main.ThrustEachKN);
            entity.Properties["thrustAxisCad"] = JsonSerializer.SerializeToElement(main.ThrustAxis ?? [0d, 0d, -1d]);
            entity.Properties["mountReference"] = JsonSerializer.SerializeToElement(main.MountReference ?? "exterior.nacelles");
            entity.Properties["loadPath"] = JsonSerializer.SerializeToElement("engine mount → thrust spine → hull frames");
            entities.Add(entity);
        }

        var servicePort = propulsion.ServicePort;
        if (servicePort is not null)
        {
            var entity = MakeSystemBox(
                $"sys-{servicePort.Id ?? "propellant-service-port"}",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)servicePort.Y, (float)servicePort.Up, (float)servicePort.ZFromStem, loa),
                new Vector3((float)servicePort.HalfY, (float)servicePort.HalfUp, (float)servicePort.HalfZ),
                [0.50f, 0.34f, 0.24f],
                "propulsion",
                "propellant-service",
                exterior: true,
                "external propellant transfer boundary",
                "P-SYS-PROPELLANT-SERVICE");
            entity.Properties!["feedsCompartment"] = JsonSerializer.SerializeToElement(servicePort.FeedsCompartment ?? "FUEL");
            entity.Properties["remoteIsolation"] = JsonSerializer.SerializeToElement(true);
            entity.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement("PROP-SERVICE-PORT");
            entity.Properties["loadPath"] = JsonSerializer.SerializeToElement("service port → propellant trunk → tank isolation valves");
            entities.Add(entity);
        }

        foreach (var mount in propulsion.Rcs?.Mounts ?? [])
        {
            var id = mount.Id ?? "rcs";
            var entity = MakeSystemBox(
                $"sys-rcs-{id}",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)mount.Y, (float)mount.Up, (float)mount.ZFromStem, loa),
                new Vector3((float)mount.HalfY, (float)mount.HalfUp, (float)mount.HalfZ),
                [0.28f, 0.35f, 0.40f],
                "propulsion",
                "rcs-cluster",
                exterior: true,
                "external attitude-control module",
                $"P-SYS-RCS-{SanitizePartId(id)}");
            entity.Properties!["thrustKN"] = JsonSerializer.SerializeToElement(propulsion.Rcs?.ThrustEachKN ?? 0d);
            entity.Properties["clusterSide"] = JsonSerializer.SerializeToElement(mount.Side ?? "unknown");
            entity.Properties["loadPath"] = JsonSerializer.SerializeToElement("RCS hardpoint → hull skin/frame ring");
            entities.Add(entity);
        }

        foreach (var panel in systems.Thermal?.PanelMounts ?? [])
        {
            var id = panel.Id ?? "radiator";
            var entity = MakeSystemBox(
                $"sys-{id}",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)panel.Y, (float)panel.Up, (float)panel.ZFromStem, loa),
                new Vector3((float)panel.HalfY, (float)panel.HalfUp, (float)panel.HalfZ),
                [0.22f, 0.44f, 0.50f],
                "thermal",
                "radiator-panel",
                exterior: true,
                "external thermal panel",
                $"P-SYS-{SanitizePartId(id)}");
            entity.Properties!["rejectKW"] = JsonSerializer.SerializeToElement(systems.Thermal?.RejectKW ?? 0d);
            entity.Properties["loop"] = JsonSerializer.SerializeToElement(systems.Thermal?.Loop ?? "thermal loop");
            entity.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(id.ToUpperInvariant());
            entity.Properties["loadPath"] = JsonSerializer.SerializeToElement("radiator hinge → utility trunk → thermal loop");
            entities.Add(entity);
        }

        var collar = systems.Docking?.Collar;
        if (CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            foreach (var door in lockDoc.Hatches!.Where(h => h.Id is "D3-P" or "D3-S"))
            {
                var sign = Math.Sign(door.Y);
                var halfHeight = (float)door.ClearH / 2;
                var halfWidth = (float)door.ClearW / 2;
                foreach (var side in new[] { -1, 1 })
                foreach (var vertical in new[] { true, false })
                {
                    var rim = vertical ? new Vector3(.05f, halfHeight, .05f) : new Vector3(.05f, .05f, halfWidth + .1f);
                    var up = (float)door.Up + (vertical ? 0 : side * (halfHeight + .05f));
                    var station = (float)door.Z + (vertical ? side * (halfWidth + .05f) : 0);
                    var id = $"{door.Id}-{(vertical ? "jamb" : "rim")}-{side}";
                    var seal = MakeSystemBox($"sys-dock-{id}", LayerStruct, ShapeHullExt,
                        LockToWorld((float)door.Y + sign * .05f, up, station, loa), rim, [.46f,.5f,.56f],
                        "docking", "side-pressure-collar", true, "D3 tunnel seal", "P-SYS-DOCK-" + id);
                    seal.Properties!["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(door.Id);
                    entities.Add(seal);
                }
            }
        }
        else if (collar is not null)
        {
            var entity = MakeSystemBox(
                "sys-docking-collar-forward",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)collar.Y, (float)collar.Up, (float)collar.ZFromStem, loa),
                new Vector3((float)collar.HalfY, (float)collar.HalfUp, (float)collar.HalfZ),
                [0.46f, 0.50f, 0.56f],
                "docking",
                "forward-pressure-collar",
                exterior: true,
                "external pressure interface",
                "P-SYS-DOCKING-COLLAR-FWD");
            entity.Properties!["clearDiameterM"] = JsonSerializer.SerializeToElement(systems.Docking?.CollarClearDiameter ?? 0d);
            entity.Properties["portCount"] = JsonSerializer.SerializeToElement(systems.Docking?.ForwardPorts ?? 0);
            entity.Properties["pressureClass"] = JsonSerializer.SerializeToElement("vacuum-pressure-sealed");
            entity.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement("DOCK-FWD");
            entity.Properties["loadPath"] = JsonSerializer.SerializeToElement("docking collar → bow ring → longitudinal thrust structure");
            entities.Add(entity);
        }

        foreach (var mast in systems.Communications?.Masts ?? [])
        {
            var id = mast.Id ?? "comm-mast";
            entities.Add(MakeSystemBox(
                $"sys-{id}",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)mast.Y, (float)mast.Up, (float)mast.ZFromStem, loa),
                new Vector3((float)mast.HalfY, (float)mast.HalfUp, (float)mast.HalfZ),
                [0.48f, 0.58f, 0.66f],
                "communications",
                "antenna-mast",
                exterior: true,
                "external communications mast",
                $"P-SYS-{SanitizePartId(id)}"));
        }

        var sensor = systems.Navigation?.Sensor;
        if (sensor is not null)
        {
            entities.Add(MakeSystemBox(
                $"sys-{sensor.Id ?? "nav-bow-sensor"}",
                LayerStruct,
                ShapeHullExt,
                LockToWorld((float)sensor.Y, (float)sensor.Up, (float)sensor.ZFromStem, loa),
                new Vector3((float)sensor.HalfY, (float)sensor.HalfUp, (float)sensor.HalfZ),
                [0.54f, 0.62f, 0.70f],
                "navigation",
                "bow-sensor",
                exterior: true,
                "external navigation sensor",
                $"P-SYS-{SanitizePartId(sensor.Id ?? "NAV-BOW-SENSOR")}"));
        }

        AddExternalAccessClosures(entities, lockDoc, loa);
    }

    private static void AddExternalAccessClosures(
        List<CadEntity> entities,
        CalypsoLockDocument lockDoc,
        float loa)
    {
        foreach (var access in lockDoc.Exterior?.ExternalAccesses ?? [])
        {
            if (string.IsNullOrWhiteSpace(access.Id)
                || access.ClearW <= 0
                || access.ClearH <= 0)
                continue;

            var id = access.Id!;
            var clearW = (float)access.ClearW;
            var clearH = (float)access.ClearH;
            var center = LockToWorld((float)access.Y, (float)access.Up, (float)access.ZFromStem, loa);
            var normal = access.Normal ?? "aft";
            var deck = string.Equals(access.From, "HOLD", StringComparison.OrdinalIgnoreCase)
                || string.Equals(access.From, "FUEL", StringComparison.OrdinalIgnoreCase)
                ? -1
                : 0;
            var opening = new CadEntity
            {
                Kind = "opening",
                Name = $"EXT-{id}",
                OpeningType = "external-access",
                LayerId = LayerDoor,
                Level = deck,
                Height = clearH,
                Footprint = BuildHatchFootprint(center, clearW, clearH, normal),
                ConnectsSides = [access.From ?? "A", access.To ?? "SPACE"],
                Properties = new Dictionary<string, JsonElement>
                {
                    ["externalAccess"] = JsonSerializer.SerializeToElement(true),
                    ["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(id),
                    ["accessType"] = JsonSerializer.SerializeToElement(access.Type ?? "external-hatch"),
                    ["sourceId"] = JsonSerializer.SerializeToElement(access.SourceId ?? id),
                    ["normal"] = JsonSerializer.SerializeToElement(normal),
                    ["normalState"] = JsonSerializer.SerializeToElement(access.NormalState ?? "closed"),
                    ["pressureClass"] = JsonSerializer.SerializeToElement(access.PressureClass ?? "pressure-boundary"),
                    ["outsideComponent"] = JsonSerializer.SerializeToElement(true),
                },
            };
            ShipCad.TagVacuumAssistedHatch(opening, clearW, clearH, leafState: ShipLeafState.Closed);
            opening.Properties!["externalAccess"] = JsonSerializer.SerializeToElement(true);
            opening.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(id);
            opening.Properties["accessType"] = JsonSerializer.SerializeToElement(access.Type ?? "external-hatch");
            opening.Properties["sourceId"] = JsonSerializer.SerializeToElement(access.SourceId ?? id);
            opening.Properties["normal"] = JsonSerializer.SerializeToElement(normal);
            opening.Properties["normalState"] = JsonSerializer.SerializeToElement(access.NormalState ?? "closed");
            opening.Properties["pressureClass"] = JsonSerializer.SerializeToElement(access.PressureClass ?? "pressure-boundary");
            opening.Properties["outsideComponent"] = JsonSerializer.SerializeToElement(true);

            // OpeningDerivation and downstream integrity checks need a live
            // reference, but an external closure is hosted by the OML rather
            // than by an interior partition wall.  A non-rendered reference
            // entity preserves that relationship without manufacturing a bar
            // across the clear opening.
            var host = new CadEntity
            {
                Kind = "reference",
                Name = $"ext-access-host-{id}",
                LayerId = LayerDoor,
                Level = deck,
                Properties = new Dictionary<string, JsonElement>
                {
                    ["externalAccessHost"] = JsonSerializer.SerializeToElement(true),
                    ["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(id),
                    ["hostRole"] = JsonSerializer.SerializeToElement("manufacturer-oml-access-interface"),
                },
            };
            entities.Add(host);
            opening.HostWallId = host.Id;
            entities.Add(opening);

            var normalVector = ExternalNormalVector(normal);
            var leafThickness = MathF.Max(0.06f, (float)access.LeafThickness);
            var leafCenter = center + normalVector * (leafThickness * 0.5f + 0.04f);
            var half = ExternalClosureHalfExtents(clearW, clearH, leafThickness, normal);
            var seated = Session.CalypsoInputs.UsesArr002 && id == "CARGO-AFT";
            var hold = LoadLock().Hold!;
            if (seated)
            {
                var w = hold.SeatWidth;
                if (w <= 0 || hold.UnseatTravel <= 0)
                    throw new InvalidDataException("Missing hatch seat or unseating travel");
                half += new Vector3(w,w,0);
                // Fixed closed-loop gasket on the transom. Side carriages translate
                // the bottom trunnions outboard before the leaf swings down.
                void Hardware(string key, Vector3 delta, Vector3 size)
                {
                    var part = MakeSolid("aft-" + key, LayerDoor, ShapeHullExt, center + delta, size,
                        [0.54f,0.48f,0.3f], "closure", "P-AFT-" + SanitizePartId(key));
                    part.Level = deck;
                    part.Properties!["exterior"] = JsonSerializer.SerializeToElement(true);
                    part.Properties["interiorOnly"] = JsonSerializer.SerializeToElement(false);
                    part.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(id);
                    entities.Add(part);
                }
                foreach (var sign in new[] {-1,1})
                {
                    Hardware("seat-horizontal-"+sign, new(0,sign*(half.Y-w/2),-.02f), new(half.X,w/2,.02f));
                    Hardware("seat-vertical-"+sign, new(sign*(half.X-w/2),0,-.02f), new(w/2,half.Y-w,.02f));
                    var x = sign*(half.X+.06f);
                    Hardware("hinge-slide-"+sign, new(x,-half.Y+(Session.CalypsoInputs.Crown ? hold.GuideLift/2 : 0),-.04f-hold.UnseatTravel/2),
                        new(.06f,.06f+(Session.CalypsoInputs.Crown ? hold.GuideLift/2 : 0),.04f+hold.UnseatTravel/2));
                    if (Session.CalypsoInputs.Crown)
                    {
                        // Outer structural retaining lips oppose cabin pressure. The
                        // inboard gasket carrier takes the reverse seat. All four
                        // lips withdraw clear of the leaf before outward rotation.
                        var face=-(.04f+leafThickness);
                        Hardware($"bearing-header-{sign}",new(0,sign*(half.Y-w/2),face-.02f),new(half.X,w/2,.02f));
                        Hardware($"bearing-jamb-{sign}",new(sign*(half.X-w/2),0,face-.02f),new(w/2,half.Y-w,.02f));
                        Hardware($"manual-drive-{sign}",new(sign*(half.X+.29f),-half.Y+.6f,-.14f),new(.09f,.14f,.08f));
                        Hardware($"distal-support-{sign}",new(sign*(half.X-.6f),half.Y-hold.SupportInset,-.31f),new(.12f,.27f,.06f));
                        Hardware($"rigging-eye-{sign}",new(sign*(half.X-.25f),half.Y-.25f,-.29f),new(.065f,.065f,.05f));
                        for(int k=0;k<hold.CatchPairs;k++)
                            Hardware($"side-catch-{sign}-{k}",new(x,(k+.5f)*2*half.Y/hold.CatchPairs-half.Y,face/2-.02f),new(.06f,.10f,.02f-face/2));
                    }
                    else for (var n=0;n<4;n++)
                        Hardware($"draw-dog-{sign}-{n}", new(x,(n-1.5f)*half.Y/2,-.09f), new(.06f,.10f,.09f));
                }
            }
            var leaf = MakeSolid(
                $"ext-access-leaf-{id}",
                LayerDoor,
                ShapeHullExt,
                leafCenter,
                half,
                [0.34f, 0.38f, 0.43f],
                "closure",
                $"P-EXT-CLOSURE-{SanitizePartId(id)}");
            StampSystem(
                leaf,
                "boundary",
                "external-closure",
                exterior: true,
                "external pressure closure",
                $"P-EXT-CLOSURE-{SanitizePartId(id)}");
            leaf.Level = deck;
            leaf.Properties!["exterior"] = JsonSerializer.SerializeToElement(true);
            leaf.Properties["interiorOnly"] = JsonSerializer.SerializeToElement(false);
            leaf.Properties["externalComponent"] = JsonSerializer.SerializeToElement(true);
            leaf.Properties["includedInInterior"] = JsonSerializer.SerializeToElement(false);
            leaf.Properties["externalClosure"] = JsonSerializer.SerializeToElement(true);
            leaf.Properties["boundaryInterfaceId"] = JsonSerializer.SerializeToElement(id);
            leaf.Properties["leafState"] = JsonSerializer.SerializeToElement("closed");
            leaf.Properties["accessType"] = JsonSerializer.SerializeToElement(access.Type ?? "external-hatch");
            if (seated)
            {
                opening.Properties["hingeBias"] = JsonSerializer.SerializeToElement("OpensOutboard");
                leaf.Properties["hingeAxis"] = JsonSerializer.SerializeToElement("bottom-transverse");
                leaf.Properties["unseatTravelM"] = JsonSerializer.SerializeToElement(hold.UnseatTravel);
                if(Session.CalypsoInputs.Crown)
                {
                    leaf.Properties["rollerDeck"]=JsonSerializer.SerializeToElement("flush inboard, horizontal transfer only with supported receiver");
                    leaf.Properties["guidedRiseM"]=JsonSerializer.SerializeToElement(hold.GuideLift);
                    leaf.Properties["fallback"]=JsonSerializer.SerializeToElement("mechanically retained twin hand drives and dedicated tackle eyes");
                }
                leaf.Properties["releaseInhibit"] = JsonSerializer.SerializeToElement("mechanical differential lock on draw dogs, including hand drive");
                leaf.Properties["pressureSeating"] = JsonSerializer.SerializeToElement(Session.CalypsoInputs.Crown ?
                    "guided lift, retractable side catches, four-sided seat, monitored replaceable seals" : "axial-draw-dogs-continuous-gasket");
                leaf.Properties["travelDegrees"] = JsonSerializer.SerializeToElement(90);
            }
            entities.Add(leaf);
        }
    }

    private static Vector3 ExternalNormalVector(string normal)
    {
        if (normal.Contains("fore", StringComparison.OrdinalIgnoreCase)
            || normal.Contains("+z", StringComparison.OrdinalIgnoreCase))
            return Vector3.UnitZ;
        if (normal.Contains("aft", StringComparison.OrdinalIgnoreCase)
            || normal.Contains("-z", StringComparison.OrdinalIgnoreCase))
            return -Vector3.UnitZ;
        if (normal.Contains("port", StringComparison.OrdinalIgnoreCase)
            || normal.Contains("-y", StringComparison.OrdinalIgnoreCase))
            return -Vector3.UnitX;
        return Vector3.UnitX;
    }

    private static Vector3 ExternalClosureHalfExtents(
        float clearW,
        float clearH,
        float leafThickness,
        string normal)
    {
        var halfW = clearW * 0.5f;
        var halfH = clearH * 0.5f;
        var halfT = leafThickness * 0.5f;
        return normal.Contains("fore", StringComparison.OrdinalIgnoreCase)
               || normal.Contains("aft", StringComparison.OrdinalIgnoreCase)
               || normal.Contains("z", StringComparison.OrdinalIgnoreCase)
            ? new Vector3(halfW, halfH, halfT)
            : new Vector3(halfT, halfH, halfW);
    }

    private static CadEntity MakeSystemBox(
        string name,
        Guid layer,
        Guid shape,
        Vector3 center,
        Vector3 half,
        float[] color,
        string system,
        string subsystem,
        bool exterior,
        string boundary,
        string fabPartId)
    {
        var entity = MakeSolid(name, layer, shape, center, half, color, "system", fabPartId);
        StampSystem(entity, system, subsystem, exterior, boundary, fabPartId);
        return entity;
    }

    private static void StampSystem(
        CadEntity entity,
        string system,
        string subsystem,
        bool exterior,
        string boundary,
        string? fabPartId)
    {
        entity.Properties ??= new Dictionary<string, JsonElement>();
        entity.Properties["role"] = JsonSerializer.SerializeToElement("system");
        entity.Properties["system"] = JsonSerializer.SerializeToElement(system);
        entity.Properties["subsystem"] = JsonSerializer.SerializeToElement(subsystem);
        entity.Properties["functional"] = JsonSerializer.SerializeToElement(true);
        entity.Properties["installationBoundary"] = JsonSerializer.SerializeToElement(boundary);
        entity.Properties["interiorOnly"] = JsonSerializer.SerializeToElement(!exterior);
        entity.Properties["exterior"] = JsonSerializer.SerializeToElement(exterior);
        if (exterior)
        {
            // Propulsion, thermal, docking, and communications packages are
            // external modules.  They are deliberately outside the pressure
            // volume and are not interior or pressure-vessel mass geometry.
            entity.Properties["externalComponent"] = JsonSerializer.SerializeToElement(true);
            entity.Properties["includedInInterior"] = JsonSerializer.SerializeToElement(false);
            entity.Properties["pressureBoundary"] = JsonSerializer.SerializeToElement("outside-oml");
        }
        if (!string.IsNullOrWhiteSpace(fabPartId))
            entity.Properties[ShipPropertyKeys.FabPartId] = JsonSerializer.SerializeToElement(fabPartId);
    }

    private static string SanitizePartId(string value) =>
        value.Replace('/', '-').Replace(' ', '-').Replace('.', '-').ToUpperInvariant();

    /// <summary>C40 stacks in the lock-defined hold layout (not a second hull).</summary>
    private static void AddInteriorCargoDetails(List<CadEntity> entities, CalypsoLockDocument lockDoc, float loa)
    {
        var hold = lockDoc.Hold
                   ?? throw new InvalidOperationException("Lock missing hold access definition");
        var c40 = lockDoc.Exterior?.C40
                  ?? throw new InvalidOperationException("Lock missing exterior.c40 cargo layout");
        var c40L = RequirePositive(c40.L, "exterior.c40.L");
        var c40W = RequirePositive(c40.W, "exterior.c40.W");
        var c40H = RequirePositive(c40.H, "exterior.c40.H");
        var cell = RequirePositive(c40.Cell, "exterior.c40.cell");
        var cols = c40.Cols > 0 ? c40.Cols : throw new InvalidOperationException("Lock exterior.c40.cols must be positive");
        var tiers = c40.Tiers > 0 ? c40.Tiers : throw new InvalidOperationException("Lock exterior.c40.tiers must be positive");
        var floor = DeckStructureElevations(lockDoc)[0];
        var gridW = cols * c40W + (cols - 1) * cell;
        var c40Fore = c40?.Fore is > 0
            ? (float)c40.Fore
            : hold.C40Fore is > 0
                ? (float)hold.C40Fore
                : throw new InvalidOperationException("Lock missing C40 fore station");
        var zMid = LockToWorld(0, 0, c40Fore + c40L * 0.5f, loa).Z;
        var sled = CalypsoCad.Session.CalypsoInputs.UsesArr002 ? RequirePositive(hold.SledHeight, "hold.SLED_H") : 0f;
        var left = -gridW * 0.5f;
        for (var col = 0; col < cols; col++)
        {
            var x = left + col * (c40W + cell) + c40W * 0.5f;
            if (sled > 0)
            {
                entities.Add(new CadEntity
                {
                    Kind = "box", Name = $"transfer-sled-{col}", Level = -1,
                    LayerId = LayerCargo, ShapeId = ShapeCargo,
                    Color = [0.3f, 0.36f, 0.42f],
                    Points = [[x, floor + sled / 2, zMid], [c40W / 2, sled / 2, c40L / 2]],
                    Height = sled, Thickness = c40W,
                    Properties = new() { ["interiorOnly"] = JsonSerializer.SerializeToElement(true) }
                });
            }
            for (var tier = 0; tier < tiers; tier++)
            {
                // Stack above the sled when fitted.
                var y = floor + sled + c40H * (tier + 0.5f);
                entities.Add(new CadEntity
                {
                    Kind = "box",
                    Name = $"C40-c{col}-t{tier}",
                    LayerId = LayerCargo,
                    ShapeId = ShapeCargo,
                    Color = [0.66f, 0.50f, 0.24f],
                    Points =
                    [
                        [x, y, zMid],
                        [c40W * 0.5f, c40H * 0.5f, c40L * 0.5f],
                    ],
                    Height = c40H,
                    Thickness = c40W,
                    Properties = new Dictionary<string, JsonElement>
                    {
                        // Hold cargo — visible in cutaway/orbit Outfit layer + HOLD interior.
                        ["interiorOnly"] = JsonSerializer.SerializeToElement(true),
                        ["exterior"] = JsonSerializer.SerializeToElement(false),
                    },
                });
            }
        }

        // The hold mezzanine is a real partial-span arrangement on Deck 0 and
        // Deck +1.  It is attached to the forward hold boundary, stops short
        // of the aft C40 stack, and carries its own edge protection.  It is
        // deliberately not a full-height deck slab and never subdivides the
        // HOLD pressure volume.
        var holdComp = lockDoc.Compartments?.FirstOrDefault(c =>
            string.Equals(c.Id, "HOLD", StringComparison.OrdinalIgnoreCase));
        var catwalkFore = hold.CatwalkFore > 0
            ? (float)hold.CatwalkFore
            : 49.25f;
        var c40Gap = hold.GapCatwalkC40 > 0
            ? (float)hold.GapCatwalkC40
            : 0.5f;
        var catwalkAft = c40Fore - c40Gap;
        var catwalkAvailable = MathF.Max(0f, catwalkAft - catwalkFore);
        if (CalypsoCad.Session.CalypsoInputs.UsesArr002)
        {
            AddMezzanines(entities, lockDoc, loa, catwalkFore, catwalkAvailable);
            return;
        }
        var catwalkDepth = MathF.Min(
            catwalkAvailable,
            hold.CatwalkD > 0 ? (float)hold.CatwalkD * 0.5f : 3f);
        if (holdComp is not null && catwalkDepth > 0.75f)
        {
            var holdWidth = MathF.Abs((float)holdComp.Y1 - (float)holdComp.Y0);
            var halfWidth = MathF.Min(
                MathF.Max(2f, holdWidth * 0.5f - 0.8f),
                gridW * 0.5f + 1f);
            var zMidCat = (catwalkFore + catwalkAft) * 0.5f;
            var deckElevations = DeckStructureElevations(lockDoc);
            foreach (var (deck, floorY) in new[]
                     {
                         (0, deckElevations[1]),
                         (1, deckElevations[2]),
                     })
            {
                var deckNumber = deck;
                var platformThickness = 0.12f;
                var center = LockToWorld(0f, floorY + platformThickness * 0.5f, zMidCat, loa);
                var platform = MakeSolid(
                    $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}",
                    LayerCargo,
                    ShapeCargo,
                    center,
                    new Vector3(halfWidth, platformThickness * 0.5f, catwalkDepth * 0.5f),
                    [0.42f, 0.46f, 0.50f],
                    "cargo-catwalk",
                    $"P-CARGO-CATWALK-D{(deckNumber == 0 ? "0" : "P1")}");
                platform.Level = deckNumber;
                platform.Properties!["cargoCatwalk"] = JsonSerializer.SerializeToElement(true);
                platform.Properties["catwalkLevel"] = JsonSerializer.SerializeToElement(deckNumber);
                platform.Properties["catwalkAttachment"] = JsonSerializer.SerializeToElement("HOLD-FORE-BULKHEAD");
                platform.Properties["catwalkDepthM"] = JsonSerializer.SerializeToElement(catwalkDepth);
                platform.Properties["c40ClearanceM"] = JsonSerializer.SerializeToElement(c40Gap);
                entities.Add(platform);

                var railHeight = 1.05f;
                var railY = floorY + platformThickness + railHeight * 0.5f;
                var sideHalfZ = catwalkDepth * 0.5f;
                var railColor = new[] { 0.56f, 0.60f, 0.64f };

                // Leave a real landing opening at each side of the aft end.
                // The ladder stringers occupy the opening; the remaining rail
                // segments retain fall protection without putting a bar across
                // the access route.
                const float ladderWidth = 0.55f;
                const float ladderCenterInset = 0.475f;
                const float ladderOpeningHalf = 0.38f;
                var ladderPortX = -halfWidth + ladderCenterInset;
                var ladderStbdX = halfWidth - ladderCenterInset;
                var railSegments = new[]
                {
                    (X0: -halfWidth, X1: ladderPortX - ladderOpeningHalf, Suffix: "port"),
                    (X0: ladderPortX + ladderOpeningHalf, X1: ladderStbdX - ladderOpeningHalf, Suffix: "mid"),
                    (X0: ladderStbdX + ladderOpeningHalf, X1: halfWidth, Suffix: "stbd"),
                };
                foreach (var segment in railSegments)
                {
                    if (segment.X1 - segment.X0 <= 0.12f)
                        continue;
                    AddCargoCatwalkBox(
                        entities,
                        $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}-rail-aft-{segment.Suffix}",
                        deckNumber,
                        LockToWorld((segment.X0 + segment.X1) * 0.5f, railY, catwalkAft, loa),
                        new Vector3((segment.X1 - segment.X0) * 0.5f, 0.035f, 0.035f),
                        railColor,
                        "aft edge guardrail");
                }
                AddCargoCatwalkBox(
                    entities,
                    $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}-rail-port",
                    deckNumber,
                    LockToWorld(-halfWidth, railY, zMidCat, loa),
                    new Vector3(0.035f, 0.035f, sideHalfZ),
                    railColor,
                    "port edge guardrail");
                AddCargoCatwalkBox(
                    entities,
                    $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}-rail-stbd",
                    deckNumber,
                    LockToWorld(halfWidth, railY, zMidCat, loa),
                    new Vector3(0.035f, 0.035f, sideHalfZ),
                    railColor,
                    "starboard edge guardrail");

                var postIndex = 0;
                for (var x = -halfWidth; x <= halfWidth + 0.01f; x += 3f)
                {
                    AddCargoCatwalkBox(
                        entities,
                        $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}-post-aft-{postIndex++:00}",
                        deckNumber,
                        LockToWorld(x, railY - railHeight * 0.5f, catwalkAft, loa),
                        new Vector3(0.045f, railHeight * 0.5f, 0.045f),
                        railColor,
                        "aft guardrail post");
                }

                // Two compact maintenance ladders at the aft end of each
                // catwalk: one on port and one on starboard. Each flight
                // lands on the deck below; no ladder is placed through the
                // C40 stack or across the catwalk's clear walking span.
                var lowerY = deckElevations[deckNumber] + 0.08f;
                var upperY = floorY + platformThickness + 0.02f;
                var ladderZ = catwalkAft - 0.22f;
                AddCargoCatwalkLadder(
                    entities,
                    $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}-ladder-port",
                    deckNumber,
                    deckNumber - 1,
                    "port",
                    ladderPortX,
                    ladderZ,
                    lowerY,
                    upperY,
                    ladderWidth,
                    loa);
                AddCargoCatwalkLadder(
                    entities,
                    $"cargo-catwalk-d{(deckNumber == 0 ? "0" : "p1")}-ladder-stbd",
                    deckNumber,
                    deckNumber - 1,
                    "stbd",
                    ladderStbdX,
                    ladderZ,
                    lowerY,
                    upperY,
                    ladderWidth,
                    loa);
            }
        }
    }

    private static void AddCargoCatwalkBox(
        List<CadEntity> entities,
        string name,
        int deck,
        Vector3 center,
        Vector3 half,
        float[] color,
        string guardrailRole)
    {
        var rail = MakeSolid(
            name,
            LayerCargo,
            ShapeCargo,
            center,
            half,
            color,
            "cargo-catwalk-rail",
            $"P-CARGO-{SanitizePartId(name)}");
        rail.Level = deck;
        rail.Properties!["cargoCatwalk"] = JsonSerializer.SerializeToElement(true);
        rail.Properties["catwalkGuardrail"] = JsonSerializer.SerializeToElement(true);
        rail.Properties["guardrailRole"] = JsonSerializer.SerializeToElement(guardrailRole);
        entities.Add(rail);
    }

    private static void AddCargoCatwalkLadder(
        List<CadEntity> entities,
        string name,
        int fromDeck,
        int toDeck,
        string side,
        float centerX,
        float zFromStem,
        float lowerY,
        float upperY,
        float ladderWidth,
        float loa)
    {
        var height = upperY - lowerY;
        if (height <= 0.5f)
            return;

        var engineering = name.StartsWith("eng-", StringComparison.Ordinal);
        var ladderId = name;
        var sideSign = string.Equals(side, "port", StringComparison.OrdinalIgnoreCase) ? -1f : 1f;
        var stringerOffset = ladderWidth * 0.5f;
        var ladderColor = new[] { 0.58f, 0.62f, 0.66f };

        void AddMember(
            string memberName,
            Vector3 localCenter,
            Vector3 half,
            string component)
        {
            var member = MakeSolid(
                memberName,
                LayerCargo,
                ShapeCargo,
                LockToWorld(localCenter.X, localCenter.Y, localCenter.Z, loa),
                half,
                ladderColor,
                engineering ? "engineering-ladder" : "cargo-catwalk-ladder",
                $"P-CARGO-{SanitizePartId(memberName)}");
            member.Level = fromDeck;
            member.Properties![engineering ? "engineeringAccess" : "cargoCatwalk"] = JsonSerializer.SerializeToElement(true);
            member.Properties[engineering ? "engineeringLadder" : "catwalkLadder"] = JsonSerializer.SerializeToElement(true);
            member.Properties["ladderAssembly"] = JsonSerializer.SerializeToElement(true);
            member.Properties["ladderId"] = JsonSerializer.SerializeToElement(ladderId);
            member.Properties["ladderSide"] = JsonSerializer.SerializeToElement(side);
            member.Properties["ladderEnd"] = JsonSerializer.SerializeToElement(engineering ? "atrium" : CalypsoCad.Session.CalypsoInputs.UsesArr002 ? "fore" : "aft");
            member.Properties["ladderFromDeck"] = JsonSerializer.SerializeToElement(fromDeck);
            member.Properties["ladderToDeck"] = JsonSerializer.SerializeToElement(toDeck);
            member.Properties["ladderComponent"] = JsonSerializer.SerializeToElement(component);
            member.Properties["ladderClearWidthM"] = JsonSerializer.SerializeToElement(ladderWidth);
            entities.Add(member);
        }

        var yMid = (lowerY + upperY) * 0.5f;
        AddMember(
            $"{name}-stringer-outboard",
            new Vector3(centerX + sideSign * stringerOffset, yMid, zFromStem),
            new Vector3(0.035f, height * 0.5f, 0.035f),
            "stringer");
        AddMember(
            $"{name}-stringer-inboard",
            new Vector3(centerX - sideSign * stringerOffset, yMid, zFromStem),
            new Vector3(0.035f, height * 0.5f, 0.035f),
            "stringer");

        var rungSpacing = 0.30f;
        var rungCount = Math.Max(1, (int)MathF.Floor(height / rungSpacing));
        for (var i = 0; i <= rungCount; i++)
        {
            var y = lowerY + MathF.Min(height - 0.10f, 0.12f + i * rungSpacing);
            if (y >= upperY - 0.05f)
                break;
            AddMember(
                $"{name}-rung-{i:00}",
                new Vector3(centerX, y, zFromStem),
                new Vector3(ladderWidth * 0.5f, 0.035f, 0.04f),
                "rung");
        }
    }

    private sealed class CalypsoLockDocument
    {
        public string? Rev { get; set; }
        public LockEnvelope? Envelope { get; set; }
        public LockDecks? Decks { get; set; }
        public LockHold? Hold { get; set; }
        public ArrangementFitout? Arrangement { get; set; }
        public List<LockCompartment>? Compartments { get; set; }
        public List<LockAirlock>? Airlocks { get; set; }
        public List<LockHatch>? Hatches { get; set; }
        public LockStations? Stations { get; set; }
        public LockHullLoft? HullLoft { get; set; }
        public LockExterior? Exterior { get; set; }
        public LockFrames? Frames { get; set; }
        public LockStructureScantlings? Structure { get; set; }
        public LockDesignBasis? DesignBasis { get; set; }
        public LockSystems? Systems { get; set; }
        public LockBoundaryIntegrity? BoundaryIntegrity { get; set; }
        public LockOperations? Operations { get; set; }
        public LockBridgeFitout? BridgeFitout { get; set; }
        public LockLivingFitout? LivingFitout { get; set; }
        public List<LockOutfitItem>? Outfit { get; set; }
        public LockCirculation? Circulation { get; set; }
    }

    private sealed class LockDesignBasis
    {
        public string? Maturity { get; set; }
        public string? VehicleRole { get; set; }
        public string? OperatingEnvironment { get; set; }
        public int NominalCrew { get; set; }
        public int MaxPersons { get; set; }
        public int MissionDays { get; set; }
        public double CabinPressureKPa { get; set; }
        public double DesignDeltaPressureKPa { get; set; }
        public double DesignMaxAccelG { get; set; }
        public double ContinuousPowerKW { get; set; }
        public double PeakPowerKW { get; set; }
        public double HeatRejectionKW { get; set; }
        public double DryMassT { get; set; }
        public double PropellantMassT { get; set; }
        public double CargoMassT { get; set; }
        public double DesignLifeYears { get; set; }
        public List<LockDesignLoadCase>? LoadCases { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockDesignLoadCase
    {
        public string? Id { get; set; }
        public string? Description { get; set; }
        public double DeltaPressureKPa { get; set; }
        public double AxialAccelG { get; set; }
        public double ThermalRejectKW { get; set; }
    }

    private sealed class LockSystems
    {
        public LockPropulsion? Propulsion { get; set; }
        public LockPower? Power { get; set; }
        public LockThermal? Thermal { get; set; }
        public LockLifeSupport? LifeSupport { get; set; }
        public LockAvionics? Avionics { get; set; }
        public LockDocking? Docking { get; set; }
        public LockCommunications? Communications { get; set; }
        public LockNavigation? Navigation { get; set; }
        public LockMaintenance? Maintenance { get; set; }
        public LockSafety? Safety { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockBoundaryIntegrity
    {
        public List<LockBoundaryClosure>? RatedClosures { get; set; }
        public List<LockBoundaryPenetration>? Penetrations { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockBoundaryClosure
    {
        public string? Id { get; set; }
        public string? Type { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
        public double ClearDiameterM { get; set; }
        public string? PressureClass { get; set; }
        public string? NormalState { get; set; }
        public string? Isolation { get; set; }
    }

    private sealed class LockBoundaryPenetration
    {
        public string? Id { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
        public string? System { get; set; }
        public string? Subsystem { get; set; }
        public string? BoundaryClass { get; set; }
        public string? Isolation { get; set; }
    }

    private sealed class LockPropulsion
    {
        public LockMainPropulsion? Main { get; set; }
        public LockRcs? Rcs { get; set; }
        public LockPropellant? Propellant { get; set; }
        public LockSystemMount? ServicePort { get; set; }
    }

    private sealed class LockOperations
    {
        public List<string>? FlightModes { get; set; }
        public List<LockMissionProfile>? MissionProfiles { get; set; }
        public int TurnaroundDays { get; set; }
        public LockCargoHandling? CargoHandling { get; set; }
        public LockPropellantHandling? PropellantHandling { get; set; }
        public LockMaintenanceOperations? Maintenance { get; set; }
        public List<string>? AbortModes { get; set; }
        public string? WatchStanding { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockMissionProfile
    {
        public string? Id { get; set; }
        public int MaxDays { get; set; }
        public int Crew { get; set; }
        public double CargoMassT { get; set; }
        public double PropellantMassT { get; set; }
    }

    private sealed class LockCargoHandling
    {
        public string? HoldArrangement { get; set; }
        public string? TransferBoundary { get; set; }
    }

    private sealed class LockPropellantHandling
    {
        public string? TransferBoundary { get; set; }
        public string? CrewAccess { get; set; }
        public string? DrainPurge { get; set; }
    }

    private sealed class LockMaintenanceOperations
    {
        public int PlannedIntervalDays { get; set; }
        public string? TurnaroundWork { get; set; }
    }

    private sealed class LockMainPropulsion
    {
        public string? Type { get; set; }
        public int Count { get; set; }
        public double ThrustEachKN { get; set; }
        public string? MountReference { get; set; }
        public List<double>? ThrustAxis { get; set; }
        public double Radius { get; set; }
        public double Length { get; set; }
    }

    private sealed class LockRcs
    {
        public string? Type { get; set; }
        public int ClusterCount { get; set; }
        public double ThrustEachKN { get; set; }
        public List<LockSystemMount>? Mounts { get; set; }
    }

    private sealed class LockPropellant
    {
        public string? Fuel { get; set; }
        public string? Oxidizer { get; set; }
        public double FuelMassT { get; set; }
        public double OxidizerMassT { get; set; }
        public double ServicePressureKPa { get; set; }
        public int TankCount { get; set; }
    }

    private sealed class LockPower
    {
        public string? Primary { get; set; }
        public int ReactorCount { get; set; }
        public double ContinuousKW { get; set; }
        public double PeakKW { get; set; }
        public double BusVoltageV { get; set; }
        public double BatteryReserveHours { get; set; }
        public int BatteryCount { get; set; }
        public string? Distribution { get; set; }
    }

    private sealed class LockThermal
    {
        public string? Loop { get; set; }
        public int RadiatorPanels { get; set; }
        public double RejectKW { get; set; }
        public List<LockSystemMount>? PanelMounts { get; set; }
    }

    private sealed class LockLifeSupport
    {
        public int Crew { get; set; }
        public int MaxPersons { get; set; }
        public int Days { get; set; }
        public string? AtmosphereClass { get; set; }
        public double PressureKPa { get; set; }
        public double OxygenFraction { get; set; }
        public double Co2LimitKPa { get; set; }
        public double WaterRecoveryFraction { get; set; }
        public string? Redundancy { get; set; }
    }

    private sealed class LockAvionics
    {
        public int FlightComputers { get; set; }
        public int NavigationSensors { get; set; }
        public int CommPaths { get; set; }
        public int BridgeStations { get; set; }
        public string? SafeMode { get; set; }
    }

    private sealed class LockDocking
    {
        public int ForwardPorts { get; set; }
        public string[] SidePorts { get; set; } = [];
        public string? CargoTransfer { get; set; }
        public int EvaAirlocks { get; set; }
        public double CollarClearDiameter { get; set; }
        public LockSystemMount? Collar { get; set; }
    }

    private sealed class LockCommunications
    {
        public List<LockSystemMount>? Masts { get; set; }
    }

    private sealed class LockNavigation
    {
        public LockSystemMount? Sensor { get; set; }
    }

    private sealed class LockMaintenance
    {
        public string? WorkshopCompartment { get; set; }
        public string? SparesCompartment { get; set; }
        public List<string>? EvaLockerSpaces { get; set; }
        public string? Isolation { get; set; }
    }

    private sealed class LockSafety
    {
        public List<string>? PressureZones { get; set; }
        public List<string>? FireZones { get; set; }
        public string? EmergencyEgress { get; set; }
        public string? Relief { get; set; }
    }

    private sealed class LockSystemMount
    {
        public string? Id { get; set; }
        public string? Side { get; set; }
        public double Y { get; set; }
        public double Up { get; set; }
        public double ZFromStem { get; set; }
        public double HalfY { get; set; }
        public double HalfUp { get; set; }
        public double HalfZ { get; set; }
        public string? FeedsCompartment { get; set; }
    }

    private sealed class LockStructureScantlings
    {
        [JsonPropertyName("T_BH")]
        public double TBh { get; set; }

        [JsonPropertyName("T_SHELL")]
        public double TShell { get; set; }
    }

    private sealed class LockCirculation
    {
        [JsonPropertyName("CORR_W")]
        public double CorrW { get; set; }

        [JsonPropertyName("CORR_INNER")]
        public double CorrInner { get; set; }

        [JsonPropertyName("CORR_OUTER")]
        public double CorrOuter { get; set; }

        [JsonPropertyName("ACCESS_W")]
        public double AccessW { get; set; }

        public string? Note { get; set; }
        public LockShirtsleeves? Shirtsleeves { get; set; }
    }

    private sealed class LockShirtsleeves
    {
        public double PressureKPa { get; set; }
        public Dictionary<string, List<string>>? Routes { get; set; }
        public List<string>? ExcludedBoundarySpaces { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockFrames
    {
        public double WebM { get; set; }
        public double DepthM { get; set; }
        /// <summary>Constant transverse frame pitch (m). Authority for structure schedule.</summary>
        public double BayM { get; set; }
        public int StringerCount { get; set; }
        /// <summary>Hull loft mold station ids — not frame positions.</summary>
        public List<string>? StationIds { get; set; }
    }

    private sealed class LockOutfitItem
    {
        public string? Compartment { get; set; }
        public string? Role { get; set; }
        public double Dx { get; set; }
        public double Dy { get; set; }
        public double Dz { get; set; }
        public double Sx { get; set; }
        public double Sy { get; set; }
        public double Sz { get; set; }
    }

    /// <summary>
    /// Lock-owned habitability arrangement.  These are clearances and functional
    /// dimensions, not decorative props: changing the lock layout should rebuild
    /// the same pattern against the new space datums.
    /// </summary>
    private sealed class LockLivingFitout
    {
        public LockCabinFitout CrewCabin { get; set; } = new();
        public LockCabinFitout PassengerCabin { get; set; } = new();
        public LockGalleyFitout Galley { get; set; } = new();
        public LockLoungeFitout Lounge { get; set; } = new();
        public LockInfirmaryFitout Infirmary { get; set; } = new();
    }

    private sealed class LockCabinFitout
    {
        public double CabinClearHeight { get; set; } = InternalsLockCabinPatch.CabinClearH;
        public int Berths { get; set; } = 1;
        public double BerthWidth { get; set; } = 0.78;
        public double BerthLength { get; set; } = 2.05;
        public double BerthDeckUp { get; set; } = 0.55;
        public double LockerWidth { get; set; } = 0.42;
        public double LockerDepth { get; set; } = 0.44;
        public double LockerHeight { get; set; } = 3.00;
        public double DeskWidth { get; set; } = 0.60;
        public double DeskDepth { get; set; } = 0.42;
        public double DoorClear { get; set; } = 1.10;
        public bool WetUnit { get; set; }
        public double WetUnitSize { get; set; } = 1.20;
        public double WetUnitWidth { get; set; }
        public double WetUnitDepth { get; set; }
        public string? WetUnitSource { get; set; }
        public string WetUnitSide { get; set; } = "port";
        public bool EmergencyUtilityBox { get; set; }
        public double EmergencyUtilityBoxWidth { get; set; } = 0.44;
        public double EmergencyUtilityBoxDepth { get; set; } = 1.20;
        public double EmergencyUtilityBoxHeight { get; set; } = 2.20;
        public double EmergencyUtilityBoxGap { get; set; } = 0.06;
        public double ClearPath { get; set; } = 0.70;
        public string? BookLayoutReference { get; set; }
    }

    private sealed class LockGalleyFitout
    {
        public double CounterDepth { get; set; } = 0.64;
        public double CounterHeight { get; set; } = 0.92;
        public double ApplianceDepth { get; set; } = 0.56;
        public double AisleClear { get; set; } = 1.10;
        public double TableWidth { get; set; } = 1.20;
        public double TableDepth { get; set; } = 0.70;
    }

    private sealed class LockLoungeFitout
    {
        public double TableWidth { get; set; } = 1.40;
        public double TableDepth { get; set; } = 0.80;
        public double SeatDepth { get; set; } = 0.72;
        public double SeatHeight { get; set; } = 0.45;
    }

    private sealed class LockInfirmaryFitout
    {
        public double BedWidth { get; set; } = 0.90;
        public double BedLength { get; set; } = 2.10;
        public double BedHeight { get; set; } = 0.55;
        public double AisleClear { get; set; } = 0.85;
    }

    private sealed class LockBridgeFitout
    {
        public string? Source { get; set; }
        public string? Note { get; set; }
        public double ClearWidth { get; set; }
        public double ClearLength { get; set; }
        public double ClearHeight { get; set; }
        public LockBridgeVideoWall? VideoWall { get; set; }
        public LockBridgeStationBanks? StationBanks { get; set; }
        public LockBridgePilotConsole? PilotConsole { get; set; }
        public LockBridgeCommandDais? CommandDais { get; set; }
        public LockBridgeOwnerLock? OwnerLock { get; set; }
        public LockBridgeJumpSeats? JumpSeats { get; set; }
        public LockBridgeLockers? Lockers { get; set; }
        public LockBridgeWc? Wc { get; set; }
        public LockBridgeAftHatch? AftHatch { get; set; }
    }

    private sealed class LockBridgeVideoWall
    {
        public double ZLow { get; set; }
        public double ZHigh { get; set; }
        public int Columns { get; set; }
        public int Rows { get; set; }
        public double Seam { get; set; }
        public double X0 { get; set; }
        public double X1 { get; set; }
        public double ForwardBase { get; set; }
        public double ForwardBulge { get; set; }
    }

    private sealed class LockBridgeStationBanks
    {
        public int CountPerSide { get; set; }
        public double Width { get; set; }
        public double Depth { get; set; }
        public double StationDepth { get; set; }
        public double PivotX { get; set; }
        public List<double>? PivotForward { get; set; }
        public double Travel { get; set; }
        public double ChairYawDeg { get; set; }
        public double DisplayYawDeg { get; set; }
    }

    private sealed class LockBridgePilotConsole
    {
        public double Width { get; set; }
        public double Depth { get; set; }
        public double Top { get; set; }
        public double Forward { get; set; }
        public double SeatForward { get; set; }
        public double SeatZ { get; set; }
        public double SeatTravel { get; set; }
        public double ReclineDeg { get; set; }
    }

    private sealed class LockBridgeCommandDais
    {
        public double Forward { get; set; }
        public double OuterDiameter { get; set; }
        public double TopDiameter { get; set; }
        public double Height { get; set; }
        public double SeatForward { get; set; }
        public double SeatHeight { get; set; }
        public double SeatReclineDeg { get; set; }
    }

    private sealed class LockBridgeOwnerLock
    {
        public double Forward { get; set; }
        public double Width { get; set; }
        public double Depth { get; set; }
    }

    private sealed class LockBridgeJumpSeats
    {
        public double Athwart { get; set; }
        public List<double>? Forward { get; set; }
    }

    private sealed class LockBridgeLockers
    {
        public double Forward { get; set; }
        public double Height { get; set; }
        public List<double>? Widths { get; set; }
    }

    private sealed class LockBridgeWc
    {
        public double Athwart { get; set; }
        public double Forward { get; set; }
        public double Width { get; set; }
        public double Depth { get; set; }
        public double Height { get; set; }
    }

    private sealed class LockBridgeAftHatch
    {
        public double ClearWidth { get; set; }
        public double ClearHeight { get; set; }
    }

    private sealed class LockHullLoft
    {
        public List<LockHullStation>? Stations { get; set; }
    }

    private sealed class LockHullStation
    {
        public string? Id { get; set; }
        public double ZFromStem { get; set; }
        public double HalfBeam { get; set; }
        public double HalfHeight { get; set; }
        public List<LockHullVert>? Verts { get; set; }
    }

    private sealed class LockHullVert
    {
        public double Y { get; set; }
        public double Up { get; set; }
    }

    private sealed class LockExterior
    {
        public List<LockNacelle>? Nacelles { get; set; }
        public LockAftDoor? AftDoor { get; set; }
        public List<LockBlister>? AirlockBlisters { get; set; }
        public List<LockExternalAccess>? ExternalAccesses { get; set; }
        public LockC40? C40 { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockExternalAccess
    {
        public string? Id { get; set; }
        public string? Type { get; set; }
        public string? SourceId { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
        public double Y { get; set; }
        public double Up { get; set; }
        public double ZFromStem { get; set; }
        public double ClearW { get; set; }
        public double ClearH { get; set; }
        public string? Normal { get; set; }
        public string? NormalState { get; set; }
        public string? PressureClass { get; set; }
        public double LeafThickness { get; set; }
    }

    private sealed class LockNacelle
    {
        public string? Id { get; set; }
        public double Y { get; set; }
        public double Up { get; set; }
        public double ZFromStem { get; set; }
        public double Radius { get; set; }
        public double Length { get; set; }
    }

    private sealed class LockAftDoor
    {
        public string? Id { get; set; }
        public double Y { get; set; }
        public double Up { get; set; }
        public double ZFromStem { get; set; }
        public double HalfW { get; set; }
        public double HalfH { get; set; }
        public double HalfD { get; set; }
    }

    private sealed class LockBlister
    {
        public string? Id { get; set; }
        public double Y { get; set; }
        public double Up { get; set; }
        public double ZFromStem { get; set; }
        public double HalfY { get; set; }
        public double HalfUp { get; set; }
        public double HalfZ { get; set; }
    }

    private sealed class LockC40
    {
        public double Fore { get; set; }
        public int Depth { get; set; }
        public int Cols { get; set; }
        public int Tiers { get; set; }
        public double L { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public double Cell { get; set; }
    }

    private sealed class LockHold
    {
        [JsonPropertyName("DOOR_W")]
        public double DoorW { get; set; }
        [JsonPropertyName("DOOR_H")]
        public double DoorH { get; set; }
        [JsonPropertyName("SILL")]
        public double Sill { get; set; }
        [JsonPropertyName("C40_FORE")]
        public double C40Fore { get; set; }
        [JsonPropertyName("GUIDE_LIFT")] public float GuideLift { get; set; }
        [JsonPropertyName("SUPPORT_INSET")] public float SupportInset { get; set; }
        [JsonPropertyName("CATCH_PAIRS")] public int CatchPairs { get; set; }
        [JsonPropertyName("APRON_T")]
        public float ApronThickness { get; set; }
        [JsonPropertyName("APRON_UP")]
        public float ApronUp { get; set; }
        [JsonPropertyName("SEAT_WIDTH")]
        public float SeatWidth { get; set; }
        [JsonPropertyName("UNSEAT_TRAVEL")]
        public float UnseatTravel { get; set; }
        [JsonPropertyName("KEEL_TOP")]
        public float KeelTop { get; set; }
        [JsonPropertyName("SLED_H")]
        public double SledHeight { get; set; }
        [JsonPropertyName("APRON_D")]
        public double ApronD { get; set; }
        [JsonPropertyName("CATWALK_D")]
        public double CatwalkD { get; set; }
        [JsonPropertyName("GAP_CATWALK_C40")]
        public double GapCatwalkC40 { get; set; }
        [JsonPropertyName("C40_AFT")]
        public double C40Aft { get; set; }
        [JsonPropertyName("CATWALK_FORE")]
        public double CatwalkFore { get; set; }
    }

    private sealed class LockEnvelope
    {
        [JsonPropertyName("LOA")]
        public double Loa { get; set; }
        [JsonPropertyName("BEAM")]
        public double Beam { get; set; }
        [JsonPropertyName("bottomUp")] public double BottomUp { get; set; }
        [JsonPropertyName("OAH")]
        public double Oah { get; set; }
        [JsonPropertyName("CHAMFER")]
        public double Chamfer { get; set; }
    }

    private sealed class LockDecks
    {
        [JsonPropertyName("m1")]
        public double M1 { get; set; }
        [JsonPropertyName("d0")]
        public double D0 { get; set; }
        [JsonPropertyName("d1")]
        public double D1 { get; set; }
        [JsonPropertyName("roomH")]
        public double RoomH { get; set; }
        /// <summary>Sandwich deckplate thickness (m). Finished floor = plate top (m1/d0/d1).</summary>
        [JsonPropertyName("tPlate")]
        public double TPlate { get; set; } = 0.1;
    }

    private sealed class LockCompartment
    {
        public string? Id { get; set; }
        /// <summary>Optional detail-sheet association carried by the internals lock patch.</summary>
        public string? DrawingDetail { get; set; }
        public JsonElement Deck { get; set; }
        public double Z0 { get; set; }
        public double Z1 { get; set; }
        public double Y0 { get; set; }
        public double Y1 { get; set; }
        public double Up0 { get; set; }
        public double Up1 { get; set; }
        public LockVault? Vault { get; set; }
        /// <summary>Optional [y, zFromStem] ring from CAL-INT-DK-001 / lock planRing (authoritative footprint).</summary>
        public List<double[]>? PlanRing { get; set; }
    }

    private sealed class LockVault
    {
        public string? Mode { get; set; }
        public double ForwardZ { get; set; }
        public double AftZ { get; set; }
        public double NominalClearHeight { get; set; }
        public double ForwardClearHeight { get; set; }
        public string? Profile { get; set; }
        public string? Note { get; set; }
    }

    private sealed class LockAirlock
    {
        public string? Id { get; set; }
        public double Z0 { get; set; }
        public double Z1 { get; set; }
        public double Y0 { get; set; }
        public double Y1 { get; set; }
        public double Up0 { get; set; }
        public double Up1 { get; set; }
    }

    private sealed class LockHatch
    {
        public string? Id { get; set; }
        public int Deck { get; set; }
        public double ClearW { get; set; }
        public double ClearH { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double Up { get; set; }
        public string? Normal { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
        public string? Faces { get; set; }
    }

    private sealed class LockStations
    {
        [JsonPropertyName("CREW_CABIN_COUNT")]
        public int CrewCabinCount { get; set; }
        [JsonPropertyName("CABIN_CLEAR_D")]
        public double CabinClearD { get; set; }
        [JsonPropertyName("CABIN_CLEAR_W")]
        public double CabinClearW { get; set; }
        [JsonPropertyName("CABIN_MODULE_W")]
        public double CabinModuleW { get; set; }
        [JsonPropertyName("Z_BRIDGE_AFT")]
        public double ZBridgeAft { get; set; }
        [JsonPropertyName("Z_CROSS_FORE")]
        public double ZCrossFore { get; set; }
        [JsonPropertyName("Z_CROSS_AFT")]
        public double ZCrossAft { get; set; }
        [JsonPropertyName("Z_CREW_AFT")]
        public double ZCrewAft { get; set; }
        [JsonPropertyName("Z_ENG_FORE")]
        public double ZEngFore { get; set; }
        [JsonPropertyName("Z_ENG_AFT")]
        public double ZEngAft { get; set; }
    }

    private static Dictionary<string, float> BulkheadStationMap(CalypsoLockDocument lockDoc)
    {
        var map = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        var s = lockDoc.Stations;
        if (s is null)
            return map;
        void Add(string key, double v)
        {
            if (v > 0)
                map[key] = (float)v;
        }

        Add("Z_BRIDGE_AFT", s.ZBridgeAft);
        Add("Z_CROSS_FORE", s.ZCrossFore);
        Add("Z_CROSS_AFT", s.ZCrossAft);
        Add("Z_CREW_AFT", s.ZCrewAft);
        Add("Z_ENG_FORE", s.ZEngFore);
        Add("Z_ENG_AFT", s.ZEngAft);
        return map;
    }
}
