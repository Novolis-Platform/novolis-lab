namespace PressureTubeRig;

/// <summary>
/// Integrates the two sliding leaves along the measured guides.
/// Pressure acts across the leaves, so differential pressure raises guide friction.
/// Dogs latch only when the leaves are seated and the measured dog faces contact.
/// </summary>
internal sealed class LabSlide
{
    private readonly SlideHardwareFrame _hardware;
    private readonly double _massKg;
    private readonly double _forceN;
    private double _travelM;
    private double _speedM;
    private bool _commandedClose;
    private bool _dogs;

    public LabSlide(SlideHardwareFrame hardware)
    {
        _hardware = hardware;
        _massKg = Math.Max(1.0, hardware.PortMassKg + hardware.StarboardMassKg);
        _forceN = SlideHardware.MotorForceN(hardware);
        _travelM = 0.0;
    }

    public SlideDriveState State(double faultPa, double cabinPa)
    {
        var travel = Math.Max(1e-4, _hardware.TravelM);
        var open = (float)System.Math.Clamp(1.0 - _travelM / travel, 0.0, 1.0);
        return new SlideDriveState(
            open,
            _commandedClose,
            open <= 0.02f,
            _dogs,
            (float)_forceN,
            (float)FrictionN(faultPa, cabinPa),
            (float)((cabinPa - faultPa) / 1000.0));
    }

    public void CommandClose() => _commandedClose = true;

    public void Step(double dt, double faultPa, double cabinPa)
    {
        if (_dogs)
        {
            _travelM = _hardware.TravelM;
            _speedM = 0.0;
            return;
        }

        var friction = FrictionN(faultPa, cabinPa);
        var drive = _commandedClose ? _forceN : 0.0;
        var resisting = Math.Sign(_speedM) * friction;
        if (Math.Abs(_speedM) < 1e-5)
        {
            if (Math.Abs(drive) <= friction)
            {
                _speedM = 0.0;
                TryDog();
                return;
            }

            resisting = Math.Sign(drive) * friction;
        }

        var acc = (drive - resisting) / _massKg;
        _speedM += acc * dt;
        _travelM += _speedM * dt;
        if (_travelM >= _hardware.TravelM)
        {
            _travelM = _hardware.TravelM;
            if (_speedM > 0.0)
                _speedM = 0.0;
        }
        else if (_travelM <= 0.0)
        {
            _travelM = 0.0;
            if (_speedM < 0.0)
                _speedM = 0.0;
        }

        TryDog();
    }

    private void TryDog()
    {
        if (_commandedClose && _travelM >= _hardware.TravelM - 0.001 && _hardware.DogContact && _hardware.SteelSeatContact && _hardware.KeeperContact)
            _dogs = true;
    }

    private double FrictionN(double faultPa, double cabinPa)
    {
        var preload = LabAir.BearingPreloadN;
        var pressureN = Math.Abs(cabinPa - faultPa) * _hardware.LeafAreaM2;
        return LabAir.SlideGuideMu * (preload + pressureN);
    }
}
