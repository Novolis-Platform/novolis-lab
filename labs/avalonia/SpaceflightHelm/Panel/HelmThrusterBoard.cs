using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.HelmPanel;

internal sealed class HelmThrusterBoard : Control
{
    private HelmThrusterSample[] _samples = [];

    public HelmThrusterBoard()
    {
        Width = 312;
        Height = 176;
        ClipToBounds = true;
    }

    public void Apply(HelmThrusterSample[] samples)
    {
        _samples = samples ?? [];
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(GraphicalProfile.RaisedBrush, bounds);

        var cx = bounds.Width * 0.50;
        var cy = bounds.Height * 0.54;
        var scale = Math.Min((bounds.Width - 36) / 72.0, (bounds.Height - 36) / 28.0);
        var hull = new Rect(cx - 32 * scale, cy - 10 * scale, 64 * scale, 20 * scale);
        context.DrawRectangle(null, new Pen(GraphicalProfile.AccentBrush, 1.3), hull, 7, 7);
        context.DrawLine(
            new Pen(GraphicalProfile.MutedBrush, 1),
            new Point(hull.Right, cy),
            new Point(Math.Min(bounds.Width - 8, hull.Right + 12), cy));
        DrawCaption(context, "AFT", new Point(hull.Left + 4, hull.Bottom + 2));
        DrawCaption(context, "FWD", new Point(hull.Right - 22, hull.Bottom + 2));
        DrawCaption(context, "PORT", new Point(cx - 12, hull.Top - 12));

        var craft = HelmDartDefinition.Instance.Thrusters;
        for (var i = 0; i < craft.Count; i++)
        {
            var def = craft[i];
            var fraction = i < _samples.Length ? _samples[i].Fraction : 0;
            var saturated = i < _samples.Length && _samples[i].Saturated;
            var nozzle = new Point(cx + def.PositionBody.X * scale, cy - def.PositionBody.Y * scale);
            DrawNozzle(context, nozzle, def, fraction, saturated);
        }

        var firing = 0;
        foreach (var sample in _samples)
        {
            if (sample.Fraction >= 0.02)
                firing++;
        }

        var caption = new FormattedText(
            firing == 0 ? "RCS IDLE" : $"RCS  {firing} FIRING",
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(GraphicalProfile.MonoFont.Name),
            11,
            GraphicalProfile.MutedBrush);
        context.DrawText(caption, new Point(8, 6));
    }

    private static void DrawNozzle(
        DrawingContext context,
        Point nozzle,
        ThrusterDefinition def,
        double fraction,
        bool saturated)
    {
        var idle = GraphicalProfile.MutedBrush;
        context.DrawEllipse(idle, null, nozzle, 2.6, 2.6);
        if (fraction < 0.02)
            return;

        var amount = Math.Clamp(fraction, 0, 1);
        var exhaustX = -def.ForceDirectionBody.X;
        var exhaustY = def.ForceDirectionBody.Y;
        var length = 12 + (38 * amount);
        var width = 4.0 + (8.5 * amount);
        if (Math.Abs(def.ForceDirectionBody.Z) > 0.7f)
        {
            exhaustX = 0;
            exhaustY = def.ForceDirectionBody.Z > 0 ? -1 : 1;
            length *= 0.78;
            var ring = 4.5 + (7.0 * amount);
            var core = saturated ? GraphicalProfile.Warning : GraphicalProfile.Accent;
            context.DrawEllipse(
                null,
                new Pen(new SolidColorBrush(Color.FromArgb((byte)(90 + 150 * amount), core.R, core.G, core.B)), 1.6),
                nozzle,
                ring,
                ring);
        }

        var tip = new Point(nozzle.X + exhaustX * length, nozzle.Y + exhaustY * length);
        DrawFlame(context, nozzle, tip, exhaustX, exhaustY, width, amount, saturated, inner: false);
        var coreTip = new Point(
            nozzle.X + exhaustX * length * 0.55,
            nozzle.Y + exhaustY * length * 0.55);
        DrawFlame(context, nozzle, coreTip, exhaustX, exhaustY, width * 0.45, amount, saturated, inner: true);

        var label = new FormattedText(
            $"{amount * 100:0}%",
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(GraphicalProfile.MonoFont.Name),
            10,
            GraphicalProfile.TextBrush);
        context.DrawText(label, new Point(tip.X + 3, tip.Y - 7));
    }

    private static void DrawFlame(
        DrawingContext context,
        Point nozzle,
        Point tip,
        double exhaustX,
        double exhaustY,
        double width,
        double amount,
        bool saturated,
        bool inner)
    {
        var nx = -exhaustY;
        var ny = exhaustX;
        var left = new Point(nozzle.X + nx * width, nozzle.Y + ny * width);
        var right = new Point(nozzle.X - nx * width, nozzle.Y - ny * width);
        var core = saturated ? GraphicalProfile.Warning : GraphicalProfile.Accent;
        var fade = Color.FromArgb(inner ? (byte)40 : (byte)16, core.R, core.G, core.B);
        var mid = Color.FromArgb((byte)(inner ? 220 : 80 + 140 * amount), core.R, core.G, core.B);
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(nozzle, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(tip, RelativeUnit.Absolute),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(inner ? 240 : 170 + 80 * amount), core.R, core.G, core.B), 0),
                new GradientStop(mid, inner ? 0.55 : 0.42),
                new GradientStop(fade, 1),
            },
        };
        var geometry = new StreamGeometry();
        using (var geo = geometry.Open())
        {
            geo.BeginFigure(left, true);
            geo.LineTo(tip);
            geo.LineTo(right);
            geo.EndFigure(true);
        }

        context.DrawGeometry(brush, null, geometry);
    }

    private static void DrawCaption(DrawingContext context, string text, Point at)
    {
        var caption = new FormattedText(
            text,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(GraphicalProfile.MonoFont.Name),
            9,
            GraphicalProfile.MutedBrush);
        context.DrawText(caption, at);
    }
}
