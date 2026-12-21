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
    private readonly TextBlock _target = new();
    private readonly TextBlock _clamps = new();
    private readonly TextBlock _propellant = new();
    private readonly TextBlock _thrusters = new();
    private readonly TextBlock _input = new();
    private readonly HelmInstrumentPanel _instruments = new();
    private readonly HelmThrusterBoard _rcsBoard = new();
    private bool _syncingZ;
    private bool _zEnableUser;
    private readonly GainControl _engGain;
    private readonly GainControl _transGain;
    private readonly GainControl _rotGain;
    private readonly DispatcherTimer _timer;
    private DateTime _lastTick = DateTime.UtcNow;

    public MainWindow(HelmSession session, bool agentAttached = false)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _agentAttached = agentAttached;
        Title = "Calypso Helm";
        Width = 1440;
        Height = 900;
        MinWidth = 1280;
        MinHeight = 720;
        Focusable = true;
        Padding = new Thickness(8, 4, 8, 4);
        GraphicalProfile.ApplyWindowChrome(this);

        _engGain = new GainControl("ENG GAIN", GainChannel.Engine, _session);
        _transGain = new GainControl("TRANS GAIN", GainChannel.Translation, _session);
        _rotGain = new GainControl("ROT GAIN", GainChannel.Rotation, _session);

        _header.FontFamily = GraphicalProfile.BodyFont;
        _header.FontSize = 16;
        GraphicalProfileBinding.Bind(_header, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _flight.FontFamily = GraphicalProfile.MonoFont;
        _flight.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_flight, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _demand.FontFamily = GraphicalProfile.MonoFont;
        _demand.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_demand, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        _target.FontFamily = GraphicalProfile.MonoFont;
        _target.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_target, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _thrusters.FontFamily = GraphicalProfile.MonoFont;
        _thrusters.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_thrusters, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        _clamps.FontFamily = GraphicalProfile.MonoFont;
        _clamps.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_clamps, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        AgentProperties.SetId(_target, "helm.target");
        AgentProperties.SetId(_clamps, "helm.clamps");
        AgentProperties.SetId(_propellant, "helm.propellant");
        AgentProperties.SetId(_thrusters, "helm.thrusters");
        _propellant.FontFamily = GraphicalProfile.MonoFont;
        _propellant.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_propellant, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        _input.FontFamily = GraphicalProfile.MonoFont;
        _input.TextWrapping = TextWrapping.Wrap;
        GraphicalProfileBinding.Bind(_input, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        AgentProperties.SetId(_input, "helm.input");

        _thcPad.Changed += (_, _) => PushPanel();
        _rhcPad.Changed += (_, _) => PushPanel();
        _thcZ.Changed += _ => PushPanel();
        _rhcYaw.Changed += _ => PushPanel();
        _zEnable.IsCheckedChanged += (_, _) =>
        {
            if (_syncingZ)
                return;
            _zEnableUser = _zEnable.IsChecked == true;
            PushPanel();
        };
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
        _timer.Tick += (_, _) =>
        {
            try
            {
                OnFrame();
            }
            catch (Exception)
            {
                // A frame fault must not stop the flight loop.
            }
        };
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
        var camDock = new Button { Content = "PORT CAM" };
        var scenarioFree = new Button { Content = "FREE" };
        var scenarioDock = new Button { Content = "DOCKING" };
        var massEmpty = new Button { Content = "EMPTY" };
        var massLoaded = new Button { Content = "LOADED" };
        var massAsym = new Button { Content = "ASYM" };
        var pause = new Button { Content = "PAUSE" };
        var resume = new Button { Content = "RESUME" };
        var reset = new Button { Content = "RESET" };
        var collarLock = new Button { Content = "LOCK COLLAR" };
        var collarUnlock = new Button { Content = "UNLOCK COLLAR" };
        AgentProperties.SetId(camFwd, "helm.camFwd", AgentRoleNames.Button);
        AgentProperties.SetId(camChase, "helm.camChase", AgentRoleNames.Button);
        AgentProperties.SetId(camDock, "helm.camDock", AgentRoleNames.Button);
        AgentProperties.SetId(scenarioFree, "helm.scenarioFree", AgentRoleNames.Button);
        AgentProperties.SetId(scenarioDock, "helm.scenarioDock", AgentRoleNames.Button);
        AgentProperties.SetId(massEmpty, "helm.massEmpty", AgentRoleNames.Button);
        AgentProperties.SetId(massLoaded, "helm.massLoaded", AgentRoleNames.Button);
        AgentProperties.SetId(massAsym, "helm.massAsym", AgentRoleNames.Button);
        AgentProperties.SetId(pause, "helm.pause", AgentRoleNames.Button);
        AgentProperties.SetId(resume, "helm.resume", AgentRoleNames.Button);
        AgentProperties.SetId(reset, "helm.reset", AgentRoleNames.Button);
        AgentProperties.SetId(collarLock, "helm.collarLock", AgentRoleNames.Button);
        AgentProperties.SetId(collarUnlock, "helm.collarUnlock", AgentRoleNames.Button);
        camFwd.Click += (_, _) => SetCamera(HelmCameraMode.Forward);
        camChase.Click += (_, _) => SetCamera(HelmCameraMode.Chase);
        camDock.Click += (_, _) => SetCamera(HelmCameraMode.Dock);
        scenarioFree.Click += (_, _) => SetScenario(HelmScenarioKind.Free);
        scenarioDock.Click += (_, _) => SetScenario(HelmScenarioKind.Dock);
        massEmpty.Click += (_, _) => _session.SetMass(HelmMassKind.Empty);
        massLoaded.Click += (_, _) => _session.SetMass(HelmMassKind.Loaded);
        massAsym.Click += (_, _) => _session.SetMass(HelmMassKind.Asymmetric);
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
            _viewport.SetCamera(_session.Camera);
        };
        collarLock.Click += (_, _) => _session.TryEngageClamps();
        collarUnlock.Click += (_, _) => _session.ReleaseClamps();

        _header.TextWrapping = TextWrapping.Wrap;
        var headerBar = new StackPanel { Margin = new Thickness(16, 8), Spacing = 6 };
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var child in new Control[]
                 {
                     _sasRot, _sasTrans, scenarioFree, scenarioDock, massEmpty, massLoaded, massAsym,
                     collarLock, collarUnlock, pause, resume, reset,
                 })
        {
            child.Margin = new Thickness(0, 0, 8, 4);
            buttons.Children.Add(child);
        }
        headerBar.Children.Add(_header);
        headerBar.Children.Add(buttons);

        var cameraLabel = labeled("CAMERAS");
        cameraLabel.VerticalAlignment = VerticalAlignment.Center;
        cameraLabel.Margin = new Thickness(0, 0, 8, 0);
        var cameraStrip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12, 4),
            Children = { cameraLabel, camFwd, camChase, camDock },
        };

        _target.IsVisible = false;
        _clamps.IsVisible = false;
        _propellant.IsVisible = false;
        _flight.IsVisible = false;
        _input.IsVisible = false;
        _thrusters.IsVisible = false;
        _demand.IsVisible = false;
        var right = new ScrollViewer
        {
            Width = 360,
            Margin = new Thickness(8, 8, 12, 8),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Spacing = 0,
                Children = { _instruments, _target, _clamps, _propellant, _flight, _input, _thrusters, _demand },
            },
        };

        var viewColumn = new DockPanel();
        DockPanel.SetDock(cameraStrip, Dock.Bottom);
        viewColumn.Children.Add(cameraStrip);
        viewColumn.Children.Add(_viewport);

        var top = new Grid
        {
            ColumnDefinitions = ColumnDefinitions.Parse("*,360"),
            MinHeight = 280,
        };
        top.Children.Add(viewColumn);
        Grid.SetColumn(right, 1);
        top.Children.Add(right);

        AgentProperties.SetId(_rcsBoard, "helm.rcsBoard");
        _rcsBoard.Width = 312;
        _rcsBoard.Height = 176;
        var eng = Module("ENG", _engGain, new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { _throttle, _rcsBoard },
        }, labeled("CMD/ACT"));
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

    private void SetCamera(HelmCameraMode camera)
    {
        _session.SetCamera(camera);
        _viewport.SetCamera(camera);
    }

    private void SetScenario(HelmScenarioKind scenario)
    {
        _session.SetScenario(scenario);
        ResetMomentaryUi();
        _throttle.SetValue(0);
        _viewport.SetCamera(_session.Camera);
    }

    private void PushPanel()
    {
        _session.SetPanelTranslation(_thcPad.Y, -_thcPad.X, _thcZ.Value, _zEnableUser, analogZ: true);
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
        _zEnableUser = false;
        _syncingZ = true;
        _zEnable.IsChecked = false;
        _syncingZ = false;
        _thcPad.ClearFollow();
        _rhcPad.ClearFollow();
        _thcZ.ClearFollow();
        _rhcYaw.ClearFollow();
        PushPanel();
    }

    private void OnFrame()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastTick).TotalSeconds;
        _lastTick = now;
        if (!PanelHeld())
            PushPanel();
        _session.Advance(elapsed);
        var snap = _session.Capture();
        FollowInputs(snap.LastInput);
        _viewport.SetCamera(_session.Camera);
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
        var cam = _session.Camera switch
        {
            HelmCameraMode.Forward => "FWD",
            HelmCameraMode.Dock => "PORT CAM",
            _ => "CHASE",
        };
        var source = _session.AgentActive ? "AGENT" : "MANUAL";
        var sas = SasLabel(snap.LastInput);
        var scenario = snap.Target.Clamps == HelmClampStatus.Locked
            ? "DOCKED"
            : snap.Scenario == HelmScenarioKind.Dock ? "DOCKING" : "FREE";
        _header.Text = $"CALYPSO / HELM    {scenario}    {MassLabel(snap.MassKind)}    {source}    {sas}    FRAME BODY    CAM {cam}    {status}    TICK {snap.Tick}";
        var speed = snap.WorldVelocity.Length();
        _flight.Text =
            $"BODY m/s  FWD {snap.BodyVelocity.X:0.00}  PORT {snap.BodyVelocity.Y:0.00}  UP {snap.BodyVelocity.Z:0.00}{Environment.NewLine}" +
            $"SPD  m/s  {speed:0.00}{Environment.NewLine}" +
            $"ATT   deg   R {snap.InertialEulerDeg.X:0.00}  P {snap.InertialEulerDeg.Y:0.00}  Y {snap.InertialEulerDeg.Z:0.00}{Environment.NewLine}" +
            $"RATE  deg/s R {RadToDeg(snap.BodyAngularRate.X):0.00}  P {RadToDeg(snap.BodyAngularRate.Y):0.00}  Y {RadToDeg(snap.BodyAngularRate.Z):0.00}";
        _target.Text = snap.Target.HasTarget
            ? $"RELATIVE{Environment.NewLine}" +
              $"RANGE     {snap.Target.RangeM:0.00} m{Environment.NewLine}" +
              $"CLOSING   {snap.Target.ClosingMps:0.00} m/s{Environment.NewLine}" +
              $"LIMIT     {snap.Target.CorridorLimitMps:0.00} m/s{Environment.NewLine}" +
              $"CORRIDOR  {(snap.Target.CorridorOk ? "OK" : "OVERSPEED")}{Environment.NewLine}" +
              $"TTC       {TimeToContactLabel(snap.Target)}{Environment.NewLine}" +
              $"LATERAL   {snap.Target.LateralDriftMps:0.00} m/s{Environment.NewLine}" +
              $"OFFSET    {snap.Target.LateralOffsetM:0.00} m"
            : "RELATIVE  --";
        _clamps.Text = snap.Target.HasTarget
            ? $"COLLARS{Environment.NewLine}" +
              $"PORT      {CollarLabel(snap.Target)}{Environment.NewLine}" +
              $"STBD      OPEN{Environment.NewLine}" +
              $"CAPTURE   {CaptureLabel(snap.Target)}{Environment.NewLine}" +
              $"INHIBIT   {HelmDockingTarget.InhibitLabel(snap.Target.Inhibit)}{Environment.NewLine}" +
              $"ALIGN     {snap.Target.AlignDeg:0.00} deg{Environment.NewLine}" +
              ContactLines(snap.Contact, snap.Target)
            : "COLLARS  --";
        _propellant.Text =
            $"PROPELLANT{Environment.NewLine}" +
            $"REMAIN    {snap.PropellantKg / 1000.0:0.00} t{Environment.NewLine}" +
            $"USED      {snap.PropellantUsedKg:0.0} kg{Environment.NewLine}" +
            $"TANKS     {snap.PropellantCapacityKg / 1000.0:0} t";
        var input = snap.LastInput;
        _input.Text =
            $"HELM{Environment.NewLine}" +
            $"THC  FWD {input.Translation.X:0.00}  PORT {input.Translation.Y:0.00}  UP {input.Translation.Z:0.00}{Environment.NewLine}" +
            $"RHC  R {input.Rotation.X:0.00}  P {input.Rotation.Y:0.00}  Y {input.Rotation.Z:0.00}{Environment.NewLine}" +
            $"ENG  {input.EngineThrottle * 100:0}%    Z {(input.VerticalEnable ? "ON" : "OFF")}";
        _demand.Text =
            $"DEMAND{Environment.NewLine}" +
            $"ENG  CMD {snap.EngineCmd * 100:0}%  ACT {snap.EngineAct * 100:0}%{Environment.NewLine}" +
            $"THC  {Format(snap.DeliveredForce)} N{Environment.NewLine}" +
            $"RHC  {Format(snap.DeliveredTorque)} N·m";
        _thrusters.Text = FormatThrusters(snap.Thrusters);
        _instruments.Apply(snap);
        _rcsBoard.Apply(snap.Thrusters);
    }

    private bool PanelHeld() =>
        _thcPad.IsDragging || _rhcPad.IsDragging || _thcZ.IsDragging || _rhcYaw.IsDragging;

    private void FollowInputs(HelmInput input)
    {
        if (PanelHeld())
            return;

        _thcPad.SetFollow(-input.Translation.Y, input.Translation.X);
        _rhcPad.SetFollow(input.Rotation.X, -input.Rotation.Y);
        _thcZ.SetFollow(input.Translation.Z);
        _rhcYaw.SetFollow(input.Rotation.Z);
        _syncingZ = true;
        _zEnable.IsChecked = input.VerticalEnable;
        _syncingZ = false;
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

    private static string ContactLines(HelmDockContact contact, HelmTargetSolution target)
    {
        if (!contact.HasSample)
            return "CONTACT   --";
        if (!contact.Frozen)
        {
            var predict = target.RangeM <= 8f
                ? HelmDockContactMeter.Label(contact.Rating)
                : "--";
            return $"FORCE     {contact.ForceN / 1000f:0.0} kN{Environment.NewLine}" +
                   $"RELATIVE  {contact.RelativeForce:0.000}{Environment.NewLine}" +
                   $"PREDICT   {predict}{Environment.NewLine}" +
                   "RATING    --";
        }

        return $"CONTACT   {contact.ForceN / 1000f:0.0} kN{Environment.NewLine}" +
               $"RELATIVE  {contact.RelativeForce:0.000}{Environment.NewLine}" +
               $"RATING    {HelmDockContactMeter.Label(contact.Rating)}";
    }

    private static string CollarLabel(HelmTargetSolution target) =>
        target.Clamps switch
        {
            HelmClampStatus.Locked => "LOCKED",
            HelmClampStatus.InRange => "READY",
            HelmClampStatus.Approach => "OPEN",
            HelmClampStatus.Free => "OPEN",
            _ => "--",
        };

    private static string CaptureLabel(HelmTargetSolution target) =>
        target.Clamps == HelmClampStatus.Locked
            ? "MATED"
            : target.CaptureReady ? "READY" : "WAIT";

    private static string TimeToContactLabel(HelmTargetSolution target) =>
        target.TimeToContactS > 0f ? $"{target.TimeToContactS:0.0} s" : "--";

    private static string MassLabel(HelmMassKind mass) =>
        mass switch
        {
            HelmMassKind.Loaded => "LOADED",
            HelmMassKind.Asymmetric => "ASYM",
            _ => "EMPTY",
        };

    private static string FormatThrusters(HelmThrusterSample[] samples)
    {
        var firing = 0;
        var saturated = new List<string>();
        foreach (var sample in samples)
        {
            if (sample.Fraction >= 0.02)
                firing++;
            if (sample.Saturated)
                saturated.Add(sample.Id);
        }

        if (saturated.Count == 0)
            return $"RCS  {firing} FIRING";
        return $"RCS  {firing} FIRING{Environment.NewLine}  SAT  {string.Join(" ", saturated)}";
    }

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
        string.Create(CultureInfo.InvariantCulture, $"{value.X:0} {value.Y:0} {value.Z:0}");
}
