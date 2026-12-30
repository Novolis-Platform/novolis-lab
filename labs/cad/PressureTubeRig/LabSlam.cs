namespace PressureTubeRig;

/// <summary>
/// Integrates the imported accelerator, self-closing ball-bearing hinges, and slam leaf from measured forces.
/// </summary>
internal sealed class LabSlam
{
    private readonly LabMeasurements _lab;
    private readonly bool _magnetArmed;
    private bool _magnetReleased;
    private double _capsuleM;
    private double _pinM;
    private double _pinV;
    private double _plungerM;
    private double _plungerV;
    private double _angle;
    private double _omega;
    private bool _dogs;

    public LabSlam(LabMeasurements lab, bool magnetArmed = true)
    {
        _lab = lab;
        _magnetArmed = magnetArmed;
        _angle = Math.PI * 0.5;
    }

    public SlamShutState State(double aftPa)
    {
        var open = (float)Math.Clamp(_angle / (Math.PI * 0.5), 0.0, 1.0);
        var expand = (float)Math.Clamp(_capsuleM / AccelImport.CapsuleExpand, 0.0, 1.0);
        var pins = (float)Math.Clamp(_pinM / AccelImport.PinWithdraw, 0.0, 1.0);
        var fire = (float)Math.Clamp(_plungerM / Math.Max(AccelImport.Stroke, _lab.EmergencyStrokeM), 0.0, 1.0);
        var held = open > 0.98f && pins < 0.05f && _magnetArmed;
        var tripped = pins >= 0.95f;
        return new SlamShutState(open, held, tripped, _dogs, (float)(aftPa / 1000.0), expand, pins, fire);
    }

    public void Step(double dt, double aftPa, double cabinPa)
    {
        var sensePa = aftPa;
        var capsuleForce = (_lab.CapsuleAreaM2 * (LabAir.CabinFillPa - sensePa));
        var pinResist = _lab.SearReleaseN;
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
        var stroke = Math.Max(AccelImport.Stroke, _lab.EmergencyStrokeM);
        var leafClearM = Math.Max(0.0, (Math.PI * 0.5 - _angle) * _lab.LeafArmM);
        if (pinsClear && _plungerM < stroke)
        {
            var springForce = _lab.SpringRateNPerM * Math.Max(0.0, stroke - _plungerM + 0.004);
            var plungerAcc = springForce / Math.Max(_lab.PlungerMassKg, 1e-4);
            _plungerV += plungerAcc * dt;
            var plungerLimit = Math.Min(stroke, leafClearM + AccelImport.ArmedGapM);
            _plungerM = Math.Clamp(_plungerM + _plungerV * dt, 0.0, plungerLimit);
            if (_plungerM >= plungerLimit - 1e-9 && _plungerV > 0.0)
                _plungerV = 0.0;
        }

        var strikeN = pinsClear ? _lab.SpringArmedForceN : 0.0;
        if (_magnetArmed && strikeN >= _lab.MagnetHoldN)
            _magnetReleased = true;
        var hingeClose = _lab.HingeCount * _lab.HingeRateNmPerRad * (_angle + LabAir.HingePreloadRad);
        var magnetTorque = _lab.MagnetHoldN * _lab.LeafArmM;
        var magnetHolds = _magnetArmed && !_magnetReleased && _angle > 1.40 && hingeClose < magnetTorque;
        var contactRad = RigSpec.SlamGasketThickM / Math.Max(_lab.LeafArmM, 1e-3);
        var seatRad = RigSpec.GasketSqueezeM / Math.Max(_lab.LeafArmM, 1e-3);
        if (_dogs)
        {
            _angle = 0.0;
            _omega = 0.0;
        }
        else if (magnetHolds)
        {
            _omega = 0.0;
        }
        else
        {
            var driveStroke = Math.Max(AccelImport.Stroke, _lab.EmergencyStrokeM);
            var plungerContact = pinsClear && _plungerM > 0.0 && leafClearM <= driveStroke && _angle > 0.02;
            var plungerTorque = plungerContact ? strikeN * _lab.LeafArmM : 0.0;
            var pressureTorque = (cabinPa - aftPa) * _lab.LeafAreaM2 * _lab.LeafArmM * Math.Sin(_angle);
            var crushTorque = _angle < contactRad ? _lab.GasketCrushNm * (1.0 - _angle / contactRad) : 0.0;
            var dogTorque = _angle <= contactRad && _lab.DogContact ? _lab.DogTorqueNm : 0.0;
            var drive = -plungerTorque - pressureTorque - hingeClose + crushTorque - dogTorque;
            if (Math.Abs(_omega) < 1e-6 && Math.Abs(drive) <= _lab.HingeFrictionNm)
            {
                _omega = 0.0;
            }
            else
            {
                var friction = Math.Abs(_omega) < 1e-6 ? Math.Sign(drive) * _lab.HingeFrictionNm : Math.Sign(_omega) * _lab.HingeFrictionNm;
                var torque = drive - friction;
                _omega += torque / Math.Max(_lab.LeafInertiaKgM2, 1e-3) * dt;
                _angle = Math.Clamp(_angle + _omega * dt, 0.0, Math.PI * 0.5);
                if (_angle <= 0.0)
                {
                    _angle = 0.0;
                    _omega = 0.0;
                }

                if (_angle >= Math.PI * 0.5 && _omega > 0.0)
                    _omega = 0.0;
            }
        }

        if (_angle <= seatRad && _lab.DogContact && _lab.DogTorqueNm >= _lab.GasketCrushNm)
            _dogs = true;
    }
}
