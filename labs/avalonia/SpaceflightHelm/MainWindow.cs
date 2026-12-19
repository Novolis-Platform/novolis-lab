using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using SpaceflightHelm.Driver;
using SpaceflightHelm.HelmPanel;
using SpaceflightHelm.Session;
using SpaceflightHelm.Simulation;
using SpaceflightHelm.View;

namespace SpaceflightHelm;

internal sealed class MainWindow : Window
{
    private readonly HelmSession _session;
    private readonly bool _agentAttached;
    private readonly HelmViewport _viewport = new();
    private readonly StickPad _thcPad = new();
    private readonly StickPad _rhcPad = new();
    private readonly AxisSlider _thcZ = new();
    private readonly AxisSlider _rhcYaw = new();
    private readonly ThrottleSlider _throttle = new();
    private readonly ToggleButton _zEnable = new() { Content = "Z ENABLE" };
    private readonly ToggleButton _sasRot = new() { Content = "SAS ROT" };
    private readonly ToggleButton _sasTrans = new() { Content = "SAS TRANS" };
    private bool _syncingSas;
    private readonly TextBlock _header = new();
    private readonly TextBlock _flight = new();
    private readonly TextBlock _demand = new();
    private readonly GainControl _engGain;
    private readonly GainControl _transGain;
    private readonly GainControl _rotGain;
    private readonly DispatcherTimer _timer;
    private DateTime _lastTick = DateTime.UtcNow;
    private bool _chase;

    public MainWindow(HelmSession session, bool agentAttached = false)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _agentAttached = agentAttached;
        Title = "Spaceflight Helm v0";
        Width = 1440;
        Height = 900;
        MinWidth = 1280;
        MinHeight = 720;
        Focusable = true;
        GraphicalProfile.ApplyWindowChrome(this);

        _engGain = new GainControl("ENG GAIN", GainChannel.Engine, _session);
        _transGain = new GainControl("TRANS GAIN", GainChannel.Translation, _session);
        _rotGain = new GainControl("ROT GAIN", GainChannel.Rotation, _session);

        _header.FontFamily = GraphicalProfile.BodyFont;
        _header.FontSize = 16;
        GraphicalProfileBinding.Bind(_header, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _flight.FontFamily = GraphicalProfile.MonoFont;
        GraphicalProfileBinding.Bind(_flight, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _demand.FontFamily = GraphicalProfile.MonoFont;
        GraphicalProfileBinding.Bind(_demand, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);

        _thcPad.Changed += (_, _) => PushPanel();
        _rhcPad.Changed += (_, _) => PushPanel();
        _thcZ.Changed += _ => PushPanel();
        _rhcYaw.Changed += _ => PushPanel();
        _zEnable.IsCheckedChanged += (_, _) => PushPanel();
        _sasRot.IsCheckedChanged += (_, _) => PushSas();
        _sasTrans.IsCheckedChanged += (_, _) => PushSas();
        AgentProperties.SetId(_header, "helm.header");
        AgentProperties.SetId(_flight, "helm.flight");
        AgentProperties.SetId(_demand, "helm.demand");
        AgentProperties.SetId(_sasRot, "helm.sasRot", AgentRoleNames.Toggle);
        AgentProperties.SetId(_sasTrans, "helm.sasTrans", AgentRoleNames.Toggle);
        AgentProperties.SetId(_zEnable, "helm.zEnable", AgentRoleNames.Toggle);
        _throttle.Changed += value =>
        {
            _session.SetEngineThrottle(value);
            PushPanel();
        };

        Content = BuildLayout();
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
        Deactivated += (_, _) =>
        {
            if (_agentAttached)
                return;
            _session.NotifyFocusLost();
            ResetMomentaryUi();
        };
        Activated += (_, _) =>
        {
            if (!_agentAttached)
                _session.NotifyFocusRestored();
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => OnFrame();
        Opened += (_, _) =>
        {
            _viewport.Start();
            _timer.Start();
            Focus();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _viewport.Stop();
        };
    }

    private Control BuildLayout()
    {
        var camFwd = new Button { Content = "FWD" };
        var camChase = new Button { Content = "CHASE" };
        var pause = new Button { Content = "PAUSE" };
        var resume = new Button { Content = "RESUME" };
        var reset = new Button { Content = "RESET" };
        AgentProperties.SetId(camFwd, "helm.camFwd", AgentRoleNames.Button);
        AgentProperties.SetId(camChase, "helm.camChase", AgentRoleNames.Button);
        AgentProperties.SetId(pause, "helm.pause", AgentRoleNames.Button);
        AgentProperties.SetId(resume, "helm.resume", AgentRoleNames.Button);
        AgentProperties.SetId(reset, "helm.reset", AgentRoleNames.Button);
        camFwd.Click += (_, _) => SetChase(false);
        camChase.Click += (_, _) => SetChase(true);
        pause.Click += (_, _) =>
        {
            _session.Pause();
            ResetMomentaryUi();
        };
        resume.Click += (_, _) => _session.TryResume();
        reset.Click += (_, _) =>
        {
            _session.Reset();
            ResetMomentaryUi();
            RefreshSasToggles();
            _throttle.SetValue(0);
        };

        var headerBar = new DockPanel { Margin = new Thickness(12, 8) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _sasRot, _sasTrans, camFwd, camChase, pause, resume, reset },
        };
        DockPanel.SetDock(buttons, Dock.Right);
        headerBar.Children.Add(buttons);
        headerBar.Children.Add(_header);

        var right = new StackPanel
        {
            Width = 280,
            Margin = new Thickness(12),
            Spacing = 8,
            Children = { _flight, _demand },
        };

        var top = new Grid
        {
            ColumnDefinitions = ColumnDefinitions.Parse("*,280"),
            MinHeight = 280,
        };
        top.Children.Add(_viewport);
        Grid.SetColumn(right, 1);
        top.Children.Add(right);

        var eng = Module("ENG", _engGain, _throttle, labeled("CMD/ACT"));
        var thc = Module("THC", _transGain, new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _thcPad, _thcZ, _zEnable },
        });
        var rhc = Module("RHC", _rotGain, new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _rhcPad, _rhcYaw },
        });

        var bottom = new Grid
        {
            ColumnDefinitions = ColumnDefinitions.Parse("*,*,*"),
            Margin = new Thickness(12),
        };
        bottom.Children.Add(eng);
        Grid.SetColumn(thc, 1);
        bottom.Children.Add(thc);
        Grid.SetColumn(rhc, 2);
        bottom.Children.Add(rhc);

        var root = new DockPanel();
        DockPanel.SetDock(headerBar, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(headerBar);
        root.Children.Add(bottom);
        root.Children.Add(top);
        return root;
    }

    private static Border Module(string title, params Control[] children)
    {
        var stack = new StackPanel { Spacing = 8, Margin = new Thickness(10) };
        var heading = new TextBlock
        {
            Text = title,
            FontFamily = GraphicalProfile.BodyFont,
            FontSize = 14,
        };
        GraphicalProfileBinding.Bind(heading, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        stack.Children.Add(heading);
        foreach (var child in children)
            stack.Children.Add(child);
        var border = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(6),
            Child = stack,
        };
        GraphicalProfileBinding.Bind(border, Border.BackgroundProperty, GraphicalProfile.SurfaceResourceKey);
        GraphicalProfileBinding.Bind(border, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        return border;
    }

    private static TextBlock labeled(string text)
    {
        var block = new TextBlock { Text = text, FontFamily = GraphicalProfile.MonoFont };
        GraphicalProfileBinding.Bind(block, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        return block;
    }

    private void SetChase(bool chase)
    {
        _chase = chase;
        _session.SetChaseCamera(chase);
        _viewport.SetChase(chase);
    }

    private void PushPanel()
    {
        _session.SetPanelTranslation(_thcPad.Y, -_thcPad.X, _thcZ.Value, _zEnable.IsChecked == true, analogZ: true);
        _session.SetPanelRotation(_rhcPad.X, -_rhcPad.Y, _rhcYaw.Value);
    }

    private void PushSas()
    {
        if (_syncingSas)
            return;
        _session.SetSas(_sasRot.IsChecked == true, _sasTrans.IsChecked == true);
    }

    private void RefreshSasToggles()
    {
        _syncingSas = true;
        _sasRot.IsChecked = _session.SasRotational;
        _sasTrans.IsChecked = _session.SasTranslational;
        _syncingSas = false;
    }

    private void ResetMomentaryUi()
    {
        _thcPad.Reset();
        _rhcPad.Reset();
        _thcZ.Reset();
        _rhcYaw.Reset();
        _zEnable.IsChecked = false;
        PushPanel();
    }

    private void OnFrame()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastTick).TotalSeconds;
        _lastTick = now;
        PushPanel();
        _session.Advance(elapsed);
        var snap = _session.Capture();
        _viewport.SetChase(_session.ChaseCamera);
        _viewport.Apply(snap);
        _throttle.SetValue(_session.EngineThrottle);
        _engGain.Refresh();
        _transGain.Refresh();
        _rotGain.Refresh();
        RefreshSasToggles();
        RefreshReadouts(snap);
    }

    private void RefreshReadouts(HelmSnapshot snap)
    {
        var status = snap.Paused ? "PAUSED" : "RUNNING";
        var cam = _session.ChaseCamera ? "CHASE" : "FWD";
        var source = _session.AgentActive ? "AGENT" : "MANUAL";
        var sas = SasLabel(snap.LastInput);
        _header.Text = $"HELM DART    {source}    {sas}    CAM {cam}    {status}    TICK {snap.Tick}";
        _flight.Text =
            $"BODY VELOCITY  m/s{Environment.NewLine}" +
            $"  FWD  {snap.BodyVelocity.X,7:0.00}{Environment.NewLine}" +
            $"  PORT {snap.BodyVelocity.Y,7:0.00}{Environment.NewLine}" +
            $"  UP   {snap.BodyVelocity.Z,7:0.00}{Environment.NewLine}{Environment.NewLine}" +
            $"ANGULAR RATE  deg/s{Environment.NewLine}" +
            $"  ROLL  {RadToDeg(snap.BodyAngularRate.X),7:0.00}{Environment.NewLine}" +
            $"  PITCH {RadToDeg(snap.BodyAngularRate.Y),7:0.00}{Environment.NewLine}" +
            $"  YAW   {RadToDeg(snap.BodyAngularRate.Z),7:0.00}";
        _demand.Text =
            $"ENG CMD {snap.EngineCmd * 100:0}%   ACT {snap.EngineAct * 100:0}%{Environment.NewLine}" +
            $"THC REQ  {Format(snap.RequestedForce)} N{Environment.NewLine}" +
            $"THC DEL  {Format(snap.DeliveredForce)} N{Environment.NewLine}" +
            $"RHC REQ  {Format(snap.RequestedTorque)} N·m{Environment.NewLine}" +
            $"RHC DEL  {Format(snap.DeliveredTorque)} N·m";
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var name = KeyName(e.Key);
        if (name is null)
            return;
        if (e.Key == Key.Escape)
        {
            if (_session.Paused)
                _session.TryResume();
            else
            {
                _session.Pause();
                ResetMomentaryUi();
            }

            e.Handled = true;
            return;
        }

        _session.SetKey(name, true);
        e.Handled = true;
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        var name = KeyName(e.Key);
        if (name is null)
            return;
        _session.SetKey(name, false);
        e.Handled = true;
    }

    private static string? KeyName(Key key) =>
        key switch
        {
            Key.W => "W",
            Key.S => "S",
            Key.A => "A",
            Key.D => "D",
            Key.R => "R",
            Key.F => "F",
            Key.Q => "Q",
            Key.E => "E",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Escape => "Escape",
            _ => null,
        };

    private static string SasLabel(HelmInput input)
    {
        if (input.SasRotational && input.SasTranslational)
            return "SAS ROT+TRANS";
        if (input.SasRotational)
            return "SAS ROT";
        if (input.SasTranslational)
            return "SAS TRANS";
        return "SAS OFF";
    }

    private static float RadToDeg(float radians) => radians * (180f / MathF.PI);

    private static string Format(System.Numerics.Vector3 value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value.X,7:0} {value.Y,7:0} {value.Z,7:0}");
}
