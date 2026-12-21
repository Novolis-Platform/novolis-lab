using Avalonia.Threading;
using Novolis.Avalonia.Agent;
using Novolis.IO.ConnectedDevices;
using Profile = Novolis.Avalonia.GraphicalProfile.GraphicalProfile;

namespace MacroPadLab;

internal sealed partial class MainWindow
{
    private long _agentRevision;

    internal T InvokeAgent<T>(Func<T> action) =>
        Dispatcher.UIThread.CheckAccess()
            ? action()
            : Dispatcher.UIThread.Invoke(action);

    internal MacroPadLabAgentView CaptureAgentView() =>
        InvokeAgent(CaptureAgentViewCore);

    internal string AgentRefresh() =>
        InvokeAgent(() =>
        {
            RefreshDevices();
            BumpAgentRevision();
            return _statusText.Text ?? "Refreshed.";
        });

    internal string AgentRead() =>
        InvokeAgent(() =>
        {
            if (_target is null)
            {
                RefreshDevices();
            }

            ReadConfiguration();
            BumpAgentRevision();
            return _statusText.Text ?? "Read completed.";
        });

    internal string AgentSelect(int slot) =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            if (slot is < 0 or > 24)
            {
                throw new InvalidOperationException("slot must be 0 through 24.");
            }

            SelectAction(slot);
            return $"Selected {ActionLabel(slot)}.";
        });

    internal string AgentStageEveryday() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            StageLegacyPreset(
                KeytronLegacyPresets.CreateEverydayMap(),
                "Staged everyday numpad: 7 8 9 /, 4 5 6 -, 1 2 3 +, 0 . Enter Backspace. " +
                "Knobs stay on media controls. Write staged changes to flash the pad.",
                "STAGED factory everyday numpad map (not written): ");
            BumpAgentRevision();
            return _statusText.Text ?? "Staged everyday map.";
        });

    internal string AgentStageSafe() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            StageSafeLegacyMap();
            BumpAgentRevision();
            return _statusText.Text ?? "Staged safe map.";
        });

    internal string AgentSetAction(int slot, byte type, byte parameter1, byte parameter2) =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            if (slot is < 0 or > 24)
            {
                throw new InvalidOperationException("slot must be 0 through 24.");
            }

            _legacyActions[slot] = new KeytronLegacyAction(
                (KeytronLegacyActionType)type,
                parameter1,
                parameter2);
            UpdateActionButton(slot);
            SelectAction(slot);
            _writeAllButton.IsEnabled = HasPendingChanges();
            BumpAgentRevision();
            return $"Staged {ActionLabel(slot)} = {_legacyActions[slot].Description}.";
        });

    internal string AgentWriteSelected() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            SaveSelectedLegacyAction(confirm: false).GetAwaiter().GetResult();
            BumpAgentRevision();
            return _statusText.Text ?? "Wrote selected action.";
        });

    internal string AgentWriteStaged() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            WriteStagedLegacyActions(confirm: false).GetAwaiter().GetResult();
            BumpAgentRevision();
            return _statusText.Text ?? "Wrote staged actions.";
        });

    internal string AgentReadLighting() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            ReadLighting(null, null!);
            return DescribeLightingSettings(_lightingSettings);
        });

    internal string AgentWriteLighting(
        byte? mode,
        byte? brightness,
        byte? speed,
        byte? red,
        byte? green,
        byte? blue) =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            var (currentRed, currentGreen, currentBlue) = _lightingSettings.ToRgb();
            var settings = KeytronLegacyLightingSettings.FromRgb(
                red ?? currentRed,
                green ?? currentGreen,
                blue ?? currentBlue,
                mode ?? _lightingSettings.EffectMode,
                brightness ?? _lightingSettings.MasterBrightness,
                speed ?? _lightingSettings.AnimationSpeed);
            ApplyPadColor(settings, paintAllKeys: true);
            BumpAgentRevision();
            return _statusText.Text ?? DescribeLightingSettings(_lightingSettings);
        });

    internal string AgentSetLed(int key, byte red, byte green, byte blue) =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            if (key is < 0 or > 15)
            {
                throw new InvalidOperationException("key must be 0 through 15.");
            }

            _ledColors[key] = new KeytronLegacyLedColor(red, green, blue);
            RefreshLedButtons();
            SelectLed(key);
            BumpAgentRevision();
            return $"Staged key {key + 1} LED {_ledColors[key]}.";
        });

    internal string AgentBlinkSos() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            BlinkSosAsync(confirm: false).GetAwaiter().GetResult();
            BumpAgentRevision();
            return _statusText.Text ?? "SOS blink finished.";
        });

    internal string AgentWriteLeds() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            WriteLedMapAsync(confirm: false).GetAwaiter().GetResult();
            BumpAgentRevision();
            return _statusText.Text ?? "Wrote LED map.";
        });

    internal string AgentStageMacro(int slot, string events) =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            if (slot is < 0 or > 15)
            {
                throw new InvalidOperationException("slot must be 0 through 15.");
            }

            _macroSlot.SelectedIndex = slot;
            _macroEvents.Text = events;
            StageSelectedMacro();
            BumpAgentRevision();
            return _macroSummary.Text ?? $"Staged macro {slot}.";
        });

    internal string AgentWriteMacros() =>
        InvokeAgent(() =>
        {
            EnsureLoaded();
            WriteMacrosAsync(confirm: false).GetAwaiter().GetResult();
            BumpAgentRevision();
            return _statusText.Text ?? "Wrote macros.";
        });

    internal string AgentVerify() =>
        InvokeAgent(() =>
        {
            if (_target is null || _legacySession is null)
            {
                RefreshDevices();
            }

            if (_legacySession is null)
            {
                throw new InvalidOperationException(
                    "The exact 6D7D:DCFC FeiMa F_K16 is not connected.");
            }

            ReadLegacyConfiguration();
            var view = CaptureAgentViewCore();
            if (!view.Loaded || view.Actions.Length != 25)
            {
                throw new InvalidOperationException("The F_K16 action table did not load.");
            }

            return
                $"verified connected={view.Connected} loaded={view.Loaded} " +
                $"pending={view.Pending} everyday={view.EverydayMatch} " +
                $"lighting={view.Lighting} macros={view.MacroCount} " +
                $"key1={view.Actions[0]}";
        });

    private MacroPadLabAgentView CaptureAgentViewCore()
    {
        var actions = _legacyMode && _legacyActions.Length == 25
            ? _legacyActions.Select(
                    (action, index) =>
                        $"{ActionLabel(index)}={action.Description} [{Convert.ToHexString(action.ToByteArray())}]")
                .ToArray()
            : [];
        var everyday = KeytronLegacyPresets.CreateEverydayMap();
        var everydayMatch = actions.Length == 25
            && Enumerable.Range(0, 25).All(index => _legacyActions[index] == everyday[index])
            ? "true"
            : "false";
        var activity = _activityLog.Text ?? string.Empty;
        var lastActivity = activity.Length <= 240
            ? activity
            : activity[^240..];

        return new MacroPadLabAgentView
        {
            Connected = _target is not null,
            Loaded = _legacyMode && _legacyActions.Length == 25,
            Status = _statusText.Text ?? string.Empty,
            SelectedSlot = _selectedAction,
            Pending = HasPendingChanges(),
            Revision = _agentRevision,
            Lighting = DescribeLightingSettings(_lightingSettings),
            LedMap = string.Join(" ", _ledColors.Select(color => Convert.ToHexString(color.ToByteArray()))),
            MacroCount = _macros?.Macros.Count(macro => !macro.IsEmpty) ?? 0,
            Actions = actions,
            EverydayMatch = everydayMatch,
            LastActivity = lastActivity.ReplaceLineEndings(" | "),
        };
    }

    private void TagAgentControls()
    {
        AgentProperties.SetId(_readButton, "pad.read");
        AgentProperties.SetId(_saveButton, "pad.writeSelected");
        AgentProperties.SetId(_stageEverydayButton, "pad.stageEveryday");
        AgentProperties.SetId(_stageSafeButton, "pad.stageSafe");
        AgentProperties.SetId(_writeAllButton, "pad.writeStaged");
        AgentProperties.SetId(_writeLightingButton, "pad.writeLighting");
        AgentProperties.SetId(_readLightingButton, "pad.readLighting");
        AgentProperties.SetId(_sosButton, "pad.sos");
        AgentProperties.SetId(_statusText, "pad.status");
    }

    private void EnsureLoaded()
    {
        if (_legacySession is null || !_legacyMode || _legacyActions.Length != 25)
        {
            throw new InvalidOperationException(
                "Read the factory F_K16 action table before this command.");
        }
    }

    private void BumpAgentRevision() => _agentRevision++;

    private void ApplyPadColor(KeytronLegacyLightingSettings settings, bool paintAllKeys)
    {
        if (_legacySession is null)
        {
            throw new InvalidOperationException(
                "Read the connected F_K16 configuration before applying lighting.");
        }

        var (red, green, blue) = settings.ToRgb();
        var custom = settings with
        {
            Mode = paintAllKeys
                ? (byte)KeytronLegacyLedEffectMode.AlwaysOn
                : (byte)KeytronLegacyLedEffectMode.Custom,
            Custom = true,
        };
        _legacyLighting = _legacySession.WriteLighting(custom);
        var liveLighting = _legacySession.ReadLighting();
        if (liveLighting.TryGetSettings(out var live))
        {
            custom = custom with
            {
                Mode = live.Mode,
                Brightness = live.Brightness,
                Speed = live.Speed,
            };
            if (live.Hue == custom.Hue
                && live.Saturation == custom.Saturation
                && live.Value == custom.Value)
            {
                custom = live;
            }
        }

        _legacyLighting = liveLighting;

        if (paintAllKeys)
        {
            var color = new KeytronLegacyLedColor(red, green, blue);
            _ledColors = Enumerable.Repeat(color, 16).ToArray();
            WriteAndVerifyLedMap(_ledColors);
            RefreshLedButtons();
            SelectLed(_selectedLed);
        }

        _lightingSettings = custom;
        ApplyLightingSettingsToEditor();
        SetStatus(
            $"Pad color applied: RGB {red}, {green}, {blue}.",
            Profile.AccentFillBrush);
        AppendDiagnostic(
            $"FACTORY LIGHTING WRITE: {_legacyLighting.RawHex}{Environment.NewLine}" +
            $"FACTORY LED MAP: {string.Join(" ", _ledColors.Select(color => Convert.ToHexString(color.ToByteArray())))}");
        UpdateRawKvp();
    }

    private async Task BlinkSosAsync(bool confirm = true)
    {
        if (_legacySession is null)
        {
            SetStatus("Read the F_K16 before blinking SOS.", Profile.WarningBrush);
            return;
        }

        if (confirm
            && !await ConfirmAsync(
                "Blink SOS?",
                "Blink blue blue blue, red red red, blue blue blue on the F_K16, then restore the current colors?"))
        {
            return;
        }

        var previousMap = _legacySession.ReadLedMap().ToArray();
        var previousLighting = _lightingSettings;
        var verified = new List<string>();
        try
        {
            SetStatus("Blinking SOS…", Profile.WarningBrush);
            var brightness = previousLighting.MasterBrightness is 0 or > KeytronLegacyLedEffect.MaxBrightness
                ? KeytronLegacyLedEffect.MaxBrightness
                : previousLighting.MasterBrightness;
            _legacySession.SelectCurrentLedEffect();

            for (var index = 0; index < SosBlinkPattern.Pulses.Count; index++)
            {
                var pulse = SosBlinkPattern.Pulses[index];
                var started = Environment.TickCount64;
                ShowSosColor(pulse.Color, brightness);
                verified.Add(
                    $"{pulse.Letter}:{Convert.ToHexString(pulse.Color.ToByteArray())}");
                SleepRemaining(started, pulse.OnMilliseconds);
                started = Environment.TickCount64;
                ShowSosOff();
                if (index < SosBlinkPattern.Pulses.Count - 1)
                {
                    var next = SosBlinkPattern.Pulses[index + 1];
                    SleepRemaining(
                        started,
                        next.Letter == pulse.Letter
                            ? SosBlinkPattern.GapMilliseconds
                            : SosBlinkPattern.LetterGapMilliseconds);
                }
                else
                {
                    SleepRemaining(started, SosBlinkPattern.GapMilliseconds);
                }
            }

            ApplyPadColor(previousLighting, paintAllKeys: false);
            RestoreSosLedMap(previousMap);
            var summary = "SOS " + string.Join(" ", verified);
            SetStatus(summary + " restored.", Profile.AccentFillBrush);
            AppendDiagnostic(summary);
            AppendActivity(summary);
            UpdateRawKvp();
        }
        catch (Exception exception)
        {
            try
            {
                ApplyPadColor(previousLighting, paintAllKeys: false);
                RestoreSosLedMap(previousMap);
            }
            catch (Exception restoreException)
            {
                AppendDiagnostic(restoreException.ToString());
            }

            SetStatus($"SOS blink failed: {exception.Message}", Profile.DangerBrush);
            AppendDiagnostic(exception.ToString());
        }
    }

    private void ShowSosColor(KeytronLegacyLedColor color, byte brightness)
    {
        if (_legacySession is null)
        {
            throw new InvalidOperationException("The F_K16 session is closed.");
        }

        var lighting = KeytronLegacyLightingSettings.FromRgb(
            color.Red,
            color.Green,
            color.Blue,
            (byte)KeytronLegacyLedEffectMode.AlwaysOn,
            brightness,
            0);
        _legacySession.WriteLighting(lighting);
        _ledColors = Enumerable.Repeat(color, 16).ToArray();
        RefreshLedButtons();
    }

    private void ShowSosOff()
    {
        if (_legacySession is null)
        {
            throw new InvalidOperationException("The F_K16 session is closed.");
        }

        _legacySession.WriteLighting(
            new KeytronLegacyLightingSettings(
                (byte)KeytronLegacyLedEffectMode.Off,
                0,
                0,
                true,
                0,
                0,
                0));
    }

    private static void SleepRemaining(long startedTick, int milliseconds)
    {
        var remaining = milliseconds - (int)(Environment.TickCount64 - startedTick);
        if (remaining > 0)
        {
            Thread.Sleep(remaining);
        }
    }

    private void WriteAndVerifyLedMap(IReadOnlyList<KeytronLegacyLedColor> colors)
    {
        if (_legacySession is null)
        {
            throw new InvalidOperationException("The F_K16 session is closed.");
        }

        _legacySession.WriteLedMap(colors);
        var verified = _legacySession.ReadLedMap();
        if (verified.Count != colors.Count
            || verified.Where((item, index) => item != colors[index]).Any())
        {
            throw new InvalidOperationException(
                "LED map readback did not match the requested colors.");
        }

        _legacySession.WriteLedMap(verified);
        _ledColors = verified.ToArray();
    }

    private void RestoreSosLedMap(IReadOnlyList<KeytronLegacyLedColor> colors)
    {
        if (_legacySession is null)
        {
            throw new InvalidOperationException("The F_K16 session is closed.");
        }

        _legacySession.WriteLedMap(colors);
        _ledColors = colors.ToArray();
        RefreshLedButtons();
        SelectLed(_selectedLed);
    }
}
