using SkiaSharp;

namespace SlamShutAccelerator;

internal static class AccelHud
{
    public static void Draw(SKCanvas canvas, int width, int height, AccelState state)
    {
        using var bar = Paint(new SKColor(8, 12, 16, 210));
        canvas.DrawRect(0, 0, width, 78, bar);
        canvas.DrawRect(0, height - 72, width, 72, bar);

        using var titleFont = Font(22, true);
        using var titlePaint = Text(SKColors.White);
        canvas.DrawText("Slam-shut accelerator", 18, 32, SKTextAlign.Left, titleFont, titlePaint);

        using var gaugeFont = Font(14, false);
        using var gaugePaint = Text(new SKColor(220, 226, 230));
        canvas.DrawText($"Ambient  {state.PressureKPa:0} kPa", 18, 54, SKTextAlign.Left, gaugeFont, gaugePaint);
        using var track = Paint(new SKColor(40, 46, 52));
        using var fill = Paint(state.Armed ? new SKColor(70, 170, 210) : new SKColor(230, 150, 60));
        canvas.DrawRect(168, 44, 210, 12, track);
        canvas.DrawRect(168, 44, 210 * Math.Clamp(state.PressureKPa / AccelSpec.CabinKPa, 0f, 1f), 12, fill);

        using var captionFont = Font(17, false);
        using var captionPaint = Text(SKColors.White);
        DrawWrapped(canvas, Caption(state), 18, height - 46, width - 36, captionFont, captionPaint);
    }

    public static string Caption(AccelState state)
    {
        if (state.Armed)
            return "The thick steel door is held open. Cabin pressure keeps the capsule compressed, the nut on the cocked spring, and the sear on the nut.";
        if (state.Expand < 1f)
            return "Ambient pressure has fallen. The sealed capsule is expanding and pulling the hair trigger.";
        if (state.Pins < 1f)
            return "The trigger is lifting the sear. The nut is starting to turn.";
        if (state.Fire < 1f)
            return "The nut is free. The spring is driving the plunger into the steel door.";
        return "The plunger has pushed the thick steel door shut. Recock after pressure is restored.";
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
                canvas.DrawText(line, x, y + row * 20, SKTextAlign.Left, font, paint);
                line = word;
                row++;
            }
            else
            {
                line = trial;
            }
        }

        if (line.Length > 0)
            canvas.DrawText(line, x, y + row * 20, SKTextAlign.Left, font, paint);
    }

    private static SKPaint Paint(SKColor color) => new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };

    private static SKPaint Text(SKColor color) => new() { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };

    private static SKFont Font(float size, bool bold) =>
        new(SKTypeface.FromFamilyName("Segoe UI", bold ? SKFontStyle.Bold : SKFontStyle.Normal), size);
}
