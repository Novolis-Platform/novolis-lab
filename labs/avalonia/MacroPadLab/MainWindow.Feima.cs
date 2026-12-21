using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.IO.ConnectedDevices;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace MacroPadLab;

internal sealed partial class MainWindow
{
    private readonly UniformGrid _ledMapGrid = new()
    {
        Rows = 4,
        Columns = 4,
        Margin = new Thickness(0, 6, 0, 12),
    };
    private readonly List<Button> _ledButtons = [];
    private readonly CompactColorEditor _ledColor = new(Colors.Lime);
    private readonly TextBlock _ledSummary = new()
    {
        Text = "Read the F_K16 to load the 16 per-key colors.",
        TextWrapping = TextWrapping.Wrap,
        Foreground = Profile.ActionBrush,
    };
    private readonly ComboBox _macroSlot = new()
    {
        ItemsSource = Enumerable.Range(0, 16).Select(index => $"Macro {index}").ToArray(),
        SelectedIndex = 0,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
    };
    private readonly TextBox _macroEvents = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 180,
        FontFamily = Profile.MonoFont,
        PlaceholderText = "One event per line: press|release usage delayMs",
    };
    private readonly TextBlock _macroSummary = new()
    {
        Text = "Read the F_K16 to load stored macros.",
        TextWrapping = TextWrapping.Wrap,
        Foreground = Profile.ActionBrush,
    };

    private KeytronLegacyLedColor[] _ledColors =
        Enumerable.Repeat(KeytronLegacyLedColor.DefaultGreen, 16).ToArray();
    private KeytronLegacyMacroTable? _macros;
    private int _selectedLed;

    private Control BuildLedMapPanel()
    {
        for (var index = 0; index < 16; index++)
        {
            var captured = index;
            var button = CreateButton($"Key {index + 1}", (_, _) => SelectLed(captured));
            _ledButtons.Add(button);
            _ledMapGrid.Children.Add(button);
        }

        _macroSlot.SelectionChanged += (_, _) => ShowSelectedMacro();
        var buttons = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                CreateButton("Apply color to selected key", (_, _) => ApplySelectedLedColor()),
                CreateButton("Apply color to every key", (_, _) => ApplyLedColorToAllKeys()),
                CreateButton("Write LED map", async (_, _) => await WriteLedMapAsync()),
                CreateButton("Blink SOS", async (_, _) => await BlinkSosAsync()),
            },
        };
        var body = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Heading("Per-key LED map"),
                new TextBlock
                {
                    Text = "Custom lighting uses one RGB color per key. Select a key, pick a color, " +
                        "then write the map. Blink SOS is the color-update acceptance check.",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Profile.MutedBrush,
                },
                _ledSummary,
                _ledMapGrid,
                Field("Selected key color", _ledColor),
            },
        };
        var panel = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(
            new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = body,
            });
        return panel;
    }

    private Control BuildMacroPanel() =>
        new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Heading("Stored macros"),
                new TextBlock
                {
                    Text = "Each line is one event: press or release, HID usage, delay in milliseconds. " +
                        "Assign a key to a macro with action type 0x07.",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Profile.MutedBrush,
                },
                _macroSummary,
                Field("Macro slot", _macroSlot),
                _macroEvents,
                CreateButton("Stage macro slot", (_, _) => StageSelectedMacro()),
                CreateButton("Write macros", async (_, _) => await WriteMacrosAsync()),
            },
        };

    private void LoadFactoryLedMapAndMacros()
    {
        if (_legacySession is null)
        {
            return;
        }

        try
        {
            _ledColors = _legacySession.ReadLedMap().ToArray();
            RefreshLedButtons();
            AppendDiagnostic(
                "FACTORY LED MAP: " +
                string.Join(" ", _ledColors.Select(color => Convert.ToHexString(color.ToByteArray()))));
        }
        catch (Exception exception)
        {
            AppendDiagnostic($"FACTORY LED MAP READ FAILED: {exception.Message}");
        }

        try
        {
            _macros = _legacySession.ReadMacros();
            ShowSelectedMacro();
            var used = _macros.Macros.Count(macro => !macro.IsEmpty);
            _macroSummary.Text = used == 0
                ? "No macros are stored on the pad."
                : $"{used} macro slot(s) contain events.";
            AppendDiagnostic($"FACTORY MACROS: {used} populated slot(s)");
        }
        catch (Exception exception)
        {
            AppendDiagnostic($"FACTORY MACRO READ FAILED: {exception.Message}");
        }
    }

    private void SelectLed(int index)
    {
        _selectedLed = index;
        var color = _ledColors[index];
        _ledColor.Color = Color.FromRgb(color.Red, color.Green, color.Blue);
        _ledSummary.Text = $"Key {index + 1}: {color}";
    }

    private void ApplySelectedLedColor()
    {
        var color = _ledColor.Color;
        _ledColors[_selectedLed] = new KeytronLegacyLedColor(color.R, color.G, color.B);
        RefreshLedButtons();
        SelectLed(_selectedLed);
    }

    private void ApplyLedColorToAllKeys()
    {
        var color = _ledColor.Color;
        var led = new KeytronLegacyLedColor(color.R, color.G, color.B);
        _ledColors = Enumerable.Repeat(led, 16).ToArray();
        RefreshLedButtons();
        SelectLed(_selectedLed);
    }

    private void RefreshLedButtons()
    {
        for (var index = 0; index < _ledButtons.Count; index++)
        {
            var color = _ledColors[index];
            _ledButtons[index].Background = new SolidColorBrush(
                Color.FromRgb(color.Red, color.Green, color.Blue));
            _ledButtons[index].Content = $"Key {index + 1}{Environment.NewLine}{color}";
        }
    }

    private async Task WriteLedMapAsync(bool confirm = true)
    {
        if (_legacySession is null)
        {
            SetStatus("Read the F_K16 before writing the LED map.", Profile.WarningBrush);
            return;
        }

        if (confirm
            && !await ConfirmAsync("Write LED map?", "Write the 16 per-key colors to the F_K16?"))
        {
            return;
        }

        try
        {
            _legacySession.WriteLedMap(_ledColors);
            var verified = _legacySession.ReadLedMap();
            _ledColors = verified.ToArray();
            RefreshLedButtons();
            SetStatus("LED map written and read back.", Profile.AccentFillBrush);
            AppendDiagnostic("FACTORY LED MAP WRITE verified");
            UpdateRawKvp();
        }
        catch (Exception exception)
        {
            SetStatus($"LED map write failed: {exception.Message}", Profile.DangerBrush);
            AppendDiagnostic(exception.ToString());
        }
    }

    private void ShowSelectedMacro()
    {
        if (_macros is null)
        {
            return;
        }

        var slot = Math.Max(0, _macroSlot.SelectedIndex);
        var macro = _macros.Macros.FirstOrDefault(item => item.Index == slot);
        _macroEvents.Text = macro is null
            ? string.Empty
            : string.Join(
                Environment.NewLine,
                macro.Events.Select(item =>
                    $"{(item.IsRelease ? "release" : "press")} {item.Usage} {item.DelayMilliseconds}"));
    }

    private void StageSelectedMacro()
    {
        var slot = Math.Max(0, _macroSlot.SelectedIndex);
        var events = ParseMacroEvents(_macroEvents.Text);
        var macros = Enumerable.Range(0, KeytronLegacyMacroTable.IndexSlotCount)
            .Select(index =>
                _macros?.Macros.FirstOrDefault(macro => macro.Index == index)?.Events
                ?? [])
            .ToList();
        macros[slot] = events;
        _macros = KeytronLegacyMacroTable.Pack(macros);
        _macroSummary.Text = $"Staged macro {slot} with {events.Count} event(s).";
    }

    private async Task WriteMacrosAsync(bool confirm = true)
    {
        if (_legacySession is null || _macros is null)
        {
            SetStatus("Read the F_K16 before writing macros.", Profile.WarningBrush);
            return;
        }

        StageSelectedMacro();
        if (confirm
            && !await ConfirmAsync("Write macros?", "Write the staged macro tables to the F_K16?"))
        {
            return;
        }

        try
        {
            _legacySession.WriteMacros(_macros);
            _macros = _legacySession.ReadMacros();
            ShowSelectedMacro();
            SetStatus("Macros written and read back.", Profile.AccentFillBrush);
            AppendDiagnostic("FACTORY MACRO WRITE verified");
            UpdateRawKvp();
        }
        catch (Exception exception)
        {
            SetStatus($"Macro write failed: {exception.Message}", Profile.DangerBrush);
            AppendDiagnostic(exception.ToString());
        }
    }

    private static List<KeytronLegacyMacroEvent> ParseMacroEvents(string? text)
    {
        var events = new List<KeytronLegacyMacroEvent>();
        foreach (var rawLine in (text ?? string.Empty).Split(
                     ['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                throw new InvalidOperationException(
                    $"Macro line '{rawLine}' must be: press|release usage delayMs");
            }

            var release = parts[0].Equals("release", StringComparison.OrdinalIgnoreCase);
            events.Add(new KeytronLegacyMacroEvent(
                release ? (byte)1 : (byte)0,
                byte.Parse(parts[1]),
                ushort.Parse(parts[2])));
        }

        return events;
    }
}
