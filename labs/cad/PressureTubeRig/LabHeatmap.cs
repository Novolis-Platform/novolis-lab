using SkiaSharp;

namespace PressureTubeRig;

internal static class LabHeatmap
{
    public static IReadOnlyList<string> Write(string outDir, LabResult lab)
    {
        Directory.CreateDirectory(outDir);
        var written = new List<string>();
        foreach (var tube in lab.Tubes)
        {
            written.Add(WriteGas(Path.Combine(outDir, tube.Id + "-gas-heatmap.png"), tube));
            written.Add(WriteForce(Path.Combine(outDir, tube.Id + "-force-heatmap.png"), tube));
        }

        return written;
    }

    private static string WriteGas(string path, TubeRun tube)
    {
        const int width = 960;
        const int height = 280;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(18, 20, 24));
        var samples = tube.Decompression.Samples.Concat(tube.Hold.Samples).ToArray();
        var rows = new[]
        {
            samples.Select(sample => sample.AftPa).ToArray(),
            samples.Select(sample => sample.CabinPa).ToArray(),
            samples.Select(sample => sample.LeakKgS).ToArray(),
            samples.Select(sample => sample.OpeningKgS).ToArray(),
        };
        var labels = new[] { "Fault kPa", "Protected kPa", "Leak kg/s", "Opening kg/s" };
        DrawRows(canvas, width, height, rows, labels, pressureRows: 2);
        DrawTitle(canvas, tube.Id + " gas movement");
        Save(bitmap, path);
        return path;
    }

    private static string WriteForce(string path, TubeRun tube)
    {
        const int width = 640;
        const int height = 480;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(18, 20, 24));
        var pressure = (float)Math.Max(tube.Decompression.PeakVacuumDeltaPa, tube.Overpressure.PeakOverpressureDeltaPa);
        var spanA = tube.Id == "iris" ? 1.50f : tube.Id == "sliding" ? 2.005f : 1.980f;
        var spanB = tube.Id == "iris" ? 0.378f : tube.Id == "sliding" ? 0.620f : 1.080f;
        var thickness = tube.Id == "iris" ? 0.0125f : tube.Id == "sliding" ? RigSpec.SlidingLeafT : RigSpec.SlamLeafT;
        const int nx = 48;
        const int ny = 36;
        var maxStress = 0.1f;
        var stress = new float[nx, ny];
        for (var ix = 0; ix < nx; ix++)
        for (var iy = 0; iy < ny; iy++)
        {
            var sample = PlateStudy.Sample(spanA, spanB, thickness, Math.Max(pressure, 1f), spanA * ix / (nx - 1), spanB * iy / (ny - 1));
            stress[ix, iy] = sample.StressMPa;
            maxStress = Math.Max(maxStress, sample.StressMPa);
        }

        var left = 48;
        var top = 48;
        var cellW = (width - 80) / (float)nx;
        var cellH = (height - 90) / (float)ny;
        for (var ix = 0; ix < nx; ix++)
        for (var iy = 0; iy < ny; iy++)
        {
            using var paint = new SKPaint { Color = Heat(stress[ix, iy] / maxStress), Style = SKPaintStyle.Fill };
            canvas.DrawRect(left + ix * cellW, top + (ny - 1 - iy) * cellH, cellW + 0.5f, cellH + 0.5f, paint);
        }

        DrawTitle(canvas, $"{tube.Id} leaf force  peak ΔP {pressure / 1000f:0.00} kPa  peak σ {maxStress:0.00} MPa");
        Save(bitmap, path);
        return path;
    }

    private static void DrawRows(SKCanvas canvas, int width, int height, double[][] rows, string[] labels, int pressureRows)
    {
        var left = 120;
        var top = 40;
        var rowH = (height - 56) / rows.Length;
        using var font = new SKFont(SKTypeface.FromFamilyName("Segoe UI"), 14);
        using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        for (var r = 0; r < rows.Length; r++)
        {
            canvas.DrawText(labels[r], 8, top + r * rowH + rowH * 0.62f, SKTextAlign.Left, font, text);
            var values = rows[r];
            var scale = r < pressureRows ? 101325.0 : Math.Max(1e-9, values.Max(Math.Abs));
            var cellW = (width - left - 16) / (float)Math.Max(1, values.Length);
            for (var i = 0; i < values.Length; i++)
            {
                var t = (float)Math.Clamp(Math.Abs(values[i]) / scale, 0.0, 1.0);
                using var paint = new SKPaint { Color = Heat(t), Style = SKPaintStyle.Fill };
                canvas.DrawRect(left + i * cellW, top + r * rowH + 4, cellW + 0.4f, rowH - 8, paint);
            }
        }
    }

    private static void DrawTitle(SKCanvas canvas, string title)
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Segoe UI"), 16);
        using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText(title, 12, 24, SKTextAlign.Left, font, text);
    }

    private static SKColor Heat(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        if (t < 0.5f)
        {
            var u = t / 0.5f;
            return new SKColor((byte)(20 + 40 * u), (byte)(40 + 140 * u), (byte)(90 + 80 * u));
        }

        var v = (t - 0.5f) / 0.5f;
        return new SKColor((byte)(60 + 195 * v), (byte)(180 - 80 * v), (byte)(170 - 140 * v));
    }

    private static void Save(SKBitmap bitmap, string path)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        using var stream = File.Open(path, FileMode.Create, FileAccess.Write);
        data.SaveTo(stream);
    }
}
