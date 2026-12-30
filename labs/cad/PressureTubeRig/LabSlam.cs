namespace PressureTubeRig;

/// <summary>
/// Integrates the imported accelerator and slam leaf from measured forces.
/// </summary>
internal sealed class LabSlam
{
    private readonly LabMeasurements _lab;
    private double _capsuleM;
    private double _pinM;
    private double _pinV;
    private double _plungerM;
    private double _plungerV;
    private double _angle;
    private double _omega;
    private bool _dogs;

    public LabSlam(LabMeasurements lab)
    {
        _lab = lab;
        _angle = Math.PI * 0.5;
    }

    public SlamShutState State(double aftPa)
    {
        var open = (float)Math.Clamp(_angle / (Math.PI * 0.5), 0.0, 1.0);
        var expand = (float)Math.Clamp(_capsuleM / AccelImport.CapsuleExpand, 0.0, 1.0);
        var pins = (float)Math.Clamp(_pinM / AccelImport.PinWithdraw, 0.0, 1.0);
        var fire = (float)Math.Clamp(_plungerM / AccelImport.Stroke, 0.0, 1.0);
        var held = open > 0.98f && pins < 0.05f;
        var tripped = pins >= 0.95f;
        return new SlamShutState(open, held, tripped, _dogs, (float)(aftPa / 1000.0), expand, pins, fire);
    }

    public void Step(double dt, double aftPa, double cabinPa)
    {
        var sensePa = aftPa;
        var capsuleForce = (_lab.CapsuleAreaM2 * (LabAir.CabinFillPa - sensePa));
        var pinResist = LabAir.PinFriction * _lab.SpringArmedForceN;
        if (_pinM < AccelImport.PinWithdraw)
        {
            var pinAcc = (capsuleForce - pinResist) / Math.Max(_lab.PinMassKg + _lab.CapsuleMassKg, 1e-4);
            _pinV += pinAcc * dt;
            if (_pinV < 0.0 && _pinM <= 0.0)
                _pinV = 0.0;
            _pinM = Math.Clamp(_pinM + _pinV * dt, 0.0, AccelImport.PinWithdraw);
            _capsuleM = Math.Clamp(_pinM / AccelImport.PinWithdraw * AccelImport.CapsuleExpand, 0.0, AccelImport.CapsuleExpand);
        }

        var pinsClear = _pinM >= AccelImport.PinWithdraw * 0.95;
        if (pinsClear && _plungerM < AccelImport.Stroke)
        {
            var springForce = _lab.SpringRateNPerM * Math.Max(0.0, AccelImport.Stroke - _plungerM + 0.004);
            var plungerAcc = springForce / Math.Max(_lab.PlungerMassKg, 1e-4);
            _plungerV += plungerAcc * dt;
            _plungerM = Math.Clamp(_plungerM + _plungerV * dt, 0.0, AccelImport.Stroke);
        }

        var plungerForce = pinsClear ? _lab.SpringArmedForceN * Math.Max(0.0, 1.0 - _plungerM / AccelImport.Stroke) : 0.0;
        var magnetHolds = _angle > 1.40 && plungerForce < _lab.MagnetHoldN;
        if (!magnetHolds)
        {
            var plungerTorque = _plungerM > 0.0 && _angle > 0.02 ? plungerForce * _lab.LeafArmM : 0.0;
            var pressureTorque = (cabinPa - aftPa) * _lab.LeafAreaM2 * _lab.LeafArmM * Math.Sin(_angle);
            var torque = plungerTorque + pressureTorque;
            _omega += torque / Math.Max(_lab.LeafInertiaKgM2, 1e-3) * dt;
            _angle = Math.Clamp(_angle + _omega * dt, 0.0, Math.PI * 0.5);
            if (_angle <= 0.0)
            {
                _angle = 0.0;
                _omega = 0.0;
            }
        }

        if (_angle < 0.02)
            _dogs = true;
    }
}
