using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.HelmPanel;

internal sealed class HelmCommandBar : WrapPanel
{
    private readonly Button _scenarioDock = Choice("DOCKING");
    private readonly Button _scenarioFree = Choice("FREE");
    private readonly Button _massEmpty = Choice("EMPTY");
    private readonly Button _massLoaded = Choice("LOADED");
    private readonly Button _massAsym = Choice("ASYM");
    private readonly Button _collarLock = Choice("LOCK");
    private readonly Button _collarUnlock = Choice("UNLOCK");
    private readonly Button _pause = Choice("PAUSE");
    private readonly Button _resume = Choice("RESUME");
    private readonly Button _reset = Choice("RESET DRILL");

    public ToggleButton SasRot { get; } = new() { Content = "ROT" };
    public ToggleButton SasTrans { get; } = new() { Content = "TRANS" };

    public event Action? PauseClicked;
    public event Action? ResumeClicked;
    public event Action? ResetClicked;
    public event Action<HelmScenarioKind>? ScenarioClicked;
    public event Action<HelmMassKind>? MassClicked;
    public event Action? LockClicked;
    public event Action? UnlockClicked;

    public HelmCommandBar()
    {
        Orientation = Orientation.Horizontal;
        AgentProperties.SetId(SasRot, "helm.sasRot", AgentRoleNames.Toggle);
        AgentProperties.SetId(SasTrans, "helm.sasTrans", AgentRoleNames.Toggle);
        AgentProperties.SetId(_scenarioDock, "helm.scenarioDock", AgentRoleNames.Button);
        AgentProperties.SetId(_scenarioFree, "helm.scenarioFree", AgentRoleNames.Button);
        AgentProperties.SetId(_massEmpty, "helm.massEmpty", AgentRoleNames.Button);
        AgentProperties.SetId(_massLoaded, "helm.massLoaded", AgentRoleNames.Button);
        AgentProperties.SetId(_massAsym, "helm.massAsym", AgentRoleNames.Button);
        AgentProperties.SetId(_collarLock, "helm.collarLock", AgentRoleNames.Button);
        AgentProperties.SetId(_collarUnlock, "helm.collarUnlock", AgentRoleNames.Button);
        AgentProperties.SetId(_pause, "helm.pause", AgentRoleNames.Button);
        AgentProperties.SetId(_resume, "helm.resume", AgentRoleNames.Button);
        AgentProperties.SetId(_reset, "helm.reset", AgentRoleNames.Button);

        _scenarioDock.Click += (_, _) => ScenarioClicked?.Invoke(HelmScenarioKind.Dock);
        _scenarioFree.Click += (_, _) => ScenarioClicked?.Invoke(HelmScenarioKind.Free);
        _massEmpty.Click += (_, _) => MassClicked?.Invoke(HelmMassKind.Empty);
        _massLoaded.Click += (_, _) => MassClicked?.Invoke(HelmMassKind.Loaded);
        _massAsym.Click += (_, _) => MassClicked?.Invoke(HelmMassKind.Asymmetric);
        _collarLock.Click += (_, _) => LockClicked?.Invoke();
        _collarUnlock.Click += (_, _) => UnlockClicked?.Invoke();
        _pause.Click += (_, _) => PauseClicked?.Invoke();
        _resume.Click += (_, _) => ResumeClicked?.Invoke();
        _reset.Click += (_, _) => ResetClicked?.Invoke();

        Children.Add(Cluster("SAS", SasRot, SasTrans));
        Children.Add(Cluster("DRILL", _scenarioDock, _scenarioFree));
        Children.Add(Cluster("LOAD", _massEmpty, _massLoaded, _massAsym));
        Children.Add(Cluster("PORT COLLAR", _collarLock, _collarUnlock));
        Children.Add(Cluster("SESSION", _pause, _resume, _reset));
    }

    public void Apply(HelmSnapshot snap, bool paused)
    {
        Mark(_scenarioDock, snap.Scenario == HelmScenarioKind.Dock);
        Mark(_scenarioFree, snap.Scenario == HelmScenarioKind.Free);
        Mark(_massEmpty, snap.MassKind == HelmMassKind.Empty);
        Mark(_massLoaded, snap.MassKind == HelmMassKind.Loaded);
        Mark(_massAsym, snap.MassKind == HelmMassKind.Asymmetric);

        var locked = snap.Target.Clamps == HelmClampStatus.Locked;
        _collarLock.IsEnabled = snap.Target.HasTarget && !locked;
        _collarUnlock.IsEnabled = locked;
        Mark(_collarLock, false, ready: snap.Target.CaptureReady && !locked);
        Mark(_collarUnlock, locked);

        _pause.IsEnabled = !paused;
        _resume.IsEnabled = paused;
        Mark(_pause, !paused);
        Mark(_resume, paused);
    }

    private static Border Cluster(string title, params Control[] controls)
    {
        var heading = new TextBlock
        {
            Text = title,
            FontFamily = GraphicalProfile.BodyFont,
            FontSize = 10,
            Margin = new Thickness(0, 0, 0, 4),
        };
        GraphicalProfileBinding.Bind(heading, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var control in controls)
            row.Children.Add(control);
        var stack = new StackPanel { Children = { heading, row } };
        var card = new Border
        {
            Padding = new Thickness(8, 6),
            Margin = new Thickness(0, 0, 8, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = stack,
        };
        GraphicalProfileBinding.Bind(card, Border.BackgroundProperty, GraphicalProfile.SurfaceResourceKey);
        GraphicalProfileBinding.Bind(card, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        return card;
    }

    private static Button Choice(string text) => new()
    {
        Content = text,
        MinWidth = 72,
        Padding = new Thickness(10, 4),
    };

    private static void Mark(Button button, bool active, bool ready = false)
    {
        button.Classes.Set("ngp-accent-button", active || ready);
        button.Classes.Set("ngp-action-button", ready && !active);
    }
}
