using CalypsoCad.Export;
using CalypsoCad.Session;
using Novolis.Silk;
using System.Drawing;
using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;

namespace CalypsoCad.Viewport;

/// <summary>Silk-path exterior drawable rules + mesh emit (no Raylib).</summary>
internal static class CalypsoExterior
{
    private static readonly Color FallbackSolid = Color.FromArgb(255, 120, 150, 170);
    private static readonly Color AccentCargo = Color.FromArgb(255, 168, 128, 62);
    private static readonly Color OmlCrease = Color.FromArgb(160, 90, 160, 200);

    public static bool IsExteriorDrawable(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is not ("box" or "sphere" or "cylinder" or "cone" or "wedge" or "mesh"))
            return false;
        if (TryGetBoolProp(entity, "exterior") == false)
            return false;
        if (TryGetBoolProp(entity, "interiorOnly") == true)
            return false;
        if (TryGetBoolProp(entity, "exterior") == true)
            return true;
        return IsPreservedExterior(entity);
    }

    public static bool IsPreservedExterior(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (TryGetBoolProp(entity, "exterior") == true)
            return true;
        var name = entity.Name ?? "";
        return name.StartsWith("ext-", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("nacelle-", StringComparison.OrdinalIgnoreCase);
    }

    public static void DrawOne(SilkCadWorld world, CadEntity entity) =>
        DrawEntity(world, entity, cutaway: false, default, default);

    public static void DrawOne(SilkCadWorld world, CadEntity entity, Vector3 cutOrigin, Vector3 cutNormal)
    {
        if (cutNormal.LengthSquared() < 1e-8f)
        {
            DrawOne(world, entity);
            return;
        }

        DrawEntity(world, entity, cutaway: true, cutOrigin, Vector3.Normalize(cutNormal));
    }

    public static void Draw(SilkCadWorld world, CadDocument document)
    {
        foreach (var entity in document.Entities)
        {
            if (IsExteriorDrawable(entity))
                DrawOne(world, entity);
        }
    }

    public static void Draw(SilkCadWorld world, CadDocument document, Vector3 cutOrigin, Vector3 cutNormal)
    {
        cutNormal = Vector3.Normalize(cutNormal);
        foreach (var entity in document.Entities)
        {
            if (IsExteriorDrawable(entity))
                DrawOne(world, entity, cutOrigin, cutNormal);
        }
    }

    /// <summary>Draw all exterior entities as linework; no exterior face is queued.</summary>
    public static void DrawWire(SilkCadWorld world, CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (IsExteriorDrawable(entity))
                DrawWireOne(world, entity);
        }
    }

    /// <summary>Draw exterior linework with the cut plane applied.</summary>
    public static void DrawWire(
        SilkCadWorld world,
        CadDocument document,
        Vector3 cutOrigin,
        Vector3 cutNormal)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(document);
        if (cutNormal.LengthSquared() < 1e-8f)
        {
            DrawWire(world, document);
            return;
        }

        cutNormal = Vector3.Normalize(cutNormal);
        foreach (var entity in document.Entities)
        {
            if (IsExteriorDrawable(entity))
                DrawWireOne(world, entity, cutOrigin, cutNormal);
        }
    }

    public static void DrawWireOne(SilkCadWorld world, CadEntity entity) =>
        DrawWireEntity(world, entity, cutaway: false, default, default);

    public static void DrawWireOne(
        SilkCadWorld world,
        CadEntity entity,
        Vector3 cutOrigin,
        Vector3 cutNormal)
    {
        if (cutNormal.LengthSquared() < 1e-8f)
        {
            DrawWireOne(world, entity);
            return;
        }

        DrawWireEntity(world, entity, cutaway: true, cutOrigin, Vector3.Normalize(cutNormal));
    }

    /// <summary>
    /// OML edge guide only (boundary seams) — never filled hull. Use when HullShell is off
    /// so structure/interiors read as one ship inside a wire silhouette.
    /// </summary>
    public static void DrawOmlWireGuide(SilkCadWorld world, CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (!string.Equals(entity.Kind, "mesh", StringComparison.OrdinalIgnoreCase))
                continue;
            var name = entity.Name ?? "";
            if (!name.StartsWith("ext-oml", StringComparison.OrdinalIgnoreCase))
                continue;

            var mesh = CadSolidTessellator.TryTessellate(entity);
            if (mesh is null)
                continue;

            foreach (var (i0, i1) in CollectBoundaryEdges(mesh.Indices))
                world.DrawLine(mesh.Vertices[i0], mesh.Vertices[i1], OmlCrease);
        }
    }

    private static void DrawEntity(
        SilkCadWorld world, CadEntity entity, bool cutaway, Vector3 cutOrigin, Vector3 cutNormal)
    {
        var color = ResolveColor(entity);
        switch (entity.Kind.ToLowerInvariant())
        {
            case "box" when entity.Points is { Count: >= 2 }:
            {
                var c = SvgCoords.FromArray(entity.Points[0]);
                var he = SvgCoords.FromArray(entity.Points[1]);
                if (cutaway && Culled(c, cutOrigin, cutNormal))
                    return;
                world.DrawCube(c, MathF.Abs(he.X) * 2f, MathF.Abs(he.Y) * 2f, MathF.Abs(he.Z) * 2f, color);
                break;
            }
            case "sphere" when entity.Center is not null:
            {
                var center = new Vector3(entity.Center[0], entity.Center[1], entity.Center[2]);
                if (cutaway && Culled(center, cutOrigin, cutNormal))
                    return;
                world.DrawSphere(center, entity.Radius, color);
                break;
            }
            case "mesh":
            case "cone":
            case "wedge":
            case "cylinder":
            {
                var mesh = CadSolidTessellator.TryTessellate(entity);
                if (mesh is null)
                    return;
                var edge = Color.FromArgb(255,
                    System.Math.Clamp(color.R - 40, 0, 255),
                    System.Math.Clamp(color.G - 40, 0, 255),
                    System.Math.Clamp(color.B - 40, 0, 255));
                // Boundary edges only — full triangle soup reads as a crushed wireframe.
                var boundary = CollectBoundaryEdges(mesh.Indices);
                for (var i = 0; i < mesh.Indices.Count; i += 3)
                {
                    var a = mesh.Vertices[mesh.Indices[i]];
                    var b = mesh.Vertices[mesh.Indices[i + 1]];
                    var c = mesh.Vertices[mesh.Indices[i + 2]];
                    if (cutaway)
                    {
                        if (Culled(a, cutOrigin, cutNormal)
                            && Culled(b, cutOrigin, cutNormal)
                            && Culled(c, cutOrigin, cutNormal))
                            continue;
                    }

                    world.DrawTriangle(a, b, c, color);
                }

                foreach (var (i0, i1) in boundary)
                {
                    var a = mesh.Vertices[i0];
                    var b = mesh.Vertices[i1];
                    if (cutaway && Culled(a, cutOrigin, cutNormal) && Culled(b, cutOrigin, cutNormal))
                        continue;
                    world.DrawLine(a, b, edge);
                }

                break;
            }
        }
    }

    private static void DrawWireEntity(
        SilkCadWorld world, CadEntity entity, bool cutaway, Vector3 cutOrigin, Vector3 cutNormal)
    {
        var color = ResolveColor(entity);
        var edge = Color.FromArgb(
            255,
            Math.Clamp(color.R - 24, 0, 255),
            Math.Clamp(color.G - 24, 0, 255),
            Math.Clamp(color.B - 24, 0, 255));

        switch (entity.Kind.ToLowerInvariant())
        {
            case "box" when entity.Points is { Count: >= 2 }:
            {
                var c = SvgCoords.FromArray(entity.Points[0]);
                var he = SvgCoords.FromArray(entity.Points[1]);
                if (cutaway && Culled(c, cutOrigin, cutNormal))
                    return;
                world.DrawCubeWiresV(c,
                    new Vector3(MathF.Abs(he.X) * 2f, MathF.Abs(he.Y) * 2f, MathF.Abs(he.Z) * 2f),
                    edge);
                break;
            }
            case "sphere" when entity.Center is not null:
            {
                var center = new Vector3(entity.Center[0], entity.Center[1], entity.Center[2]);
                if (cutaway && Culled(center, cutOrigin, cutNormal))
                    return;
                DrawSphereWire(world, center, entity.Radius, edge, cutaway, cutOrigin, cutNormal);
                break;
            }
            case "mesh":
            case "cone":
            case "wedge":
            case "cylinder":
            {
                var mesh = CadSolidTessellator.TryTessellate(entity);
                if (mesh is null)
                    return;

                foreach (var (i0, i1) in CollectAllEdges(mesh.Indices))
                {
                    var a = mesh.Vertices[i0];
                    var b = mesh.Vertices[i1];
                    if (cutaway && Culled(a, cutOrigin, cutNormal) && Culled(b, cutOrigin, cutNormal))
                        continue;
                    world.DrawLine(a, b, edge);
                }

                break;
            }
        }
    }

    private static void DrawSphereWire(
        SilkCadWorld world,
        Vector3 center,
        float radius,
        Color color,
        bool cutaway,
        Vector3 cutOrigin,
        Vector3 cutNormal)
    {
        const int slices = 16;
        const int latitudeRings = 6;
        for (var lat = 1; lat < latitudeRings; lat++)
        {
            var phi = -MathF.PI * 0.5f + MathF.PI * lat / latitudeRings;
            var y = MathF.Sin(phi) * radius;
            var r = MathF.Cos(phi) * radius;
            for (var i = 0; i < slices; i++)
            {
                var a0 = MathF.Tau * i / slices;
                var a1 = MathF.Tau * (i + 1) / slices;
                DrawSphereSegment(
                    world,
                    center + new Vector3(MathF.Cos(a0) * r, y, MathF.Sin(a0) * r),
                    center + new Vector3(MathF.Cos(a1) * r, y, MathF.Sin(a1) * r),
                    color, cutaway, cutOrigin, cutNormal);
            }
        }

        for (var i = 0; i < slices; i++)
        {
            var theta = MathF.Tau * i / slices;
            for (var lat = 0; lat < latitudeRings; lat++)
            {
                var phi0 = -MathF.PI * 0.5f + MathF.PI * lat / latitudeRings;
                var phi1 = -MathF.PI * 0.5f + MathF.PI * (lat + 1) / latitudeRings;
                DrawSphereSegment(
                    world,
                    center + new Vector3(MathF.Cos(phi0) * MathF.Cos(theta) * radius,
                        MathF.Sin(phi0) * radius,
                        MathF.Cos(phi0) * MathF.Sin(theta) * radius),
                    center + new Vector3(MathF.Cos(phi1) * MathF.Cos(theta) * radius,
                        MathF.Sin(phi1) * radius,
                        MathF.Cos(phi1) * MathF.Sin(theta) * radius),
                    color, cutaway, cutOrigin, cutNormal);
            }
        }
    }

    private static void DrawSphereSegment(
        SilkCadWorld world,
        Vector3 a,
        Vector3 b,
        Color color,
        bool cutaway,
        Vector3 cutOrigin,
        Vector3 cutNormal)
    {
        if (cutaway && Culled(a, cutOrigin, cutNormal) && Culled(b, cutOrigin, cutNormal))
            return;
        world.DrawLine(a, b, color);
    }

    private static bool Culled(Vector3 p, Vector3 cutOrigin, Vector3 cutNormal) =>
        Vector3.Dot(p - cutOrigin, cutNormal) > 0f;

    /// <summary>Edges used by exactly one triangle (silhouette / plate seams).</summary>
    private static List<(int A, int B)> CollectBoundaryEdges(IReadOnlyList<int> indices)
    {
        var counts = new Dictionary<(int, int), int>();
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            void Edge(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                counts[key] = counts.TryGetValue(key, out var n) ? n + 1 : 1;
            }

            Edge(indices[i], indices[i + 1]);
            Edge(indices[i + 1], indices[i + 2]);
            Edge(indices[i + 2], indices[i]);
        }

        return counts.Where(kv => kv.Value == 1).Select(kv => kv.Key).ToList();
    }

    private static List<(int A, int B)> CollectAllEdges(IReadOnlyList<int> indices)
    {
        var edges = new HashSet<(int A, int B)>();
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            Add(indices[i], indices[i + 1]);
            Add(indices[i + 1], indices[i + 2]);
            Add(indices[i + 2], indices[i]);
        }

        return edges.ToList();

        void Add(int a, int b) => edges.Add(a < b ? (a, b) : (b, a));
    }

    private static Color ResolveColor(CadEntity entity)
    {
        if (entity.Name?.StartsWith("C40", StringComparison.OrdinalIgnoreCase) == true)
            return AccentCargo;
        if (entity.Color is { Length: >= 3 } rgb)
        {
            return Color.FromArgb(
                255,
                (int)(System.Math.Clamp(rgb[0], 0f, 1f) * 255),
                (int)(System.Math.Clamp(rgb[1], 0f, 1f) * 255),
                (int)(System.Math.Clamp(rgb[2], 0f, 1f) * 255));
        }

        return FallbackSolid;
    }

    private static bool? TryGetBoolProp(CadEntity entity, string key)
    {
        if (entity.Properties is null || !entity.Properties.TryGetValue(key, out var el))
            return null;
        return el.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(el.GetString(), out var b) => b,
            _ => null,
        };
    }
}
