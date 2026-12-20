using Avalonia.Controls;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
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
        Children.Add(_viewport);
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
            _session.Evaluator.NotifyNodeChanged(_scene.CraftRoot);
            _session.Evaluator.NotifyNodeChanged(_scene.Hull);
            _session.Evaluator.NotifyNodeChanged(_scene.PortCollar);
            _session.Evaluator.NotifyNodeChanged(_scene.PortCollarMaterial);
            _session.Evaluator.NotifyNodeChanged(_scene.PortHatch);
            _session.Evaluator.NotifyNodeChanged(_scene.StarboardCollar);
            _session.Evaluator.NotifyNodeChanged(_scene.StarboardHatch);
            _session.Evaluator.NotifyNodeChanged(_scene.PortDockCamera);
            _session.Evaluator.NotifyNodeChanged(_scene.StarboardDockCamera);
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
        }
        catch (Exception)
        {
            // Render failure must not change craft state.
        }
    }
}
