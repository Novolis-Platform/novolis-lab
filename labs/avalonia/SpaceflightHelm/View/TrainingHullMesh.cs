using System.Numerics;
using System.Text.Json;


namespace SpaceflightHelm.View;

/// <summary>Simulation mesh from the selected manufacturer faces, normalized to the lock envelope.</summary>
internal static class TrainingHullMesh
{
    public static void Load(out float[] vertices, out int[] indices)
    {
        var hullPath = Environment.GetEnvironmentVariable("NOVOLIS_HELM_HULL");
        var layoutPath = Environment.GetEnvironmentVariable("NOVOLIS_HELM_LAYOUT");
        if (hullPath is null && layoutPath is null)
        {
            // Neutral training envelope in modelling axes.
            vertices = [-30,-5,-9, 30,-5,-9, 30,5,-9, -30,5,-9,
                        -30,-5,9, 30,-5,9, 30,5,9, -30,5,9];
            indices = [0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,
                       2,3,7,2,7,6,0,4,7,0,7,3,1,2,6,1,6,5];
            return;
        }
        if (hullPath is null || layoutPath is null)
            throw new InvalidDataException("Set both NOVOLIS_HELM_HULL and NOVOLIS_HELM_LAYOUT.");
        using var hull = JsonDocument.Parse(File.ReadAllBytes(hullPath));
        using var arrangement = JsonDocument.Parse(File.ReadAllBytes(layoutPath));
        var dimensions = arrangement.RootElement.GetProperty("envelope");
        var source = hull.RootElement.GetProperty("points").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetString()!,
                p => new Vector3(p.GetProperty("x").GetSingle(), p.GetProperty("y").GetSingle(), p.GetProperty("z").GetSingle()));
        var points = new List<Vector3>();
        var faces = new List<int>();
        var lookup = new Dictionary<string, int>();
        int Vertex(JsonElement value)
        {
            var id = value.GetString()!;
            if (lookup.TryGetValue(id, out var index))
                return index;
            lookup[id] = points.Count;
            points.Add(source[id]);
            return points.Count - 1;
        }

        foreach (var face in hull.RootElement.GetProperty("faces").EnumerateArray())
        {
            if (face.GetProperty("shell").GetString() != "OML")
                continue;
            var ring = face.GetProperty("verts").EnumerateArray().Select(Vertex).ToArray();
            for (var i = 2; i < ring.Length; i++)
                faces.AddRange([ring[0], ring[i - 1], ring[i]]);
        }
        if (faces.Count == 0)
            throw new InvalidDataException("Selected hull has no OML faces.");

        var min = points[0];
        var max = points[0];
        foreach (var point in points)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        var center = (min + max) * 0.5f;
        var span = max - min;
        if (span.X <= 0 || span.Y <= 0 || span.Z <= 0)
            throw new InvalidDataException("Degenerate manufacturer hull.");
        var scale = new Vector3(dimensions.GetProperty("LOA").GetSingle(),
            -dimensions.GetProperty("BEAM").GetSingle(), dimensions.GetProperty("OAH").GetSingle()) / span;
        vertices = new float[points.Count * 3];
        for (var i = 0; i < points.Count; i++)
        {
            var p = CraftFrame.ToModeling((points[i] - center) * scale);
            vertices[i * 3] = p.X;
            vertices[(i * 3) + 1] = p.Y;
            vertices[(i * 3) + 2] = p.Z;
        }

        indices = faces.ToArray();

    }
}
