using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;

namespace SpaceflightHelm.HelmPanel;

internal sealed class StickPad : Control
{
    private bool _dragging;
    private bool _following;
    private float _followX;
    private float _followY;
    private Point _center;
    private Point _knob;

    public event Action<float, float>? Changed;
    public event Action? Released;

    public StickPad()
    {
        Width = 132;
        Height = 132;
        Focusable = false;
        ClipToBounds = true;
    }

    public float X { get; private set; }
    public float Y { get; private set; }
    public bool IsDragging => _dragging;

    public void Reset()
    {
        _dragging = false;
        _following = false;
        X = 0;
        Y = 0;
        InvalidateVisual();
    }

    public void SetFollow(float x, float y)
    {
        if (_dragging)
            return;
        _following = true;
        _followX = Math.Clamp(x, -1f, 1f);
        _followY = Math.Clamp(y, -1f, 1f);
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
        _center = bounds.Center;
        var radius = Math.Min(bounds.Width, bounds.Height) * 0.5 - 8;
        context.FillRectangle(new SolidColorBrush(GraphicalProfile.Surface), bounds);
        context.DrawRectangle(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), bounds.Deflate(0.5));
        context.DrawEllipse(null, new Pen(new SolidColorBrush(GraphicalProfile.Muted), 1), _center, radius, radius);
        context.DrawLine(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), new Point(_center.X, 8), new Point(_center.X, bounds.Height - 8));
        context.DrawLine(new Pen(new SolidColorBrush(GraphicalProfile.Border), 1), new Point(8, _center.Y), new Point(bounds.Width - 8, _center.Y));
        var drawX = _following ? _followX : X;
        var drawY = _following ? _followY : Y;
        _knob = new Point(_center.X + (drawX * radius), _center.Y - (drawY * radius));
        context.DrawEllipse(new SolidColorBrush(GraphicalProfile.AccentFill), null, _knob, 10, 10);
    }

    private void UpdateFrom(Point point)
    {
        var bounds = Bounds;
        var radius = Math.Max(8, Math.Min(bounds.Width, bounds.Height) * 0.5 - 8);
        var dx = (float)((point.X - bounds.Width * 0.5) / radius);
        var dy = (float)(-(point.Y - bounds.Height * 0.5) / radius);
        var mag = MathF.Sqrt((dx * dx) + (dy * dy));
        if (mag > 1f)
        {
            dx /= mag;
            dy /= mag;
        }

        X = dx;
        Y = dy;
        Changed?.Invoke(X, Y);
        InvalidateVisual();
    }

    private void EndDrag()
    {
        if (!_dragging && X == 0 && Y == 0)
            return;
        _dragging = false;
        X = 0;
        Y = 0;
        Released?.Invoke();
        Changed?.Invoke(0, 0);
        InvalidateVisual();
    }
}
