using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace MacroPadLab;

internal sealed class CompactColorEditor : StackPanel
{
    private readonly Border _preview;
    private readonly TextBox _hex;
    private readonly Slider _red;
    private readonly Slider _green;
    private readonly Slider _blue;
    private bool _updating;

    public CompactColorEditor(Color color)
    {
        Spacing = 6;
        _preview = new Border
        {
            Height = 22,
            BorderBrush = Profile.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
        };
        _hex = new TextBox
        {
            FontFamily = Profile.MonoFont,
            PlaceholderText = "RRGGBB",
        };
        _red = CreateChannelSlider();
        _green = CreateChannelSlider();
        _blue = CreateChannelSlider();
        Children.Add(_preview);
        Children.Add(_hex);
        Children.Add(ChannelRow("R", _red));
        Children.Add(ChannelRow("G", _green));
        Children.Add(ChannelRow("B", _blue));
        Children.Add(CreatePresets());
        _hex.LostFocus += (_, _) => ApplyHex();
        _red.ValueChanged += (_, _) => ApplySliders();
        _green.ValueChanged += (_, _) => ApplySliders();
        _blue.ValueChanged += (_, _) => ApplySliders();
        Color = color;
    }

    public event EventHandler? ColorChanged;

    public Color Color
    {
        get => Color.FromRgb(
            (byte)Math.Clamp((int)Math.Round(_red.Value), 0, 255),
            (byte)Math.Clamp((int)Math.Round(_green.Value), 0, 255),
            (byte)Math.Clamp((int)Math.Round(_blue.Value), 0, 255));
        set
        {
            _updating = true;
            _red.Value = value.R;
            _green.Value = value.G;
            _blue.Value = value.B;
            _hex.Text = $"{value.R:X2}{value.G:X2}{value.B:X2}";
            _preview.Background = new SolidColorBrush(Color.FromRgb(value.R, value.G, value.B));
            _updating = false;
        }
    }

    private static Slider CreateChannelSlider() =>
        new()
        {
            Minimum = 0,
            Maximum = 255,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

    private static Control ChannelRow(string label, Slider slider)
    {
        var caption = new TextBlock
        {
            Text = label,
            Width = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Profile.MutedBrush,
        };
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 8,
        };
        row.Children.Add(caption);
        Grid.SetColumn(slider, 1);
        row.Children.Add(slider);
        return row;
    }

    private Control CreatePresets()
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        AddPreset(row, "Red", Colors.Red);
        AddPreset(row, "Green", Colors.Lime);
        AddPreset(row, "Blue", Colors.Blue);
        AddPreset(row, "White", Colors.White);
        AddPreset(row, "Off", Colors.Black);
        return row;
    }

    private void AddPreset(WrapPanel row, string label, Color color)
    {
        var button = new Button
        {
            Content = label,
            Margin = new Thickness(0, 0, 6, 6),
            Padding = new Thickness(8, 4),
            Background = Profile.ActionSoftBrush,
            Foreground = Profile.TextBrush,
        };
        button.Click += (_, _) =>
        {
            Color = color;
            ColorChanged?.Invoke(this, EventArgs.Empty);
        };
        row.Children.Add(button);
    }

    private void ApplyHex()
    {
        var text = (_hex.Text ?? string.Empty).Trim().TrimStart('#');
        if (text.Length != 6
            || !byte.TryParse(text[..2], System.Globalization.NumberStyles.HexNumber, null, out var red)
            || !byte.TryParse(text[2..4], System.Globalization.NumberStyles.HexNumber, null, out var green)
            || !byte.TryParse(text[4..6], System.Globalization.NumberStyles.HexNumber, null, out var blue))
        {
            Color = Color;
            return;
        }

        Color = Color.FromRgb(red, green, blue);
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplySliders()
    {
        if (_updating)
        {
            return;
        }

        var color = Color;
        _hex.Text = $"{color.R:X2}{color.G:X2}{color.B:X2}";
        _preview.Background = new SolidColorBrush(color);
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }
}
