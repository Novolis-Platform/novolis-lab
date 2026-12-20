using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;

namespace SpaceflightHelm.HelmPanel;

internal sealed class AxisSlider : Control
{
    private bool _dragging;
    private bool _following;
    private float _follow;

    public event Action<float>? Changed;
    public event Action? Released;

    public AxisSlider()
    {
        Width = 36;
        Height = 132;
        ClipToBounds = true;
    }

    public float Value { get; private set; }
    public bool IsDragging => _dragging;

    public void Reset()
    {
        _dragging = false;
        _following = false;
        Value = 0;
        InvalidateVisual();
    }

    public void SetFollow(float value)
    {
        if (_dragging)
            return;
        _following = true;
        _follow = Math.Clamp(value, -1f, 1f);
        InvalidateVisual();
    }

    public void ClearFollow()
    {
        if (!_following)
            return;
        _following = false;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        _following = false;
        e.Pointer.Capture(this);
        UpdateFrom(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
            return;
        UpdateFrom(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.Surface), bounds);
        context.DrawRectangle(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), bounds.Deflate(0.5));
        var mid = bounds.Height * 0.5;
        context.DrawLine(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), new Point(4, mid), new Point(bounds.Width - 4, mid));
        var draw = _following ? _follow : Value;
        var y = mid - (draw * (bounds.Height * 0.5 - 10));
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.AccentFill), new Rect(8, y - 6, bounds.Width - 16, 12));
    }

    private void UpdateFrom(Point point)
    {
        var half = Math.Max(8, Bounds.Height * 0.5 - 10);
        Value = (float)Math.Clamp((Bounds.Height * 0.5 - point.Y) / half, -1, 1);
        Changed?.Invoke(Value);
        InvalidateVisual();
    }

    private void EndDrag()
    {
        _dragging = false;
        Value = 0;
        Released?.Invoke();
        Changed?.Invoke(0);
        InvalidateVisual();
    }
}
