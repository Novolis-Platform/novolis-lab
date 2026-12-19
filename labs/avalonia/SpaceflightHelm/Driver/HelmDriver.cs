using System.Numerics;

namespace SpaceflightHelm.Driver;

/// <summary>Merges keyboard and panel sources into one HelmInput.</summary>
public sealed class HelmDriver
{
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private Vector3 _panelTranslation;
    private Vector3 _panelRotation;
    private bool _panelVerticalEnable;
    private bool _panelAnalogZ;
    private double _engineThrottle;
    private double _engineGain = 1;
    private double _translationGain = 1;
    private double _rotationGain = 1;
    private bool _paused;
    private bool _resumeArmed;
    private bool _focusLost;

    public bool Paused => _paused;
    public bool ResumeArmed => _resumeArmed;
    public double EngineThrottle => _engineThrottle;
    public double EngineGain => _engineGain;
    public double TranslationGain => _translationGain;
    public double RotationGain => _rotationGain;

    public void SetKey(string key, bool down)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;
        if (down)
            _keys.Add(key);
        else
            _keys.Remove(key);
    }

    public void SetPanelTranslation(float fwd, float port, float up, bool verticalEnable, bool analogZ)
    {
        _panelTranslation = new Vector3(fwd, port, up);
        _panelVerticalEnable = verticalEnable;
        _panelAnalogZ = analogZ;
    }

    public void SetPanelRotation(float roll, float pitch, float yaw) =>
        _panelRotation = new Vector3(roll, pitch, yaw);

    public void NudgeEngine(double delta) =>
        _engineThrottle = Math.Clamp(_engineThrottle + delta, 0, 1);

    public void SetEngineThrottle(double throttle) =>
        _engineThrottle = Math.Clamp(throttle, 0, 1);

    public void NudgeGain(GainChannel channel, double delta)
    {
        switch (channel)
        {
            case GainChannel.Engine:
                _engineGain = Math.Clamp(_engineGain + delta, 0, 1);
                break;
            case GainChannel.Translation:
                _translationGain = Math.Clamp(_translationGain + delta, 0, 1);
                break;
            default:
                _rotationGain = Math.Clamp(_rotationGain + delta, 0, 1);
                break;
        }
    }

    public void NotifyFocusLost()
    {
        _focusLost = true;
        _paused = true;
        _resumeArmed = false;
        ClearMomentary();
    }

    public void NotifyFocusRestored()
    {
        _focusLost = false;
        _resumeArmed = true;
    }

    public bool TryResume()
    {
        if (!_paused)
            return true;
        if (_focusLost || !_resumeArmed)
            return false;
        _paused = false;
        _resumeArmed = false;
        return true;
    }

    public void Pause()
    {
        _paused = true;
        _resumeArmed = true;
        ClearMomentary();
    }

    public void ResetControls()
    {
        ClearMomentary();
        _engineThrottle = 0;
        _engineGain = 1;
        _translationGain = 1;
        _rotationGain = 1;
        _paused = false;
        _resumeArmed = false;
        _focusLost = false;
    }

    public HelmInput Sample()
    {
        if (!_paused)
        {
            if (_keys.Contains("PageUp"))
                NudgeEngine(1.0 / 120.0);
            if (_keys.Contains("PageDown"))
                NudgeEngine(-1.0 / 120.0);
        }

        var keyFwd = Axis("W", "S");
        var keyPort = Axis("A", "D");
        var keyUp = Axis("R", "F");
        var keyZEnable = _keys.Contains("R") || _keys.Contains("F");
        var keyRoll = Axis("Right", "Left");
        var keyPitch = Axis("Down", "Up");
        var keyYaw = Axis("Q", "E");

        var translation = new Vector3(
            Larger(_panelTranslation.X, keyFwd),
            Larger(_panelTranslation.Y, keyPort),
            0);
        var rotation = new Vector3(
            Larger(_panelRotation.X, keyRoll),
            Larger(_panelRotation.Y, keyPitch),
            Larger(_panelRotation.Z, keyYaw));

        var analogZ = _panelAnalogZ ? _panelTranslation.Z : 0f;
        var gatedPanelZ = _panelVerticalEnable ? analogZ : 0f;
        translation.Z = Larger(gatedPanelZ, keyUp);
        var verticalEnable = keyZEnable || _panelVerticalEnable || Math.Abs(translation.Z) < 1e-4f;

        if (_paused)
        {
            translation = Vector3.Zero;
            rotation = Vector3.Zero;
            verticalEnable = false;
        }

        return new HelmInput(
            translation,
            rotation,
            verticalEnable,
            _engineThrottle,
            _engineGain,
            _translationGain,
            _rotationGain).Clamp();
    }

    private void ClearMomentary()
    {
        _keys.Clear();
        _panelTranslation = Vector3.Zero;
        _panelRotation = Vector3.Zero;
        _panelVerticalEnable = false;
        _panelAnalogZ = false;
    }

    private float Axis(string positive, string negative)
    {
        var value = 0f;
        if (_keys.Contains(positive))
            value += 1f;
        if (_keys.Contains(negative))
            value -= 1f;
        return value;
    }

    private static float Larger(float a, float b) => Math.Abs(a) >= Math.Abs(b) ? a : b;
}
