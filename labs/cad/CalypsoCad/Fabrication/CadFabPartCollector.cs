using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Ship.Primitives;
using Novolis.Ship.Structure;
using CalypsoCad.Structure;
using CalypsoCad.Publication;

namespace CalypsoCad.Fabrication;

internal static class CadFabPartCollector
{
    private const float WallThickness = 0.08f;

    public static void CollectFromDocument(
        CadDocument doc,
        float loa,
        string outputRoot,
        List<FabPart> parts,
        List<FabCutProfile> cuts,
        List<FabAssemblyInstance> sequence,
        List<PlateBomLine> bomLines,
        ref int sequenceIndex)
    {
        var cutStructDir = Path.Combine(outputRoot, "cuts", "structure");
        var cutWallDir = Path.Combine(outputRoot, "cuts", "partition");
        Directory.CreateDirectory(cutStructDir);
        Directory.CreateDirectory(cutWallDir);

        var seenParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (fabId, entry) in FrameWebPlateRegistry.All)
        {
            if (!seenParts.Add(fabId))
                continue;
            ExportFrameWebProfile(entry, fabId, loa, cutStructDir, parts, cuts, bomLines, sequence, ref sequenceIndex);
        }

        foreach (var e in doc.Entities)
        {
            if (e.Name is null)
                continue;

            if (e.Properties?.ContainsKey("rampPart")==true) continue; // Installation envelopes have no bar cut or rated mass.
            if (e.Name.Contains("-web-solid-", StringComparison.OrdinalIgnoreCase)
                || e.Name.EndsWith("-web-profile", StringComparison.OrdinalIgnoreCase))
                continue;

            if (e.Name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
                && e.Name.Contains("-webplate-", StringComparison.OrdinalIgnoreCase))
                continue;

            // Prefer stamped partId when present (semantic model); Name remains display / fallback key.
            var semanticId = e.Properties is not null
                             && e.Properties.TryGetValue(CadDocumentAdapter.PropPartId, out var pid)
                             && pid.ValueKind == JsonValueKind.String
                ? pid.GetString()
                : null;

            if (e.Name.StartsWith("girder-", StringComparison.OrdinalIgnoreCase)
                || e.Name.StartsWith("coaming-", StringComparison.OrdinalIgnoreCase)
                || e.Name.StartsWith("ramp-", StringComparison.OrdinalIgnoreCase)
                || (semanticId is not null
                    && e.Properties!.TryGetValue(CadDocumentAdapter.PropCadPartKind, out var kindEl)
                    && kindEl.ValueKind == JsonValueKind.String
                    && (string.Equals(kindEl.GetString(), "LongitudinalGirder", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(kindEl.GetString(), "ThrustMember", StringComparison.OrdinalIgnoreCase))))
            {
                var fabId = GetFabPartId(e) ?? $"P-STRUCT-{Sanitize(semanticId ?? e.Name)}";
                if (!seenParts.Add(fabId))
                    continue;
                ExportStructureBar(doc, e, loa, fabId, cutStructDir, parts, cuts, bomLines, sequence, ref sequenceIndex,
                    0.15f, "CAL-INT-GA-001.json");
            }
        }

        if(Session.CalypsoInputs.Crown)
        {
            foreach(var item in doc.Entities.Where(p=>p.Name is not null))
            {
                var name=item.Name!;
                if(name.StartsWith("passage-sheet-") && item.Points is {Count:2} sheet)
                {
                    var id="P-SHEET-"+Sanitize(name);
                    var a=sheet[0];var b=sheet[1];
                    List<(float X,float Y)> loop=[(-b[0],-b[2]),(b[0],-b[2]),(b[0],b[2]),(-b[0],b[2])];
                    var gauge=2*b[1];var area=4*b[0]*b[2];
                    if(!seenParts.Add(id))throw new InvalidDataException(id);
                    DxfWriter.WritePolyline(Path.Combine(cutStructDir,id+".dxf"),loop);
                    cuts.Add(new FabCutProfile{PartId=id,OuterLoop=loop,AreaM2=area,BendAllowed=false});
                    var material=CalypsoMaterialMap.Designation("partition");
                    var mass=area*gauge*CalypsoMaterialMap.DensityKgM3("partition");
                    parts.Add(new FabPart{PartId=id,Process=FabPartProcess.Cut,ThicknessM=gauge,
                        SourceDrawing="CAL-INT-GA-001.json",LockRef=name,MaterialDesignation=material,
                        CutFileRelative=$"cuts/structure/{id}.dxf",MassKg=mass,CadEntityName=name});
                    bomLines.Add(new PlateBomLine(id,"passage sheet",area,gauge,1,mass,material));
                    sequence.Add(MakeInstance(id,sequenceIndex++,a[0],a[1],loa/2-a[2],loa));
                }
                else if(name.StartsWith("liner-") && item.MeshVertices is {Count:>0} vertices)
                {
                    // Cut the smaller (outer / aft) face. The full mesh retains
                    // the haunch bevel and the change in slope at each station.
                    var cap=name.StartsWith("liner-cap-");
                    var id="P-WALL-"+Sanitize(name);
                    var x=vertices.Average(p=>p[0]);var y=vertices.Average(p=>p[1]);
                    var z=vertices.Average(p=>p[2]);
                    List<(float X,float Y)> profile;
                    if(cap) profile=vertices.Skip(vertices.Count/2).Select(p=>(p[0]-x,p[1]-y)).ToList();
                    else
                    {
                        var face=vertices.Where(p=>Math.Abs(p[0])==vertices.Max(v=>Math.Abs(v[0])))
                            .GroupBy(p=>p[2]).OrderByDescending(g=>g.Key).ToList();
                        profile=[(z-face[0].Key,face[0].Min(p=>p[1])-y),(z-face[^1].Key,face[^1].Min(p=>p[1])-y),
                            ..face.AsEnumerable().Reverse().Select(g=>(z-g.Key,g.Max(p=>p[1])-y))];
                    }
                    var area=Math.Abs(profile.Select((p,i)=>p.X*profile[(i+1)%profile.Count].Y-p.Y*profile[(i+1)%profile.Count].X).Sum())/2;
                    if(area<=0 || !seenParts.Add(id))throw new InvalidDataException(id);
                    DxfWriter.WritePolyline(Path.Combine(cutWallDir,id+".dxf"),profile);
                    cuts.Add(new FabCutProfile{PartId=id,OuterLoop=profile,AreaM2=area,BendAllowed=false});
                    var material=CalypsoMaterialMap.Designation("partition");
                    var mass=area*WallThickness*CalypsoMaterialMap.DensityKgM3("partition");
                    parts.Add(new FabPart{PartId=id,Process=FabPartProcess.Cut,ThicknessM=WallThickness,
                        SourceDrawing="CAL-INT-GA-001.json",LockRef=name,MaterialDesignation=material,
                        CutFileRelative=$"cuts/partition/{id}.dxf",MassKg=mass,CadEntityName=name});
                    bomLines.Add(new PlateBomLine(id,"partition",area,WallThickness,1,mass,material));
                    sequence.Add(MakeInstance(id,sequenceIndex++,x,y,loa/2-z,loa));
                }
                else if(name.StartsWith("wc-") || name.StartsWith("aft-") || name.StartsWith("recreation-") ||
                    item.Properties?.ContainsKey("rampPart")==true || name.StartsWith("hold-rigging-") || name.StartsWith("pallet-lift-") ||
                    name is "brown-water-tank" or "ext-access-leaf-CARGO-AFT" || name.EndsWith("-swing-leaf") ||
                    name.Contains("-pressure-leaf-"))
                {
                    var id="P-FIT-"+Sanitize(name);
                    var pts=item.MeshVertices is {Count:>0} mesh ? mesh : item.Points;
                    if(pts is not {Count:>0} || !seenParts.Add(id))throw new InvalidDataException(id);
                    var centre=item.Kind=="box" ? pts[0] : Enumerable.Range(0,3).Select(i=>pts.Average(p=>p[i])).ToArray();
                    // Envelopes are not solid steel. Do not invent rated masses.
                    parts.Add(new FabPart{PartId=id,Process=FabPartProcess.Install,SourceDrawing="CAL-INT-GA-001.json",
                        MaterialDesignation="Installation envelope / mass unassigned",LockRef=name,CadEntityName=name,MassKg=0});
                    sequence.Add(MakeInstance(id,sequenceIndex++,centre[0],centre[1],loa/2-centre[2],loa));
                }
            }
        }
        foreach (var e in doc.Entities.Where(e => string.Equals(e.Kind, "wall", StringComparison.OrdinalIgnoreCase)))
        {
            // Temporary vacuum-hatch hosts are CAD scaffolding, not cut plates.
            if (e.Name?.StartsWith("hatch-host-", StringComparison.OrdinalIgnoreCase) == true)
                continue;
            var fabId = GetFabPartId(e) ?? $"P-WALL-{Sanitize(e.Name ?? "wall")}";
            if (!seenParts.Add(fabId))
                continue;
            ExportWallPanel(e, loa, fabId, cutWallDir, parts, cuts, bomLines, sequence, ref sequenceIndex);
        }

        foreach (var e in doc.Entities.Where(e =>
                     e.Name?.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase) == true
                     || e.Name?.StartsWith("sys-", StringComparison.OrdinalIgnoreCase) == true))
        {
            var prefix = e.Name!.StartsWith("sys-", StringComparison.OrdinalIgnoreCase)
                ? "P-SYS-"
                : "P-OUTFIT-";
            var fabId = GetFabPartId(e) ?? $"{prefix}{Sanitize(e.Name!)}";
            if (!seenParts.Add(fabId))
                continue;
            ExportInstallPart(e, loa, fabId, parts, sequence, ref sequenceIndex);
        }
    }

    private static void ExportStructureBar(
        CadDocument doc,
        CadEntity e,
        float loa,
        string fabId,
        string cutDir,
        List<FabPart> parts,
        List<FabCutProfile> cuts,
        List<PlateBomLine> bomLines,
        List<FabAssemblyInstance> sequence,
        ref int seq,
        float thickness,
        string drawing)
    {
        if (!TryBoxLockFrame(e, loa, out var y, out var up, out var zStem, out var hy, out var hu, out var hz))
            return;
        var profile = new List<(float X, float Y)>
        {
            (-hy, -hu),
            (hy, -hu),
            (hy, hu),
            (-hy, hu),
        };
        var area = 4f * hy * hu;
        var rel = $"cuts/structure/{fabId}.dxf";
        DxfWriter.WritePolyline(Path.Combine(cutDir, $"{fabId}.dxf"), profile);
        cuts.Add(new FabCutProfile { PartId = fabId, OuterLoop = profile, AreaM2 = area, BendAllowed = false });
        var density = CalypsoMaterialMap.DensityKgM3("structure");
        var mass = area * thickness * density;
        parts.Add(new FabPart
        {
            PartId = fabId,
            Process = FabPartProcess.Cut,
            ThicknessM = thickness,
            MaterialDesignation = CalypsoMaterialMap.Designation("structure"),
            SourceDrawing = drawing,
            CutFileRelative = rel,
            MassKg = mass,
            CadEntityName = e.Name,
        });
        bomLines.Add(new PlateBomLine(
            fabId, "structure", area, thickness, 1, mass, CalypsoMaterialMap.Designation("structure")));
        sequence.Add(MakeInstance(fabId, seq++, y, up, zStem, loa));
    }

    private static void ExportWallPanel(
        CadEntity e,
        float loa,
        string fabId,
        string cutDir,
        List<FabPart> parts,
        List<FabCutProfile> cuts,
        List<PlateBomLine> bomLines,
        List<FabAssemblyInstance> sequence,
        ref int seq)
    {
        if (!TryWallLockFrame(e, loa, out var y, out var up, out var zStem, out var hy, out var hu)
            && !TryBoxLockFrame(e, loa, out y, out up, out zStem, out hy, out hu, out _))
            return;
        var profile = new List<(float X, float Y)> { (-hy, -hu), (hy, -hu), (hy, hu), (-hy, hu) };
        var area = 4f * hy * hu;
        var rel = $"cuts/partition/{fabId}.dxf";
        DxfWriter.WritePolyline(Path.Combine(cutDir, $"{fabId}.dxf"), profile);
        cuts.Add(new FabCutProfile { PartId = fabId, OuterLoop = profile, AreaM2 = area, BendAllowed = false });
        var density = CalypsoMaterialMap.DensityKgM3("partition");
        var mass = area * WallThickness * density;
        parts.Add(new FabPart
        {
            PartId = fabId,
            Process = FabPartProcess.Cut,
            ThicknessM = WallThickness,
            SourceDrawing = "CAL-INT-GA-001.json",
            LockRef = e.Name,
            MaterialDesignation = CalypsoMaterialMap.Designation("partition"),
            CutFileRelative = rel,
            MassKg = mass,
            CadEntityName = e.Name,
        });
        bomLines.Add(new PlateBomLine(
            fabId, "partition", area, WallThickness, 1, mass, CalypsoMaterialMap.Designation("partition")));
        sequence.Add(MakeInstance(fabId, seq++, y, up, zStem, loa));
    }

    private static void ExportInstallPart(
        CadEntity e,
        float loa,
        string fabId,
        List<FabPart> parts,
        List<FabAssemblyInstance> sequence,
        ref int seq)
    {
        if (!TryBoxLockFrame(e, loa, out var y, out var up, out var zStem, out var hy, out var hu, out var hz))
            return;
        var vol = 8f * hy * hu * hz;
        var density = CalypsoMaterialMap.DensityKgM3("outfit");
        var mass = vol * density;
        parts.Add(new FabPart
        {
            PartId = fabId,
            Process = FabPartProcess.Install,
            ThicknessM = 0f,
            MaterialDesignation = CalypsoMaterialMap.Designation("outfit"),
            SourceDrawing = "CAL-INT-GA-001.json",
            LockRef = e.Name,
            MassKg = mass,
            CadEntityName = e.Name,
        });
        sequence.Add(MakeInstance(fabId, seq++, y, up, zStem, loa));
    }

    private static void ExportFrameWebProfile(
        FrameWebPlateRegistry.Entry entry,
        string fabId,
        float loa,
        string cutDir,
        List<FabPart> parts,
        List<FabCutProfile> cuts,
        List<PlateBomLine> bomLines,
        List<FabAssemblyInstance> sequence,
        ref int seq)
    {
        var profile = entry.Profile;
        var holes = profile.Holes.Select(h => (IReadOnlyList<(float X, float Y)>)h).ToList();
        var rel = $"cuts/structure/{fabId}.dxf";
        DxfWriter.WritePolyline(Path.Combine(cutDir, $"{fabId}.dxf"), profile.OuterLoop, holes);
        cuts.Add(profile);
        var density = CalypsoMaterialMap.DensityKgM3("structure");
        var mass = profile.AreaM2 * entry.ThicknessM * density;
        parts.Add(new FabPart
        {
            PartId = fabId,
            Process = FabPartProcess.Cut,
            ThicknessM = entry.ThicknessM,
            MaterialDesignation = CalypsoMaterialMap.Designation("structure"),
            SourceDrawing = entry.DrawingRef,
            CutFileRelative = rel,
            MassKg = mass,
            CadEntityName = fabId,
        });
        bomLines.Add(new PlateBomLine(
            fabId, "structure", profile.AreaM2, entry.ThicknessM, 1, mass, CalypsoMaterialMap.Designation("structure")));
        sequence.Add(MakeInstance(fabId, seq++, 0f, 0f, entry.ZStem, loa));
    }

    private static FabAssemblyInstance MakeInstance(string partId, int seq, float y, float up, float zStem, float loa) =>
        new()
        {
            PartId = partId,
            SequenceIndex = seq,
            PosX = 0.5f + (loa - zStem),
            PosY = y,
            PosZ = up,
        };

    private static bool TryWallLockFrame(
        CadEntity e,
        float loa,
        out float y,
        out float up,
        out float zStem,
        out float hy,
        out float hu)
    {
        y = up = zStem = hy = hu = 0f;
        if (e.A is not { Length: >= 3 } || e.B is not { Length: >= 3 })
            return false;
        var ax = e.A[0];
        var az = e.A[2];
        var bx = e.B[0];
        var bz = e.B[2];
        var cx = (ax + bx) * 0.5f;
        var cz = (az + bz) * 0.5f;
        var len = MathF.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
        if (len < 0.05f || e.Height < 0.05f)
            return false;
        zStem = loa * 0.5f - cz;
        y = cx;
        up = e.A[1] + e.Height * 0.5f;
        hy = len * 0.5f;
        hu = e.Height * 0.5f;
        return true;
    }

    private static bool TryBoxLockFrame(
        CadEntity e,
        float loa,
        out float y,
        out float up,
        out float zStem,
        out float hy,
        out float hu,
        out float hz)
    {
        y = up = zStem = hy = hu = hz = 0f;
        if (e.Points is not { Count: >= 2 })
            return false;
        var cx = e.Points[0][0];
        var cy = e.Points[0].Length > 1 ? e.Points[0][1] : 0f;
        var cz = e.Points[0].Length > 2 ? e.Points[0][2] : 0f;
        hy = e.Points[1][0];
        hu = e.Points[1].Length > 1 ? e.Points[1][1] : 0f;
        hz = e.Points[1].Length > 2 ? e.Points[1][2] : 0f;
        zStem = loa * 0.5f - cz;
        y = cx;
        up = cy;
        return hy > 0 && hu > 0;
    }

    private static string? GetFabPartId(CadEntity e)
    {
        if (e.Properties is null)
            return null;
        if (e.Properties.TryGetValue(ShipPropertyKeys.FabPartId, out var el))
            return el.GetString();
        return null;
    }

    private static string Sanitize(string s) =>
        s.Replace('/', '-').Replace(' ', '-').Replace('.', '-');
}
