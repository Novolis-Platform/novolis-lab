using SkiaSharp;

namespace PressureTubeRig;

internal static class RigHud
{
    public static void Draw(
        SKCanvas canvas,
        int width,
        int height,
        string title,
        string caption,
        float leftKPa,
        float rightKPa,
        string leftLabel,
        string rightLabel,
        string? forceLine,
        float forceFill)
    {
        using var bar = Paint(new SKColor(8, 12, 16, 210));
        canvas.DrawRect(0, 0, width, 54, bar);
        canvas.DrawRect(0, height - 78, width, 78, bar);

        using var titleFont = Font(22, true);
        using var titlePaint = Text(SKColors.White);
        canvas.DrawText(title, 18, 34, SKTextAlign.Left, titleFont, titlePaint);

        Gauge(canvas, 18, 68, 210, leftLabel, leftKPa, new SKColor(70, 170, 210));
        Gauge(canvas, 18, 128, 210, rightLabel, rightKPa, new SKColor(230, 150, 60));

        if (!string.IsNullOrWhiteSpace(forceLine))
        {
            using var forceFont = Font(18, true);
            using var forcePaint = Text(new SKColor(255, 220, 120));
            canvas.DrawText(forceLine, 18, 196, SKTextAlign.Left, forceFont, forcePaint);
            using var track = Paint(new SKColor(40, 46, 52));
            using var fill = Paint(Heat(forceFill));
            canvas.DrawRect(18, 206, 210, 12, track);
            canvas.DrawRect(18, 206, 210 * Math.Clamp(forceFill, 0f, 1f), 12, fill);
        }

        using var captionFont = Font(18, false);
        using var captionPaint = Text(SKColors.White);
        DrawWrapped(canvas, caption, 18, height - 48, width - 36, captionFont, captionPaint);
    }

    public static void ForceArrows(SKCanvas canvas, int width, int height, float fill)
    {
        fill = Math.Clamp(fill, 0f, 1f);
        if (fill <= 0.02f)
            return;

        var cx = width * 0.50f;
        var cy = height * 0.50f;
        var length = 36f + 70f * fill;
        using var paint = new SKPaint
        {
            Color = Heat(fill),
            StrokeWidth = 5,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
        };
        for (var i = 0; i < 8; i++)
        {
            var angle = i * MathF.PI / 4f;
            var x0 = cx + MathF.Cos(angle) * (118f + length);
            var y0 = cy + MathF.Sin(angle) * (118f + length);
            var x1 = cx + MathF.Cos(angle) * 118f;
            var y1 = cy + MathF.Sin(angle) * 118f;
            canvas.DrawLine(x0, y0, x1, y1, paint);
            var hx = x1 - MathF.Cos(angle) * 12f;
            var hy = y1 - MathF.Sin(angle) * 12f;
            canvas.DrawLine(x1, y1, hx + MathF.Cos(angle + 2.4f) * 10f, hy + MathF.Sin(angle + 2.4f) * 10f, paint);
            canvas.DrawLine(x1, y1, hx + MathF.Cos(angle - 2.4f) * 10f, hy + MathF.Sin(angle - 2.4f) * 10f, paint);
        }
    }

    private static void Gauge(SKCanvas canvas, float x, float y, float width, string label, float kPa, SKColor color)
    {
        using var labelFont = Font(14, false);
        using var labelPaint = Text(new SKColor(220, 226, 230));
        canvas.DrawText($"{label}  {kPa:0} kPa", x, y, SKTextAlign.Left, labelFont, labelPaint);
        using var track = Paint(new SKColor(40, 46, 52));
        using var fill = Paint(color);
        canvas.DrawRect(x, y + 8, width, 12, track);
        canvas.DrawRect(x, y + 8, width * Math.Clamp(kPa / RigSpec.OverpressureKPa, 0f, 1f), 12, fill);
    }

    private static void DrawWrapped(SKCanvas canvas, string text, float x, float y, float maxWidth, SKFont font, SKPaint paint)
    {
        var words = text.Split(' ');
        var line = "";
        var row = 0;
        foreach (var word in words)
        {
            var trial = string.IsNullOrEmpty(line) ? word : line + " " + word;
            if (font.MeasureText(trial) > maxWidth && line.Length > 0)
            {
                canvas.DrawText(line, x, y + row * 22, SKTextAlign.Left, font, paint);
                line = word;
                row++;
            }
            else
            {
                line = trial;
            }
        }

        if (line.Length > 0)
            canvas.DrawText(line, x, y + row * 22, SKTextAlign.Left, font, paint);
    }

    private static SKPaint Paint(SKColor color) => new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };

    private static SKPaint Text(SKColor color) => new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };

    private static SKFont Font(float size, bool bold) =>
        new(SKTypeface.FromFamilyName("Segoe UI", bold ? SKFontStyle.Bold : SKFontStyle.Normal), size);

    private static SKColor Heat(float fill)
    {
        var rgb = RigPose.HeatColor(fill);
        return new SKColor((byte)(rgb[0] * 255), (byte)(rgb[1] * 255), (byte)(rgb[2] * 255));
    }
}
