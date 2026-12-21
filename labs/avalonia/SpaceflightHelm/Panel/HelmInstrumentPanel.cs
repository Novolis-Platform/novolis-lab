using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.GraphicalProfile;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.HelmPanel;

internal sealed class HelmInstrumentPanel : StackPanel
{
    private readonly TextBlock _rangeValue = Value();
    private readonly TextBlock _closingValue = Value();
    private readonly TextBlock _limitValue = Value();
    private readonly TextBlock _lateralValue = Value();
    private readonly TextBlock _corridorValue = Value();
    private readonly TextBlock _offsetValue = Value();
    private readonly TextBlock _alignValue = Value();
    private readonly TextBlock _ttcValue = Value();
    private readonly TextBlock _captureValue = Value();
    private readonly TextBlock _inhibitValue = Value();
    private readonly TextBlock _portValue = Value();
    private readonly TextBlock _ratingValue = Value();
    private readonly TextBlock _propValue = Value();
    private readonly TextBlock _fwdValue = Value(14);
    private readonly TextBlock _portVelValue = Value(14);
    private readonly TextBlock _upValue = Value(14);
    private readonly TextBlock _rollValue = Value(14);
    private readonly TextBlock _pitchValue = Value(14);
    private readonly TextBlock _yawValue = Value(14);
    private readonly Border _closingTrack;
    private readonly Border _propTrack;
    private readonly Border _closingBarFill = BarFill();
    private readonly Border _propBarFill = BarFill();
    private readonly Border _corridorLamp = Lamp();
    private readonly Border _captureLamp = Lamp();
    private double _closingFrac;
    private double _propFrac;
    private bool _corridorOk = true;
    private double _closingTrackWidth;
    private double _propTrackWidth;

    public HelmInstrumentPanel()
    {
        Spacing = 6;
        _closingTrack = BarTrack(_closingBarFill);
        _propTrack = BarTrack(_propBarFill);
        Children.Add(Card("RELATIVE", new Grid
        {
            ColumnDefinitions = ColumnDefinitions.Parse("*,*"),
            RowDefinitions = RowDefinitions.Parse("Auto,Auto,Auto,Auto,Auto"),
            Children =
            {
                Tile("RANGE", _rangeValue, 0, 0, span: 2),
                Tile("CLOSING", _closingValue, 1, 0),
                Tile("LIMIT", _limitValue, 1, 1),
                BarRow(_closingTrack, 2),
                StatusRow("CORRIDOR", _corridorValue, _corridorLamp, 3),
                Tile("LATERAL", _lateralValue, 3, 1),
            },
        }));
        Children.Add(Card("DOCKING", new Grid
        {
            ColumnDefinitions = ColumnDefinitions.Parse("*,*"),
            RowDefinitions = RowDefinitions.Parse("Auto,Auto,Auto,Auto"),
            Children =
            {
                Tile("OFFSET", _offsetValue, 0, 0),
                Tile("ALIGN", _alignValue, 0, 1),
                Tile("TTC", _ttcValue, 1, 0),
                StatusRow("CAPTURE", _captureValue, _captureLamp, 1, column: 1),
                Tile("PORT", _portValue, 2, 0),
                Tile("RATING", _ratingValue, 2, 1),
                Tile("INHIBIT", _inhibitValue, 3, 0, span: 2),
            },
        }));
        Children.Add(Card("SHIP", new StackPanel
        {
            Spacing = 4,
            Children =
            {
                Tile("PROPELLANT", _propValue, 0, 0),
                _propTrack,
                new Grid
                {
                    ColumnDefinitions = ColumnDefinitions.Parse("*,*,*"),
                    Children =
                    {
                        Tile("FWD", _fwdValue, 0, 0),
                        Tile("PORT", _portVelValue, 0, 1),
                        Tile("UP", _upValue, 0, 2),
                    },
                },
                new Grid
                {
                    ColumnDefinitions = ColumnDefinitions.Parse("*,*,*"),
                    Children =
                    {
                        Tile("ROLL", _rollValue, 0, 0),
                        Tile("PITCH", _pitchValue, 0, 1),
                        Tile("YAW", _yawValue, 0, 2),
                    },
                },
            },
        }));
        AgentProperties.SetId(this, "helm.instruments");
        LayoutUpdated += (_, _) => RefreshBars();
    }

    public void Apply(HelmSnapshot snap)
    {
        if (snap.Target.HasTarget)
        {
            _rangeValue.Text = $"{snap.Target.RangeM:0.00} m";
            _closingValue.Text = $"{snap.Target.ClosingMps:0.00} m/s";
            _limitValue.Text = $"{snap.Target.CorridorLimitMps:0.00} m/s";
            _lateralValue.Text = $"{snap.Target.LateralDriftMps:0.00} m/s";
            _corridorValue.Text = snap.Target.CorridorOk ? "OK" : "OVERSPEED";
            _offsetValue.Text = $"{snap.Target.LateralOffsetM:0.00} m";
            _alignValue.Text = $"{snap.Target.AlignDeg:0.00} deg";
            _ttcValue.Text = snap.Target.TimeToContactS > 0f ? $"{snap.Target.TimeToContactS:0.0} s" : "--";
            _captureValue.Text = snap.Target.Clamps == HelmClampStatus.Locked
                ? "MATED"
                : snap.Target.CaptureReady ? "READY" : "WAIT";
            _inhibitValue.Text = HelmDockingTarget.InhibitLabel(snap.Target.Inhibit);
            _portValue.Text = snap.Target.Clamps == HelmClampStatus.Locked ? "LOCKED" : "OPEN";
            _closingFrac = snap.Target.CorridorLimitMps <= 0
                ? 0
                : Math.Clamp(Math.Abs(snap.Target.ClosingMps) / snap.Target.CorridorLimitMps, 0, 1.25) / 1.25;
            _corridorOk = snap.Target.CorridorOk;
            SetLamp(_corridorLamp, snap.Target.CorridorOk);
            SetLamp(_captureLamp, snap.Target.CaptureReady || snap.Target.Clamps == HelmClampStatus.Locked);
        }
        else
        {
            _rangeValue.Text = "--";
            _closingValue.Text = "--";
            _limitValue.Text = "--";
            _lateralValue.Text = "--";
            _corridorValue.Text = "--";
            _offsetValue.Text = "--";
            _alignValue.Text = "--";
            _ttcValue.Text = "--";
            _captureValue.Text = "--";
            _inhibitValue.Text = "--";
            _portValue.Text = "--";
            _closingFrac = 0;
            _corridorOk = true;
            SetLamp(_corridorLamp, true);
            SetLamp(_captureLamp, false);
        }

        _ratingValue.Text = snap.Contact.Frozen
            ? HelmDockContactMeter.Label(snap.Contact.Rating)
            : snap.Contact.HasSample && snap.Target.RangeM <= 8f
                ? HelmDockContactMeter.Label(snap.Contact.Rating)
                : "--";
        var propFrac = snap.PropellantCapacityKg <= 0
            ? 0
            : snap.PropellantKg / snap.PropellantCapacityKg;
        _propValue.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"{snap.PropellantKg / 1000.0:0.00} t");
        _propFrac = propFrac;
        _fwdValue.Text = $"{snap.BodyVelocity.X:0.00}";
        _portVelValue.Text = $"{snap.BodyVelocity.Y:0.00}";
        _upValue.Text = $"{snap.BodyVelocity.Z:0.00}";
        _rollValue.Text = $"{Rad(snap.BodyAngularRate.X):0.00}";
        _pitchValue.Text = $"{Rad(snap.BodyAngularRate.Y):0.00}";
        _yawValue.Text = $"{Rad(snap.BodyAngularRate.Z):0.00}";
        RefreshBars();
    }

    private void RefreshBars()
    {
        SetBar(_closingTrack, _closingBarFill, _closingFrac, ref _closingTrackWidth);
        SetBar(_propTrack, _propBarFill, _propFrac, ref _propTrackWidth);
        GraphicalProfileBinding.Bind(
            _closingBarFill,
            Border.BackgroundProperty,
            _corridorOk ? GraphicalProfile.AccentFillResourceKey : GraphicalProfile.WarningResourceKey);
    }

    private static Border Card(string title, Control body)
    {
        var heading = new TextBlock
        {
            Text = title,
            FontFamily = GraphicalProfile.BodyFont,
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 4),
        };
        GraphicalProfileBinding.Bind(heading, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        var stack = new StackPanel { Spacing = 3, Children = { heading, body } };
        var card = new Border
        {
            Padding = new Thickness(10, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = stack,
        };
        GraphicalProfileBinding.Bind(card, Border.BackgroundProperty, GraphicalProfile.SurfaceResourceKey);
        GraphicalProfileBinding.Bind(card, Border.BorderBrushProperty, GraphicalProfile.BorderResourceKey);
        return card;
    }

    private static Control Tile(string label, TextBlock value, int row, int column, int span = 1)
    {
        var caption = new TextBlock
        {
            Text = label,
            FontFamily = GraphicalProfile.BodyFont,
            FontSize = 10,
        };
        GraphicalProfileBinding.Bind(caption, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        var stack = new StackPanel { Spacing = 0, Children = { caption, value } };
        Grid.SetRow(stack, row);
        Grid.SetColumn(stack, column);
        if (span > 1)
            Grid.SetColumnSpan(stack, span);
        return stack;
    }

    private static Control StatusRow(string label, TextBlock value, Border lamp, int row, int column = 0)
    {
        var caption = new TextBlock
        {
            Text = label,
            FontFamily = GraphicalProfile.BodyFont,
            FontSize = 10,
        };
        GraphicalProfileBinding.Bind(caption, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { lamp, value },
        };
        var stack = new StackPanel { Spacing = 0, Children = { caption, line } };
        Grid.SetRow(stack, row);
        Grid.SetColumn(stack, column);
        return stack;
    }

    private static Control BarRow(Border track, int row)
    {
        Grid.SetRow(track, row);
        Grid.SetColumnSpan(track, 2);
        track.Margin = new Thickness(0, 2, 0, 2);
        return track;
    }

    private static Border BarTrack(Border fill)
    {
        var track = new Border
        {
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Child = fill,
            ClipToBounds = true,
        };
        GraphicalProfileBinding.Bind(track, Border.BackgroundProperty, GraphicalProfile.RaisedResourceKey);
        return track;
    }

    private static Border BarFill()
    {
        var fill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0,
            Height = 8,
            CornerRadius = new CornerRadius(4),
        };
        GraphicalProfileBinding.Bind(fill, Border.BackgroundProperty, GraphicalProfile.AccentFillResourceKey);
        return fill;
    }

    private static Border Lamp()
    {
        var lamp = new Border
        {
            Width = 9,
            Height = 9,
            CornerRadius = new CornerRadius(5),
            VerticalAlignment = VerticalAlignment.Center,
        };
        GraphicalProfileBinding.Bind(lamp, Border.BackgroundProperty, GraphicalProfile.MutedResourceKey);
        return lamp;
    }

    private static TextBlock Value(double size = 15)
    {
        var block = new TextBlock
        {
            FontFamily = GraphicalProfile.MonoFont,
            FontSize = size,
        };
        GraphicalProfileBinding.Bind(block, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        return block;
    }

    private static void SetBar(Border track, Border fill, double fraction, ref double lastWidth)
    {
        var width = track.Bounds.Width;
        if (width <= 0)
        {
            fill.Width = 0;
            return;
        }

        lastWidth = width;
        fill.Width = Math.Max(0, width * Math.Clamp(fraction, 0, 1));
    }

    private static void SetLamp(Border lamp, bool ok)
    {
        GraphicalProfileBinding.Bind(
            lamp,
            Border.BackgroundProperty,
            ok ? GraphicalProfile.AccentResourceKey : GraphicalProfile.WarningResourceKey);
    }

    private static float Rad(float radians) => radians * (180f / MathF.PI);
}
