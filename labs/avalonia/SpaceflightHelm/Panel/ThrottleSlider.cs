using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;

namespace SpaceflightHelm.HelmPanel;

internal sealed class ThrottleSlider : Control
{
    public event Action<double>? Changed;

    public ThrottleSlider()
    {
        Width = 36;
        Height = 132;
        ClipToBounds = true;
    }

    public double Value { get; private set; }

    public void SetValue(double value)
    {
        Value = Math.Clamp(value, 0, 1);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        e.Pointer.Capture(this);
        UpdateFrom(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            UpdateFrom(e.GetPosition(this));
            e.Handled = true;
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.Surface), bounds);
        context.DrawRectangle(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), bounds.Deflate(0.5));
        var fillHeight = Value * (bounds.Height - 8);
        context.FillRectangle(
            new SolidColorBrush(GraphicalProfile.AccentFill),
            new Rect(8, bounds.Height - 4 - fillHeight, bounds.Width - 16, fillHeight));
    }

    private void UpdateFrom(Point point)
    {
        Value = Math.Clamp(1.0 - (point.Y / Math.Max(1, Bounds.Height)), 0, 1);
        Changed?.Invoke(Value);
        InvalidateVisual();
    }
}
