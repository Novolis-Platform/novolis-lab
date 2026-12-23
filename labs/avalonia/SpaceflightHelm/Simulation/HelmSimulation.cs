using System.Numerics;
using SpaceflightHelm.Driver;

namespace SpaceflightHelm.Simulation;

/// <summary>Headless 120 Hz flight tick for the Training craft training hull.</summary>
public sealed class HelmSimulation
{
    public const double PhysicsDt = 1.0 / 120.0;
    public const int MaxCatchUpSteps = 24;

    private readonly HelmDartDefinition _craft;
    private readonly HelmBodyState _body = new();
    private readonly double[] _thrusts;
    private HelmInput _lastInput = HelmInput.Neutral;
    private Vector3 _requestedForce;
    private Vector3 _deliveredForce;
    private Vector3 _requestedTorque;
    private Vector3 _deliveredTorque;
    private double _engineCmd;
    private double _engineAct;
    private long _tick;
    private bool _paused;
    private bool _docked;
    private HelmDockContact _contact = HelmDockContact.None;
    private HelmDockContact _touch = HelmDockContact.None;
    private HelmScenarioKind _scenario = HelmScenarioKind.Dock;
    private double _propellantKg;
    private double _propellantUsedKg;

    public HelmSimulation(HelmDartDefinition? craft = null)
    {
        _craft = craft ?? new HelmDartDefinition();
        _thrusts = new double[_craft.Thrusters.Count];
        Reset();
    }

    public HelmDartDefinition Craft => _craft;
    public bool Paused => _paused;
    public long Tick => _tick;
    public HelmScenarioKind Scenario => _scenario;
    public HelmMassKind MassKind => _craft.MassKind;
    public bool Docked => _docked;
    public double PropellantKg => _propellantKg;

    public void SetMass(HelmMassKind kind)
    {
        _craft.ApplyMass(kind);
        RefillPropellant();
    }

    public void SetScenario(HelmScenarioKind scenario)
    {
        _scenario = scenario;
        Reset();
    }

    public void Reset()
    {
        if (_scenario == HelmScenarioKind.Dock)
        {
            _body.Position = HelmDockingTarget.ApproachStart;
            _body.Orientation = Quaternion.Identity;
        }
        else
        {
            _body.Position = Vector3.Zero;
            _body.Orientation = Quaternion.Identity;
        }

        _body.Velocity = Vector3.Zero;
        _body.AngularVelocityBody = Vector3.Zero;
        _lastInput = HelmInput.Neutral;
        _requestedForce = Vector3.Zero;
        _deliveredForce = Vector3.Zero;
        _requestedTorque = Vector3.Zero;
        _deliveredTorque = Vector3.Zero;
        _engineCmd = 0;
        _engineAct = 0;
        _tick = 0;
        _paused = false;
        _docked = false;
        _contact = HelmDockContact.None;
        _touch = HelmDockContact.None;
        Array.Clear(_thrusts);
        RefillPropellant();
    }

    private void RefillPropellant()
    {
        _propellantKg = _craft.PropellantCapacityKg;
        _propellantUsedKg = 0;
    }

    public bool TryEngageClamps()
    {
        if (_docked)
            return true;

        var snap = Capture();
        if (!snap.Target.CaptureReady)
            return false;

        _contact = _touch.HasSample ? _touch with { Frozen = true } : MeasureContact(frozen: true);
        _docked = true;
        HoldDocked();
        return true;
    }

    public bool ReleaseClamps()
    {
        if (!_docked)
            return false;

        _docked = false;
        _contact = HelmDockContact.None;
        _touch = HelmDockContact.None;
        HoldDocked();
        _body.Velocity = -HelmDockingTarget.ApproachAxis * HelmDockingTarget.ReleasePushMps;
        return true;
    }

    internal void Place(Vector3 position, Quaternion orientation, Vector3 worldVelocity)
    {
        _docked = false;
        _body.Position = position;
        _body.Orientation = Quaternion.Normalize(orientation);
        _body.Velocity = worldVelocity;
        _body.AngularVelocityBody = Vector3.Zero;
    }

    public void SetPaused(bool paused) => _paused = paused;

    public void Step(HelmInput input)
    {
        if (_paused)
            return;

        if (_docked)
        {
            _lastInput = HelmInput.Neutral;
            HoldDocked();
            Array.Clear(_thrusts);
            _requestedForce = Vector3.Zero;
            _deliveredForce = Vector3.Zero;
            _requestedTorque = Vector3.Zero;
            _deliveredTorque = Vector3.Zero;
            _engineCmd = 0;
            _engineAct = 0;
            _tick++;
            return;
        }

        _lastInput = input.Clamp();
        HelmCommandShaper.Shape(_craft, _lastInput, out _requestedForce, out _requestedTorque, out _engineCmd);
        var bodyVelocity = QuaternionAngularInverseRotate(_body.Velocity, _body.Orientation);
        HelmSasAssist.Apply(
            _craft,
            bodyVelocity,
            _body.AngularVelocityBody,
            _lastInput,
            ref _requestedForce,
            ref _requestedTorque);
        HelmAllocator.Allocate(
            _craft,
            _requestedForce,
            _requestedTorque,
            _engineCmd,
            _thrusts,
            out _deliveredForce,
            out _deliveredTorque,
            out _engineAct);
        BurnPropellant();
        HelmIntegrator.Step(_body, _craft, _deliveredForce, _deliveredTorque, PhysicsDt);
        var incoming = MeasureContact(frozen: false);
        var hit = HelmStationCollision.Resolve(_body);
        if (hit.CollarPlane && (!_touch.HasSample || incoming.RelativeSpeedMps >= _touch.RelativeSpeedMps))
            _touch = incoming;
        else if (_touch.HasSample)
        {
            var range = HelmDockingTarget.Solve(
                _body.Position,
                _body.Orientation,
                QuaternionAngularInverseRotate(_body.Velocity, _body.Orientation),
                _body.AngularVelocityBody,
                locked: false).RangeM;
            if (range > 0.35f)
                _touch = HelmDockContact.None;
        }
        _tick++;
    }

    public HelmSnapshot Capture()
    {
        var orientation = Quaternion.Normalize(_body.Orientation);
        var bodyVelocity = QuaternionAngularInverseRotate(_body.Velocity, orientation);
        var worldVelocity = Vector3.Transform(bodyVelocity, orientation);
        var target = HelmDockingTarget.Solve(
            _body.Position,
            orientation,
            bodyVelocity,
            _body.AngularVelocityBody,
            _docked);
        return new HelmSnapshot(
            _tick,
            _paused,
            _body.Position,
            orientation,
            bodyVelocity,
            _body.AngularVelocityBody,
            _lastInput,
            _requestedForce,
            _deliveredForce,
            _requestedTorque,
            _deliveredTorque,
            _craft.EngineRatedN <= 0 ? 0 : _engineCmd / _craft.EngineRatedN,
            _craft.EngineRatedN <= 0 ? 0 : _engineAct / _craft.EngineRatedN,
            _craft.MassKind,
            _scenario,
            target,
            CaptureThrusters(),
            worldVelocity,
            InertialEulerDeg(orientation),
            ContactSample(),
            _propellantKg,
            _craft.PropellantCapacityKg,
            _propellantUsedKg);
    }

    private void BurnPropellant()
    {
        var thrustN = 0.0;
        for (var i = 0; i < _thrusts.Length; i++)
            thrustN += _thrusts[i];

        if (thrustN <= 0)
            return;

        var exhaust = HelmDartDefinition.IspSeconds * 9.80665;
        var needKg = thrustN * PhysicsDt / exhaust;
        if (_propellantKg <= 1e-6)
        {
            Array.Clear(_thrusts);
            _deliveredForce = Vector3.Zero;
            _deliveredTorque = Vector3.Zero;
            _engineAct = 0;
            _propellantKg = 0;
            return;
        }

        if (needKg > _propellantKg)
        {
            var scale = _propellantKg / needKg;
            for (var i = 0; i < _thrusts.Length; i++)
                _thrusts[i] *= scale;
            _deliveredForce *= (float)scale;
            _deliveredTorque *= (float)scale;
            _engineAct *= scale;
            needKg = _propellantKg;
        }

        _propellantKg -= needKg;
        _propellantUsedKg += needKg;
    }

    private HelmDockContact ContactSample()
    {
        if (_docked)
            return _contact;
        if (_touch.HasSample)
            return _touch;
        return MeasureContact(frozen: false);
    }

    private HelmDockContact MeasureContact(bool frozen)
    {
        var orientation = Quaternion.Normalize(_body.Orientation);
        var bodyVelocity = QuaternionAngularInverseRotate(_body.Velocity, orientation);
        var worldVelocity = Vector3.Transform(bodyVelocity, orientation);
        return HelmDockContactMeter.Measure(
            _body.Position,
            orientation,
            worldVelocity,
            _body.AngularVelocityBody,
            _craft.MassKg,
            frozen);
    }

    public static HelmSnapshot[] Replay(IReadOnlyList<HelmInput> inputs, HelmDartDefinition? craft = null)
    {
        var sim = new HelmSimulation(craft);
        var frames = new HelmSnapshot[inputs.Count];
        for (var i = 0; i < inputs.Count; i++)
        {
            sim.Step(inputs[i]);
            frames[i] = sim.Capture();
        }

        return frames;
    }

    private void HoldDocked()
    {
        _body.Position = HelmDockingTarget.DockedPosition;
        _body.Orientation = HelmDockingTarget.DockedOrientation;
        _body.Velocity = Vector3.Zero;
        _body.AngularVelocityBody = Vector3.Zero;
    }

    private HelmThrusterSample[] CaptureThrusters()
    {
        var samples = new HelmThrusterSample[_craft.Thrusters.Count];
        for (var i = 0; i < samples.Length; i++)
        {
            var thruster = _craft.Thrusters[i];
            var thrust = _thrusts[i];
            var fraction = thruster.MaxThrustN <= 0 ? 0 : thrust / thruster.MaxThrustN;
            samples[i] = new HelmThrusterSample(
                thruster.Id,
                thrust,
                thruster.MaxThrustN,
                fraction,
                fraction >= 0.98);
        }

        return samples;
    }

    private static Vector3 InertialEulerDeg(Quaternion orientation)
    {
        var q = Quaternion.Normalize(orientation);
        var sinp = 2f * ((q.W * q.Y) - (q.Z * q.X));
        float pitch, roll, yaw;
        if (MathF.Abs(sinp) >= 0.999f)
        {
            pitch = MathF.CopySign(MathF.PI / 2f, sinp);
            roll = 0f;
            yaw = MathF.Atan2(2f * ((q.W * q.Z) + (q.X * q.Y)), 1f - (2f * ((q.Y * q.Y) + (q.Z * q.Z))));
        }
        else
        {
            pitch = MathF.Asin(sinp);
            roll = MathF.Atan2(2f * ((q.W * q.X) + (q.Y * q.Z)), 1f - (2f * ((q.X * q.X) + (q.Y * q.Y))));
            yaw = MathF.Atan2(2f * ((q.W * q.Z) + (q.X * q.Y)), 1f - (2f * ((q.Y * q.Y) + (q.Z * q.Z))));
        }

        const float radToDeg = 180f / MathF.PI;
        return new Vector3(roll * radToDeg, pitch * radToDeg, yaw * radToDeg);
    }

    private static Vector3 QuaternionAngularInverseRotate(Vector3 world, Quaternion orientation) =>
        Vector3.Transform(world, Quaternion.Inverse(Quaternion.Normalize(orientation)));
}
