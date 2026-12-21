using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.View;

internal sealed class HelmViewport : Panel
{
    private readonly SceneSessionService _session;
    private readonly HelmScene _scene;
    private readonly SceneViewportCamera _camera;
    private readonly SceneViewportControl _viewport;
    private readonly Border _hudPlate;
    private readonly TextBlock _hud;
    private HelmCameraMode _cameraMode = HelmCameraMode.Dock;

    public HelmViewport()
    {
        _scene = new HelmScene();
        _session = new SceneSessionService(_scene.Document) { AppId = "spaceflight-helm" };
        _camera = new SceneViewportCamera(_session) { FollowDocumentCamera = false };
        _viewport = new SceneViewportControl(_session, SceneViewportBackendKind.OpenGl, _camera)
        {
            IsHitTestVisible = false,
        };
        _hud = new TextBlock
        {
            FontFamily = GraphicalProfile.MonoFont,
            FontSize = 13,
            IsHitTestVisible = false,
        };
        GraphicalProfileBinding.Bind(_hud, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _hudPlate = new Border
        {
            Padding = new Thickness(12, 6),
            IsHitTestVisible = false,
            Child = _hud,
            IsVisible = false,
        };
        GraphicalProfileBinding.Bind(_hudPlate, Border.BackgroundProperty, GraphicalProfile.SurfaceResourceKey);
        AgentProperties.SetId(_hud, "helm.hud");
        var column = new DockPanel();
        DockPanel.SetDock(_hudPlate, Dock.Top);
        column.Children.Add(_hudPlate);
        column.Children.Add(_viewport);
        Children.Add(column);
        ClipToBounds = true;
        MinHeight = 220;
        AgentProperties.SetId(this, "helm.viewport");
    }

    public string? LastError => _viewport.LastError;

    public void SetCamera(HelmCameraMode mode) => _cameraMode = mode;

    public void Start() => _viewport.Start();

    public void Stop() => _viewport.Stop();

    public void Apply(HelmSnapshot snapshot)
    {
        try
        {
            _scene.Apply(snapshot);
            _scene.PortDockCamera.Visible = _cameraMode != HelmCameraMode.Dock;
            _scene.ForwardCamera.Visible = _cameraMode != HelmCameraMode.Forward;
            _session.Evaluator.NotifyNodeChanged(_scene.CraftRoot);
            _session.Evaluator.NotifyNodeChanged(_scene.Hull);
            _session.Evaluator.NotifyNodeChanged(_scene.PortCollar);
            _session.Evaluator.NotifyNodeChanged(_scene.PortCollarMaterial);
            _session.Evaluator.NotifyNodeChanged(_scene.PortHatch);
            _session.Evaluator.NotifyNodeChanged(_scene.StarboardCollar);
            _session.Evaluator.NotifyNodeChanged(_scene.StarboardHatch);
            _session.Evaluator.NotifyNodeChanged(_scene.PortDockCamera);
            _session.Evaluator.NotifyNodeChanged(_scene.StarboardDockCamera);
            _session.Evaluator.NotifyNodeChanged(_scene.ForwardCamera);
            foreach (var plume in _scene.Plumes)
                _session.Evaluator.NotifyNodeChanged(plume);
            _session.Evaluator.NotifyNodeChanged(_scene.StationRoot);
            _session.Evaluator.NotifyNodeChanged(_scene.StationHull);
            _session.Evaluator.NotifyNodeChanged(_scene.AirlockCollar);
            _session.Evaluator.NotifyNodeChanged(_scene.AirlockMaterial);
            _session.Evaluator.NotifyNodeChanged(_scene.VelocityRoot);
            _session.Evaluator.NotifyNodeChanged(_scene.VelocityArrow);
            _session.Evaluator.NotifyNodeChanged(_scene.InertialRoot);
            HelmScene.CameraPose(snapshot, _cameraMode, out var eye, out var target, out var fovDeg);
            _camera.ApplyFromEyeAndTarget(eye, target, fovDeg);
            _viewport.RequestPresent();
            RefreshHud(snapshot);
        }
        catch (Exception)
        {
            // Render failure must not change craft state.
        }
    }

    private void RefreshHud(HelmSnapshot snapshot)
    {
        if (_cameraMode != HelmCameraMode.Dock || !snapshot.Target.HasTarget)
        {
            _hud.Text = "";
            _hudPlate.IsVisible = false;
            return;
        }

        _hudPlate.IsVisible = true;

        var capture = snapshot.Target.Clamps == HelmClampStatus.Locked
            ? "MATED"
            : snapshot.Target.CaptureReady ? "READY" : "WAIT";
        _hud.Text =
            $"PORT CAM{Environment.NewLine}" +
            $"RANGE    {snapshot.Target.RangeM:0.00} m{Environment.NewLine}" +
            $"CLOSING  {snapshot.Target.ClosingMps:0.00} m/s{Environment.NewLine}" +
            $"LIMIT    {snapshot.Target.CorridorLimitMps:0.00} m/s{Environment.NewLine}" +
            $"CORRIDOR {(snapshot.Target.CorridorOk ? "OK" : "OVERSPEED")}{Environment.NewLine}" +
            $"OFFSET   {snapshot.Target.LateralOffsetM:0.00} m{Environment.NewLine}" +
            $"ALIGN    {snapshot.Target.AlignDeg:0.00} deg{Environment.NewLine}" +
            $"CAPTURE  {capture}{Environment.NewLine}" +
            $"INHIBIT  {HelmDockingTarget.InhibitLabel(snapshot.Target.Inhibit)}";
    }
}
