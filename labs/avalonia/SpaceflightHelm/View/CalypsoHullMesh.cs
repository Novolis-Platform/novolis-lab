using System.Globalization;
using System.Numerics;

namespace SpaceflightHelm.View;

/// <summary>
/// Loads CAL-HULL-CAD-001 and recenters it on the craft origin.
/// Manufacturer frame is +X forward, +Y starboard, +Z up; craft +Y is port.
/// </summary>
internal static class CalypsoHullMesh
{
    public static bool TryLoad(out float[] vertices, out int[] indices)
    {
        vertices = [];
        indices = [];
        var path = ResolvePath();
        if (path is null)
            return false;

        var points = new List<Vector3>();
        var faces = new List<int>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4)
                    continue;
                var manufacturer = new Vector3(Parse(parts[1]), Parse(parts[2]), Parse(parts[3]));
                var craft = new Vector3(manufacturer.X, -manufacturer.Y, manufacturer.Z);
                points.Add(CraftFrame.ToModeling(craft));
            }
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4)
                    continue;
                var i0 = Index(parts[1]);
                for (var i = 2; i < parts.Length - 1; i++)
                {
                    faces.Add(i0);
                    faces.Add(Index(parts[i]));
                    faces.Add(Index(parts[i + 1]));
                }
            }
        }

        if (points.Count == 0 || faces.Count == 0)
            return false;

        var min = points[0];
        var max = points[0];
        foreach (var point in points)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        var center = (min + max) * 0.5f;
        vertices = new float[points.Count * 3];
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i] - center;
            vertices[i * 3] = p.X;
            vertices[(i * 3) + 1] = p.Y;
            vertices[(i * 3) + 2] = p.Z;
        }

        indices = faces.ToArray();
        return true;
    }

    private static string? ResolvePath()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "assets", "CAL-HULL-CAD-001.obj");
        if (File.Exists(beside))
            return beside;
        var repo = @"d:\novolis\novolis-lab\labs\avalonia\SpaceflightHelm\assets\CAL-HULL-CAD-001.obj";
        return File.Exists(repo) ? repo : null;
    }

    private static float Parse(string value) =>
        float.Parse(value, CultureInfo.InvariantCulture);

    private static int Index(string token)
    {
        var slash = token.IndexOf('/');
        var text = slash < 0 ? token : token[..slash];
        return int.Parse(text, CultureInfo.InvariantCulture) - 1;
    }
}
