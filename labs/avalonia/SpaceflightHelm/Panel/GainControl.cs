using Avalonia.Controls;
using Avalonia.Layout;
using Novolis.Avalonia.GraphicalProfile;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Session;

namespace SpaceflightHelm.HelmPanel;

internal sealed class GainControl : StackPanel
{
    private readonly GainChannel _channel;
    private readonly HelmSession _session;
    private readonly TextBlock _value;

    public GainControl(string label, GainChannel channel, HelmSession session)
    {
        _channel = channel;
        _session = session;
        Orientation = Orientation.Horizontal;
        Spacing = 6;
        var caption = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            FontFamily = GraphicalProfile.BodyFont,
        };
        GraphicalProfileBinding.Bind(caption, TextBlock.ForegroundProperty, GraphicalProfile.MutedResourceKey);
        _value = new TextBlock
        {
            Width = 48,
            VerticalAlignment = VerticalAlignment.Center,
            FontFamily = GraphicalProfile.MonoFont,
        };
        GraphicalProfileBinding.Bind(_value, TextBlock.ForegroundProperty, GraphicalProfile.TextResourceKey);
        var minus = new Button { Content = "-", MinWidth = 32 };
        var plus = new Button { Content = "+", MinWidth = 32 };
        minus.Click += (_, _) =>
        {
            _session.NudgeGain(_channel, -0.01);
            Refresh();
        };
        plus.Click += (_, _) =>
        {
            _session.NudgeGain(_channel, 0.01);
            Refresh();
        };
        Children.Add(caption);
        Children.Add(minus);
        Children.Add(_value);
        Children.Add(plus);
        Refresh();
    }

    public void Refresh()
    {
        var gain = _channel switch
        {
            GainChannel.Engine => _session.EngineGain,
            GainChannel.Rotation => _session.RotationGain,
            _ => _session.TranslationGain,
        };
        _value.Text = $"{gain * 100:0}%";
    }
}
