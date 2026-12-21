using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.HelmPanel;

internal sealed class HelmCameraSelector : Panel
{
    private readonly HelmShipPlan _plan = new();
    private readonly Button _fwd = Mount("FWD");
    private readonly Button _port = Mount("PORT");
    private readonly Button _chase = Mount("CHASE");

    public event Action<HelmCameraMode>? CameraClicked;

    public HelmCameraSelector()
    {
        Height = 118;
        Margin = new Thickness(12, 4, 12, 6);
        AgentProperties.SetId(_fwd, "helm.camFwd", AgentRoleNames.Button);
        AgentProperties.SetId(_port, "helm.camDock", AgentRoleNames.Button);
        AgentProperties.SetId(_chase, "helm.camChase", AgentRoleNames.Button);
        _fwd.Click += (_, _) => CameraClicked?.Invoke(HelmCameraMode.Forward);
        _port.Click += (_, _) => CameraClicked?.Invoke(HelmCameraMode.Dock);
        _chase.Click += (_, _) => CameraClicked?.Invoke(HelmCameraMode.Chase);
        Children.Add(_plan);
        Children.Add(_fwd);
        Children.Add(_port);
        Children.Add(_chase);
        AgentProperties.SetId(this, "helm.cameraSelector");
    }

    public void Apply(HelmCameraMode mode)
    {
        Mark(_fwd, mode == HelmCameraMode.Forward);
        Mark(_port, mode == HelmCameraMode.Dock);
        Mark(_chase, mode == HelmCameraMode.Chase);
        _plan.InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _plan.Measure(availableSize);
        _fwd.Measure(availableSize);
        _port.Measure(availableSize);
        _chase.Measure(availableSize);
        var width = double.IsInfinity(availableSize.Width) ? 640 : availableSize.Width;
        return new Size(width, Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _plan.Arrange(new Rect(finalSize));
        var hull = HelmShipPlan.HullRect(finalSize);
        Place(_fwd, Math.Min(finalSize.Width - 62, hull.Right + 8), hull.Center.Y - 12);
        Place(_port, hull.Center.X + 4, Math.Max(4, hull.Top - 34));
        Place(_chase, Math.Max(4, hull.Left - 70), Math.Max(4, hull.Top - 28));
        return finalSize;
    }

    private static void Place(Button button, double x, double y)
    {
        button.Arrange(new Rect(x, y, 58, 24));
    }

    private static Button Mount(string text) => new()
    {
        Content = text,
        Width = 58,
        Height = 24,
        Padding = new Thickness(4, 0),
        FontSize = 11,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    private static void Mark(Button button, bool active)
    {
        GraphicalProfileBinding.Bind(
            button,
            Button.BackgroundProperty,
            active ? GraphicalProfile.AccentFillResourceKey : GraphicalProfile.SurfaceResourceKey);
        GraphicalProfileBinding.Bind(
            button,
            Button.ForegroundProperty,
            active ? GraphicalProfile.OnAccentFillResourceKey : GraphicalProfile.TextResourceKey);
    }
}
