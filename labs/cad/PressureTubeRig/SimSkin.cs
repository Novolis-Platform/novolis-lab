using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace PressureTubeRig;

internal sealed class SimSkin : IDisposable
{
    private readonly CadSession _session;
    private readonly List<Guid> _hidden = [];
    private readonly List<string> _added = [];
    private float _plotMaxMPa = 1f;

    private SimSkin(CadSession session) => _session = session;

    public static SimSkin Apply(CadSession session, LabResult lab, SimFrame frame)
    {
        var skin = new SimSkin(session);
        skin.HideSources();
        var globalMax = lab.Tubes.Max(tube => PlotMax(tube, SampleFor(tube, frame)));
        foreach (var tube in lab.Tubes)
        {
            skin._plotMaxMPa = frame.TubeId is null ? globalMax : PlotMax(tube, SampleFor(tube, frame));
            skin.PaintTube(tube, SampleFor(tube, frame), frame);
        }
        skin.PaintLegend();
        return skin;
    }

    public void Dispose()
    {
        foreach (var name in _added)
        {
            if (_session.Document.Entities.Any(entity =>
                    string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase)))
                _session.Remove(name);
        }

        foreach (var id in _hidden)
        {
            var entity = _session.Document.Entities.FirstOrDefault(item => item.Id == id);
            if (entity is not null)
                entity.Visible = true;
        }
    }

    private void HideSources()
    {
        foreach (var entity in _session.Document.Entities)
        {
            if (!IsSource(entity))
                continue;
            entity.Visible = false;
            _hidden.Add(entity.Id);
        }
    }

    private static bool IsSource(CadEntity entity)
    {
        var name = entity.Name ?? "";
        if (name.Contains("shell-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-cap-", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("bolt", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("flange", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("bulkhead-", StringComparison.OrdinalIgnoreCase)
            || name is "slam-leaf" or "slide-leaf-port" or "slide-leaf-starboard"
            || name.Contains("leaves/leaf", StringComparison.OrdinalIgnoreCase)
            || name.Contains("/leaf-", StringComparison.OrdinalIgnoreCase))
            return true;
        return entity.Tags is not null && entity.Tags.Contains("iris-leaf", StringComparer.OrdinalIgnoreCase);
    }

    private void PaintTube(TubeRun tube, LabSample sample, SimFrame frame)
    {
        var originX = OriginX(tube.Id);
        var faultPa = sample.AftPa;
        var protectedPa = sample.CabinPa;
        PaintShell(tube.Id, originX, faultPa, protectedPa, 1f);
        if (frame.Caps)
        {
            PaintCap(tube.Id, originX, -1f, faultPa, 1f);
            PaintCap(tube.Id, originX, 1f, protectedPa, 1f);
        }

        PaintBulkhead(tube, originX, sample, 1f);
        PaintLeaves(tube, sample, frame);
        if (frame.Gas)
        {
            PaintGas(tube, originX, sample);
            PaintFlow(tube, originX, sample);
        }

        if (frame.Forces && tube.Id != "iris")
            PaintBulkheadForces(tube, originX, sample);
    }

    private void PaintShell(string id, float originX, double faultPa, double protectedPa, float deform)
    {
        const int slices = 16;
        const int rings = 8;
        for (var side = 0; side < 2; side++)
        {
            var starboard = side == 1;
            var start = starboard ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
            var sweep = MathF.PI;
            for (var i = 0; i < slices; i++)
            for (var k = 0; k < rings; k++)
            {
                var a0 = start + sweep * (i / (float)slices);
                var a1 = start + sweep * ((i + 1) / (float)slices);
                var z0 = -RigSpec.HalfLength + RigSpec.Length * (k / (float)rings);
                var z1 = -RigSpec.HalfLength + RigSpec.Length * ((k + 1) / (float)rings);
                var chamberPa = (z0 + z1) * 0.5f < 0f ? faultPa : protectedPa;
                var delta = (float)(chamberPa - LabAir.CabinFillPa);
                var radial = MathF.Sign(delta) * SimStudy.ShellRadialM(delta) * deform;
                var name = $"sim-{id}-shell-{(starboard ? "starboard" : "port")}-{i}-{k}";
                Add(name, SimMesh.ShellPatch(originX, a0, a1, z0, z1, radial),
                    SimStudy.StressColor(SimStudy.HoopMPa(delta), _plotMaxMPa), "steel",
                    "sim-skin", "shell", starboard ? "shell-starboard" : "shell-port", id);
            }
        }
    }

    private void PaintCap(string id, float originX, float sign, double chamberPa, float deform)
    {
        var delta = (float)(chamberPa - LabAir.CabinFillPa);
        var z = sign * (RigSpec.HalfLength + RigSpec.CapThickness * 0.5f);
        const int slices = 16;
        const int rings = 4;
        for (var i = 0; i < slices; i++)
        for (var k = 0; k < rings; k++)
        {
            var a0 = i / (float)slices * MathF.PI * 2f;
            var a1 = (i + 1) / (float)slices * MathF.PI * 2f;
            var r0 = RigSpec.OuterRadius * (k / (float)rings);
            var r1 = RigSpec.OuterRadius * ((k + 1) / (float)rings);
            var r = (r0 + r1) * 0.5f;
            var plate = PlateStudy.Sample(RigSpec.OuterDiameter, RigSpec.OuterDiameter, RigSpec.CapThickness,
                MathF.Abs(delta), RigSpec.OuterRadius + r, RigSpec.OuterRadius);
            var bow = MathF.Sign(delta) * plate.DeflectionM * deform * (1f - (r / RigSpec.OuterRadius) * (r / RigSpec.OuterRadius));
            var mesh = CapTile(originX, z, a0, a1, r0, r1, bow, sign);
            var name = $"sim-{id}-cap-{(sign < 0 ? "aft" : "forward")}-{i}-{k}";
            Add(name, mesh, SimStudy.StressColor(plate.StressMPa, _plotMaxMPa), "steel", "sim-skin", "cap", id);
        }
    }

    private void PaintBulkhead(TubeRun tube, float originX, LabSample sample, float deform)
    {
        var delta = (float)(sample.CabinPa - sample.AftPa);
        var name = tube.Id == "hinged" ? "bulkhead-slam" : tube.Id == "sliding" ? "bulkhead-sliding" : "bulkhead-iris";
        var openingR = tube.Id == "iris" ? RigSpec.IrisHousingRadius : 0f;
        const int slices = 20;
        const int rings = 5;
        for (var i = 0; i < slices; i++)
        for (var k = 0; k < rings; k++)
        {
            var a0 = i / (float)slices * MathF.PI * 2f;
            var a1 = (i + 1) / (float)slices * MathF.PI * 2f;
            var r0 = RigSpec.InnerRadius * (k / (float)rings);
            var r1 = RigSpec.InnerRadius * ((k + 1) / (float)rings);
            var r = (r0 + r1) * 0.5f;
            var a = (a0 + a1) * 0.5f;
            var x = originX + r * MathF.Cos(a);
            var y = RigSpec.AxisY + r * MathF.Sin(a);
            if (InsideOpening(tube.Id, originX, x, y, openingR))
                continue;

            var plate = PlateStudy.Sample(RigSpec.InnerDiameter, RigSpec.InnerDiameter, RigSpec.BulkheadT,
                MathF.Max(MathF.Abs(delta), 1f), RigSpec.InnerRadius + r, RigSpec.InnerRadius);
            var bow = MathF.Sign(delta == 0f ? 1f : delta) * plate.DeflectionM * deform;
            var mesh = CapTile(originX, 0f, a0, a1, r0, r1, bow, 1f, RigSpec.BulkheadT);
            Add($"sim-{name}-{i}-{k}", mesh, SimStudy.StressColor(plate.StressMPa, _plotMaxMPa), "steel", "sim-skin", "bulkhead", tube.Id);
        }
    }

    private void PaintLeaves(TubeRun tube, LabSample sample, SimFrame frame)
    {
        var delta = (float)Math.Max(0.0, sample.CabinPa - sample.AftPa);
        if (tube.Id == "hinged")
        {
            if (sample.DoorOpen > 0.05)
                ShowOriginal("slam-leaf");
            else
                PaintLeaf("slam-leaf", delta, frame, tube.Id, 0.07f);
            return;
        }

        if (tube.Id == "sliding")
        {
            PaintLeaf("slide-leaf-port", delta, frame, tube.Id, 0.06f);
            PaintLeaf("slide-leaf-starboard", delta, frame, tube.Id, 0.06f);
            return;
        }

        foreach (var leaf in RigPose.IrisLeaves(_session.Document))
            PaintLeaf(leaf.Name!, delta, frame, tube.Id, 0.045f);
    }

    private void PaintLeaf(string source, float deltaPa, SimFrame frame, string tube, float maxEdge)
    {
        var entity = RigPose.Require(_session.Document, source);
        RigPose.BakeMesh(_session.Document, entity);
        var plate = PlateFrame(entity);
        if (tube == "iris")
        {
            var solids = CadTourSolids.Remaining(_session.Document);
            var leaves = IrisPlate.SortedLeaves(solids);
            var leaf = leaves.FirstOrDefault(item => string.Equals(item.Name, source, StringComparison.OrdinalIgnoreCase));
            if (leaf is not null)
            {
                var iris = IrisPlate.Frame(leaf, leaves);
                plate = (plate.Origin, plate.AxisA, plate.AxisB, plate.AxisT, iris.RadialSpanM, iris.FreeWidthM, iris.ThicknessM);
            }
        }

        if (plate.SpanA < 0.05f || plate.SpanB < 0.05f || plate.Thickness < 0.004f
            || entity.MeshVertices is not { Count: > 0 } || entity.MeshIndices is not { Count: > 2 })
        {
            ShowOriginal(source);
            return;
        }

        var axisT = plate.AxisT;
        if (Vector3.Dot(axisT, Vector3.UnitZ) < 0f)
            axisT = -axisT;
        var axisA = plate.AxisA;
        var axisB = Vector3.Normalize(Vector3.Cross(axisT, axisA));
        var origin = Reorigin(entity, axisA, axisB, axisT);
        plate = (origin, axisA, axisB, axisT, plate.SpanA, plate.SpanB, plate.Thickness);
        var pressure = MathF.Max(deltaPa, 1f);
        var peak = PlateStudy.Solve(plate.SpanA, plate.SpanB, plate.Thickness, pressure);
        const int bands = 12;
        var meshes = new Novolis.Math.Geometry.EditableMesh[bands];
        for (var i = 0; i < bands; i++)
            meshes[i] = new Novolis.Math.Geometry.EditableMesh();

        var painted = 0;
        var indices = entity.MeshIndices;
        for (var t = 0; t + 2 < indices.Count; t += 3)
        {
            var a = Vertex(entity, indices[t]);
            var b = Vertex(entity, indices[t + 1]);
            var c = Vertex(entity, indices[t + 2]);
            foreach (var tri in Subdivide(a, b, c, maxEdge))
            {
                var mid = (tri.A + tri.B + tri.C) / 3f;
                var localA = Math.Clamp(Vector3.Dot(mid - origin, axisA), 0f, plate.SpanA);
                var localB = Math.Clamp(Vector3.Dot(mid - origin, axisB), 0f, plate.SpanB);
                var sample = PlateStudy.Sample(plate.SpanA, plate.SpanB, plate.Thickness, pressure, localA, localB);
                var band = Math.Clamp((int)(sample.StressMPa / MathF.Max(_plotMaxMPa, 1f) * bands), 0, bands - 1);
                var da = Deflect(tri.A, origin, axisA, axisB, axisT, plate, pressure, frame.DeformScale);
                var db = Deflect(tri.B, origin, axisA, axisB, axisT, plate, pressure, frame.DeformScale);
                var dc = Deflect(tri.C, origin, axisA, axisB, axisT, plate, pressure, frame.DeformScale);
                AddTriangle(meshes[band], da, db, dc);
                painted++;
            }
        }

        if (painted == 0)
        {
            ShowOriginal(source);
            return;
        }

        for (var band = 0; band < bands; band++)
        {
            if (meshes[band].Indices.Count < 3)
                continue;
            var stress = (band + 0.5f) / bands * _plotMaxMPa;
            Add($"sim-{Safe(source)}-band-{band}", meshes[band], SimStudy.StressColor(stress, _plotMaxMPa), "steel", "sim-skin", "leaf", tube);
        }

        if (deltaPa > 500f && frame.Forces)
            PaintForceArrows(source, entity, origin, axisA, axisB, axisT, plate, deltaPa, peak.MaxStressMPa, tube);
    }

    private void PaintForceArrows(
        string source,
        CadEntity entity,
        Vector3 origin,
        Vector3 axisA,
        Vector3 axisB,
        Vector3 axisT,
        (Vector3 Origin, Vector3 AxisA, Vector3 AxisB, Vector3 AxisT, float SpanA, float SpanB, float Thickness) plate,
        float deltaPa,
        float peakMPa,
        string tube)
    {
        var length = 0.08f + 0.16f * Math.Clamp(deltaPa / 150_000f, 0f, 1f);
        var color = SimStudy.StressColor(peakMPa, _plotMaxMPa);
        if (source.Contains("leaf-", StringComparison.OrdinalIgnoreCase)
            || source.Contains("leaves/leaf", StringComparison.OrdinalIgnoreCase))
        {
            var target = origin + axisA * (plate.SpanA * 0.5f) + axisB * (plate.SpanB * 0.5f);
            var centroid = entity.MeshVertices!
                .Select(vertex => new Vector3(vertex[0], vertex[1], vertex[2]))
                .OrderBy(point => Vector3.DistanceSquared(point, target))
                .First();
            var side = tube == "iris" ? -1f : 1f;
            var face = centroid + axisT * side * (plate.Thickness * 0.5f + 0.02f);
            Add($"sim-force-{Safe(source)}", SimMesh.Arrow(face + axisT * side * length, face, 0.008f), color, "steel", "sim-skin", "force", tube);
            return;
        }

        var nx = plate.SpanA > plate.SpanB ? 4 : 3;
        var ny = plate.SpanA > plate.SpanB ? 3 : 4;
        var n = 0;
        for (var ix = 1; ix <= nx; ix++)
        for (var iy = 1; iy <= ny; iy++)
        {
            var a = plate.SpanA * ix / (nx + 1);
            var b = plate.SpanB * iy / (ny + 1);
            var face = origin + axisA * a + axisB * b + axisT * (plate.Thickness * 0.5f + 0.018f);
            var tip = face + axisT * length;
            Add($"sim-force-{Safe(source)}-{n++}", SimMesh.Arrow(tip, face, 0.010f), color, "steel", "sim-skin", "force", tube);
        }
    }

    private void PaintBulkheadForces(TubeRun tube, float originX, LabSample sample)
    {
        var delta = (float)(sample.CabinPa - sample.AftPa);
        if (MathF.Abs(delta) < 500f)
            return;
        var sign = delta >= 0f ? -1f : 1f;
        var length = 0.12f + 0.22f * Math.Clamp(MathF.Abs(delta) / 150_000f, 0f, 1f);
        var stress = SimStudy.HoopMPa(delta);
        var color = SimStudy.StressColor(MathF.Max(stress, PlateStudy.Solve(RigSpec.InnerDiameter, RigSpec.InnerDiameter, RigSpec.BulkheadT, MathF.Abs(delta)).MaxStressMPa), _plotMaxMPa);
        var openingR = tube.Id == "iris" ? RigSpec.IrisHousingRadius : 0f;
        var n = 0;
        for (var i = 0; i < 8; i++)
        {
            var a = i / 8f * MathF.PI * 2f + 0.2f;
            var r = RigSpec.InnerRadius * 0.72f;
            var x = originX + r * MathF.Cos(a);
            var y = RigSpec.AxisY + r * MathF.Sin(a);
            if (InsideOpening(tube.Id, originX, x, y, openingR))
                continue;
            var face = new Vector3(x, y, sign * (RigSpec.BulkheadT * 0.5f + 0.02f));
            var tip = face + new Vector3(0f, 0f, sign * length);
            Add($"sim-{tube.Id}-bulkhead-force-{n++}", SimMesh.Arrow(tip, face, 0.012f), color, "steel", "sim-skin", "force", tube.Id);
        }
    }

    private void PaintGas(TubeRun tube, float originX, LabSample sample)
    {
        var radius = RigSpec.InnerRadius - 0.08f;
        var half = RigSpec.HalfLength * 0.5f - 0.08f;
        Add($"sim-{tube.Id}-gas-fault",
            SimMesh.Cylinder(new Vector3(originX, RigSpec.AxisY, -RigSpec.HalfLength * 0.5f), radius, half, 24),
            SimStudy.GasColor(sample.AftPa), "glass", "sim-skin", "gas", tube.Id);
        Add($"sim-{tube.Id}-gas-protected",
            SimMesh.Cylinder(new Vector3(originX, RigSpec.AxisY, RigSpec.HalfLength * 0.5f), radius, half, 24),
            SimStudy.GasColor(sample.CabinPa), "glass", "sim-skin", "gas", tube.Id);
    }

    private void PaintFlow(TubeRun tube, float originX, LabSample sample)
    {
        var leak = sample.LeakKgS + sample.OpeningKgS;
        if (Math.Abs(leak) > 1e-5)
        {
            var fromProtected = sample.CabinPa >= sample.AftPa;
            var z0 = fromProtected ? 0.35f : -0.35f;
            var z1 = fromProtected ? -0.35f : 0.35f;
            var y = RigSpec.AxisY;
            var x = originX + 1.15f;
            Add($"sim-{tube.Id}-flow-door",
                SimMesh.Arrow(new Vector3(x, y, z0 * 2.4f), new Vector3(x, y, z1 * 2.4f), 0.070f + 0.06f * FlowFill(leak)),
                SimStudy.FlowColor(leak, 2.0), "steel", "sim-skin", "flow", tube.Id);
            Add($"sim-{tube.Id}-flow-door-high",
                SimMesh.Arrow(new Vector3(x, y + 0.55f, z0 * 2.4f), new Vector3(x, y + 0.55f, z1 * 2.4f), 0.050f + 0.04f * FlowFill(leak)),
                SimStudy.FlowColor(leak, 2.0), "steel", "sim-skin", "flow", tube.Id);
            Add($"sim-{tube.Id}-flow-door-low",
                SimMesh.Arrow(new Vector3(x, y - 0.45f, z0 * 2.4f), new Vector3(x, y - 0.45f, z1 * 2.4f), 0.050f + 0.04f * FlowFill(leak)),
                SimStudy.FlowColor(leak, 2.0), "steel", "sim-skin", "flow", tube.Id);
        }

        var pump = PumpFlow(tube, sample);
        if (pump > 1e-4)
        {
            Add($"sim-{tube.Id}-flow-pump",
                SimMesh.Arrow(
                    new Vector3(originX - 0.4f, 0.70f, -2.20f),
                    new Vector3(originX - 2.20f, 0.55f, -2.55f),
                    0.020f + 0.03f * FlowFill(pump)),
                SimStudy.FlowColor(pump, 1.5), "steel", "sim-skin", "flow", tube.Id);
        }

        if (sample.BottlePa > sample.CabinPa + 2000.0)
        {
            var charge = LabAir.OrificeMassFlow(sample.BottlePa, sample.CabinPa, tube.Plant.ChargeLineAreaM2);
            Add($"sim-{tube.Id}-flow-charge",
                SimMesh.Arrow(
                    new Vector3(originX + 2.20f, 0.70f, -2.40f),
                    new Vector3(originX + 0.45f, RigSpec.AxisY - 0.4f, 1.40f),
                    0.018f + 0.03f * FlowFill(charge)),
                SimStudy.FlowColor(charge, 8.0), "steel", "sim-skin", "flow", tube.Id);
        }
    }

    private void PaintLegend()
    {
        for (var i = 0; i < 10; i++)
        {
            var t = i / 9f;
            var y = 0.40f + i * 0.16f;
            Add($"sim-legend-{i}",
                SimMesh.Box(new Vector3(8.6f, y, -4.4f), new Vector3(8.85f, y + 0.14f, -4.15f)),
                RigPose.HeatColor(t), "steel", "sim-skin", "legend");
        }
    }

    private void ShowOriginal(string name)
    {
        var entity = _session.Document.Entities.FirstOrDefault(item =>
            string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        if (entity is null)
            return;
        entity.Visible = true;
        _hidden.Remove(entity.Id);
    }

    private void Add(string name, Novolis.Math.Geometry.EditableMesh mesh, float[] color, string material, params string[] tags)
    {
        _session.AddMesh(name, mesh.Vertices, mesh.Indices, color);
        _session.Material(name, material);
        _session.Tag(name, tags);
        _added.Add(name);
    }

    private static LabSample SampleFor(TubeRun tube, SimFrame frame)
    {
        if (frame.Kind == SimKind.Sample && frame.Sample is not null
            && (frame.TubeId is null || string.Equals(frame.TubeId, tube.Id, StringComparison.OrdinalIgnoreCase)))
            return frame.Sample;

        return frame.Kind switch
        {
            SimKind.Overpressure => tube.LastOverpressure,
            SimKind.Hold => tube.LastHold,
            _ => tube.LastHold,
        };
    }

    private static float OriginX(string id) => id switch
    {
        "sliding" => RigSpec.SlidingOriginX,
        "iris" => RigSpec.IrisOriginX,
        _ => RigSpec.HingedOriginX,
    };

    private static bool InsideOpening(string id, float originX, float x, float y, float irisR)
    {
        if (id == "iris")
        {
            var dx = x - originX;
            var dy = y - RigSpec.AxisY;
            return dx * dx + dy * dy < irisR * irisR;
        }

        var clearW = id == "sliding" ? RigSpec.SlidingClearW : RigSpec.SlamClearW;
        var clearH = id == "sliding" ? RigSpec.SlidingClearH : RigSpec.SlamClearH;
        var openingY = RigSpec.WalkwayTop + clearH * 0.5f;
        return MathF.Abs(x - originX) < clearW * 0.5f && MathF.Abs(y - openingY) < clearH * 0.5f;
    }

    private static Novolis.Math.Geometry.EditableMesh CapTile(
        float originX,
        float z,
        float a0,
        float a1,
        float r0,
        float r1,
        float bow,
        float sign,
        float thickness = -1f)
    {
        var t = thickness > 0f ? thickness : RigSpec.CapThickness;
        var z0 = z - t * 0.5f + bow * sign;
        var z1 = z + t * 0.5f + bow * sign;
        var mesh = new Novolis.Math.Geometry.EditableMesh();
        int V(float a, float r, float zz) =>
            mesh.AddVertex(new Vector3(originX + r * MathF.Cos(a), RigSpec.AxisY + r * MathF.Sin(a), zz));
        var i00 = V(a0, r1, z1);
        var i10 = V(a1, r1, z1);
        var i11 = V(a1, r0, z1);
        var i01 = V(a0, r0, z1);
        var n00 = V(a0, r1, z0);
        var n10 = V(a1, r1, z0);
        var n11 = V(a1, r0, z0);
        var n01 = V(a0, r0, z0);
        mesh.AddTriangle(i00, i10, i11);
        mesh.AddTriangle(i00, i11, i01);
        mesh.AddTriangle(n00, n11, n10);
        mesh.AddTriangle(n00, n01, n11);
        mesh.AddTriangle(n00, n10, i10);
        mesh.AddTriangle(n00, i10, i00);
        mesh.AddTriangle(i01, i11, n11);
        mesh.AddTriangle(i01, n11, n01);
        mesh.AddTriangle(n00, i00, i01);
        mesh.AddTriangle(n00, i01, n01);
        if (r0 > 1e-4f)
        {
            mesh.AddTriangle(n10, n11, i11);
            mesh.AddTriangle(n10, i11, i10);
        }

        return mesh;
    }

    private static double PumpFlow(TubeRun tube, LabSample sample)
    {
        var density = LabAir.Density(sample.AftPa);
        var pump = tube.Plant.PumpDisplacementM3 * LabAir.PumpRevPerS * density;
        var line = LabAir.OrificeMassFlow(sample.AftPa, 200.0, tube.Plant.VacuumLineAreaM2);
        return Math.Min(pump, line);
    }

    private static float FlowFill(double kgS) => (float)Math.Clamp(Math.Abs(kgS) / 2.0, 0.0, 1.0);

    private static string Safe(string name) => name.Replace('/', '-').Replace('\\', '-');

    private static float PlotMax(TubeRun tube, LabSample sample)
    {
        var peak = 8f;
        var delta = (float)Math.Abs(sample.CabinPa - sample.AftPa);
        peak = MathF.Max(peak, SimStudy.HoopMPa((float)(sample.AftPa - LabAir.CabinFillPa)));
        peak = MathF.Max(peak, SimStudy.HoopMPa((float)(sample.CabinPa - LabAir.CabinFillPa)));
        if (tube.Id == "iris")
            peak = MathF.Max(peak, PlateStudy.Solve(1.50f, 0.378f, 0.0125f, MathF.Max(delta, 1f)).MaxStressMPa);
        else if (tube.Id == "sliding")
            peak = MathF.Max(peak, PlateStudy.Solve(2.005f, 0.620f, RigSpec.SlidingLeafT, MathF.Max(delta, 1f)).MaxStressMPa);
        else if (sample.DoorOpen <= 0.05)
            peak = MathF.Max(peak, PlateStudy.Solve(1.980f, 1.080f, RigSpec.SlamLeafT, MathF.Max(delta, 1f)).MaxStressMPa);
        return peak;
    }

    private static (Vector3 Origin, Vector3 AxisA, Vector3 AxisB, Vector3 AxisT, float SpanA, float SpanB, float Thickness) PlateFrame(CadEntity entity)
    {
        var (min, max) = RigPose.Bounds(entity);
        var size = max - min;
        var thin = new[] { 0, 1, 2 }.OrderBy(axis => Axis(size, axis)).First();
        var axisT = Unit(thin);
        var points = entity.MeshVertices!.Select(vertex => new Vector3(vertex[0], vertex[1], vertex[2])).ToArray();
        var centroid = points.Aggregate(Vector3.Zero, (sum, point) => sum + point) / points.Length;
        var xx = 0f;
        var xy = 0f;
        var yy = 0f;
        var helper = MathF.Abs(axisT.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(axisT, helper));
        var v = Vector3.Cross(axisT, u);
        foreach (var point in points)
        {
            var local = point - centroid;
            var a = Vector3.Dot(local, u);
            var b = Vector3.Dot(local, v);
            xx += a * a;
            xy += a * b;
            yy += b * b;
        }

        var angle = 0.5f * MathF.Atan2(2f * xy, xx - yy);
        var axisA = Vector3.Normalize(u * MathF.Cos(angle) + v * MathF.Sin(angle));
        var axisB = Vector3.Normalize(Vector3.Cross(axisT, axisA));
        var minA = float.MaxValue;
        var maxA = float.MinValue;
        var minB = float.MaxValue;
        var maxB = float.MinValue;
        var minT = float.MaxValue;
        var maxT = float.MinValue;
        foreach (var point in points)
        {
            minA = MathF.Min(minA, Vector3.Dot(point, axisA));
            maxA = MathF.Max(maxA, Vector3.Dot(point, axisA));
            minB = MathF.Min(minB, Vector3.Dot(point, axisB));
            maxB = MathF.Max(maxB, Vector3.Dot(point, axisB));
            minT = MathF.Min(minT, Vector3.Dot(point, axisT));
            maxT = MathF.Max(maxT, Vector3.Dot(point, axisT));
        }

        var origin = axisA * minA + axisB * minB + axisT * ((minT + maxT) * 0.5f);
        return (origin, axisA, axisB, axisT, maxA - minA, maxB - minB, maxT - minT);
    }

    private static Vector3 Reorigin(CadEntity entity, Vector3 axisA, Vector3 axisB, Vector3 axisT)
    {
        var minA = float.MaxValue;
        var minB = float.MaxValue;
        var minT = float.MaxValue;
        var maxT = float.MinValue;
        foreach (var vertex in entity.MeshVertices!)
        {
            var point = new Vector3(vertex[0], vertex[1], vertex[2]);
            minA = MathF.Min(minA, Vector3.Dot(point, axisA));
            minB = MathF.Min(minB, Vector3.Dot(point, axisB));
            minT = MathF.Min(minT, Vector3.Dot(point, axisT));
            maxT = MathF.Max(maxT, Vector3.Dot(point, axisT));
        }

        return axisA * minA + axisB * minB + axisT * ((minT + maxT) * 0.5f);
    }

    private static void AddTriangle(Novolis.Math.Geometry.EditableMesh mesh, Vector3 a, Vector3 b, Vector3 c)
    {
        var i0 = mesh.AddVertex(a);
        var i1 = mesh.AddVertex(b);
        var i2 = mesh.AddVertex(c);
        mesh.AddTriangle(i0, i1, i2);
    }

    private static Vector3 Vertex(CadEntity entity, int index)
    {
        var vertex = entity.MeshVertices![index];
        return new Vector3(vertex[0], vertex[1], vertex[2]);
    }

    private static Vector3 Deflect(
        Vector3 point,
        Vector3 origin,
        Vector3 axisA,
        Vector3 axisB,
        Vector3 axisT,
        (Vector3 Origin, Vector3 AxisA, Vector3 AxisB, Vector3 AxisT, float SpanA, float SpanB, float Thickness) plate,
        float pressure,
        float deform)
    {
        var localA = Math.Clamp(Vector3.Dot(point - origin, axisA), 0f, plate.SpanA);
        var localB = Math.Clamp(Vector3.Dot(point - origin, axisB), 0f, plate.SpanB);
        var sample = PlateStudy.Sample(plate.SpanA, plate.SpanB, plate.Thickness, pressure, localA, localB);
        return point - axisT * sample.DeflectionM * deform;
    }

    private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Subdivide(Vector3 a, Vector3 b, Vector3 c, float maxEdge)
    {
        var ab = Vector3.Distance(a, b);
        var bc = Vector3.Distance(b, c);
        var ca = Vector3.Distance(c, a);
        if (ab <= maxEdge && bc <= maxEdge && ca <= maxEdge)
        {
            yield return (a, b, c);
            yield break;
        }

        if (ab >= bc && ab >= ca)
        {
            var mid = (a + b) * 0.5f;
            foreach (var tri in Subdivide(a, mid, c, maxEdge))
                yield return tri;
            foreach (var tri in Subdivide(mid, b, c, maxEdge))
                yield return tri;
            yield break;
        }

        if (bc >= ca)
        {
            var mid = (b + c) * 0.5f;
            foreach (var tri in Subdivide(a, b, mid, maxEdge))
                yield return tri;
            foreach (var tri in Subdivide(a, mid, c, maxEdge))
                yield return tri;
            yield break;
        }

        var split = (c + a) * 0.5f;
        foreach (var tri in Subdivide(a, b, split, maxEdge))
            yield return tri;
        foreach (var tri in Subdivide(split, b, c, maxEdge))
            yield return tri;
    }

    private static bool NearMesh(CadEntity entity, Vector3 point, float reach)
    {
        var limit = reach * reach;
        foreach (var vertex in entity.MeshVertices!)
        {
            var candidate = new Vector3(vertex[0], vertex[1], vertex[2]);
            if (Vector3.DistanceSquared(candidate, point) <= limit)
                return true;
        }

        var (min, max) = RigPose.Bounds(entity);
        return point.X >= min.X - reach && point.X <= max.X + reach
            && point.Y >= min.Y - reach && point.Y <= max.Y + reach
            && point.Z >= min.Z - reach && point.Z <= max.Z + reach
            && !entity.Name!.Contains("leaf-", StringComparison.OrdinalIgnoreCase);
    }

    private static float Axis(Vector3 value, int axis) => axis == 0 ? value.X : axis == 1 ? value.Y : value.Z;

    private static Vector3 Unit(int axis) => axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
}
