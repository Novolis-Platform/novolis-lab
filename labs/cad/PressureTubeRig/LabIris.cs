namespace PressureTubeRig;

/// <summary>
/// Integrates the 24 iris leaf motors against spindle friction from measured ΔP.
/// Swing is in the door plane, so pressure does not supply a closing torque.
/// Locks latch only when the measured lock faces contact the seated leaves.
/// </summary>
internal sealed class LabIris
{
    public const float SwingRad = 46.5f * MathF.PI / 180f;

    private readonly IrisHardwareFrame _hardware;
    private readonly double _motorTorqueNm;
    private readonly double _inertiaKgM2;
    private double _angle = SwingRad;
    private double _omega;
    private bool _commandedClose;
    private bool _locked;

    public LabIris(IrisHardwareFrame hardware)
    {
        _hardware = hardware;
        _motorTorqueNm = IrisHardware.MotorTorqueNm(hardware);
        var arm = Math.Max(0.05, hardware.MeanArmM);
        _inertiaKgM2 = Math.Max(1e-4, hardware.MeanMassKg * arm * arm);
    }

    public IrisDriveState State(double faultPa, double cabinPa)
    {
        var open = (float)System.Math.Clamp(_angle / SwingRad, 0.0, 1.0);
        var position = 10f + 90f * open;
        var delta = (float)((cabinPa - faultPa) / 1000.0);
        return new IrisDriveState(
            open,
            position,
            _commandedClose,
            open <= 0.02f,
            _locked,
            (float)_motorTorqueNm,
            (float)FrictionTorque(faultPa, cabinPa),
            delta);
    }

    public void CommandClose() => _commandedClose = true;

    public void Step(double dt, double faultPa, double cabinPa)
    {
        if (_locked)
        {
            _angle = 0.0;
            _omega = 0.0;
            return;
        }

        var friction = FrictionTorque(faultPa, cabinPa);
        var drive = 0.0;
        if (_commandedClose)
            drive -= _motorTorqueNm;
        if (_angle > 1e-6 && !_commandedClose)
            drive += 0.0;

        var resisting = Math.Sign(_omega) * friction;
        if (Math.Abs(_omega) < 1e-5)
        {
            if (Math.Abs(drive) <= friction)
            {
                _omega = 0.0;
                TryLock();
                return;
            }

            resisting = Math.Sign(drive) * friction;
        }

        var alpha = (drive - resisting) / _inertiaKgM2;
        _omega += alpha * dt;
        _angle += _omega * dt;
        if (_angle <= 0.0)
        {
            _angle = 0.0;
            if (_omega < 0.0)
                _omega = 0.0;
        }
        else if (_angle >= SwingRad)
        {
            _angle = SwingRad;
            if (_omega > 0.0)
                _omega = 0.0;
        }

        TryLock();
    }

    private void TryLock()
    {
        if (_commandedClose && _angle <= 0.002 && _hardware.LockContact)
            _locked = true;
    }

    private double FrictionTorque(double faultPa, double cabinPa)
    {
        var preload = LabAir.BearingPreloadN;
        var pressureN = Math.Abs(cabinPa - faultPa) * _hardware.MeanLeafAreaM2;
        var radius = Math.Max(1e-4, _hardware.MeanSpindleDiameterM * 0.5);
        return LabAir.IrisSpindleMu * (preload + pressureN) * radius;
    }
}
