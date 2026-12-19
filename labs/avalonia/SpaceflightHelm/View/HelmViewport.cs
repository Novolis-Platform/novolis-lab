using Avalonia.Controls;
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
    private bool _chase;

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
    }

    public string? LastError => _viewport.LastError;

    public void SetChase(bool chase) => _chase = chase;

    public void Start() => _viewport.Start();

    public void Stop() => _viewport.Stop();

    public void Apply(HelmSnapshot snapshot)
    {
        try
        {
            _scene.Apply(snapshot);
            _session.Evaluator.NotifyNodeChanged(_scene.CraftRoot);
            HelmScene.CameraPose(snapshot, _chase, out var eye, out var target);
            _camera.ApplyFromEyeAndTarget(eye, target, 60f);
            _viewport.RequestPresent();
        }
        catch (Exception)
        {
            // Render failure must not change craft state.
        }
    }
}
