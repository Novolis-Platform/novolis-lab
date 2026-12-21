using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;

namespace SpaceflightHelm.HelmPanel;

internal sealed class HelmShipPlan : Control
{
    public static Rect HullRect(Size size)
    {
        var width = Math.Min(420, Math.Max(260, size.Width - 160));
        var height = 46;
        var left = (size.Width - width) * 0.52;
        var top = (size.Height - height) * 0.62;
        return new Rect(left, top, width, height);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(GraphicalProfile.RaisedBrush, bounds);
        var hull = HullRect(Bounds.Size);
        var pen = new Pen(GraphicalProfile.AccentBrush, 1.3);
        context.DrawRectangle(null, pen, hull, 8, 8);

        var bow = new Point(hull.Right, hull.Center.Y);
        context.DrawLine(pen, bow, new Point(Math.Min(bounds.Width - 10, hull.Right + 16), hull.Center.Y));

        const double collarW = 28;
        const double collarH = 10;
        var portCollar = new Rect(hull.Center.X + 8, hull.Top - collarH, collarW, collarH);
        var stbdCollar = new Rect(hull.Center.X + 8, hull.Bottom, collarW, collarH);
        context.DrawRectangle(null, pen, portCollar, 2, 2);
        context.DrawRectangle(null, new Pen(GraphicalProfile.MutedBrush, 1.1), stbdCollar, 2, 2);

        DrawMount(context, new Point(hull.Right - 18, hull.Center.Y));
        DrawMount(context, new Point(portCollar.Center.X, portCollar.Top + 2));
        DrawMount(context, new Point(hull.Left + 36, hull.Top - 8));

        DrawCaption(context, "AFT", new Point(hull.Left + 6, hull.Bottom + 4));
        DrawCaption(context, "STBD", new Point(stbdCollar.Right + 6, stbdCollar.Top - 2));
    }

    private static void DrawMount(DrawingContext context, Point at)
    {
        context.DrawEllipse(GraphicalProfile.AccentBrush, null, at, 3.2, 3.2);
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
