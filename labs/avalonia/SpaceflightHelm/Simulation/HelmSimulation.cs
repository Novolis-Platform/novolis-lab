using System.Numerics;
using SpaceflightHelm.Driver;

namespace SpaceflightHelm.Simulation;

/// <summary>Headless 120 Hz flight tick for Helm Dart.</summary>
public sealed class HelmSimulation
{
    public const double PhysicsDt = 1.0 / 120.0;
    public const int MaxCatchUpSteps = 8;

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

    public HelmSimulation(HelmDartDefinition? craft = null)
    {
        _craft = craft ?? HelmDartDefinition.Instance;
        _thrusts = new double[_craft.Thrusters.Count];
    }

    public HelmDartDefinition Craft => _craft;
    public bool Paused => _paused;
    public long Tick => _tick;

    public void Reset()
    {
        _body.Position = Vector3.Zero;
        _body.Velocity = Vector3.Zero;
        _body.Orientation = Quaternion.Identity;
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
        Array.Clear(_thrusts);
    }

    public void SetPaused(bool paused) => _paused = paused;

    public void Step(HelmInput input)
    {
        if (_paused)
            return;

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
        HelmIntegrator.Step(_body, _craft, _deliveredForce, _deliveredTorque, PhysicsDt);
        _tick++;
    }

    public HelmSnapshot Capture() =>
        new(
            _tick,
            _paused,
            _body.Position,
            Quaternion.Normalize(_body.Orientation),
            QuaternionAngularInverseRotate(_body.Velocity, _body.Orientation),
            _body.AngularVelocityBody,
            _lastInput,
            _requestedForce,
            _deliveredForce,
            _requestedTorque,
            _deliveredTorque,
            _craft.EngineRatedN <= 0 ? 0 : _engineCmd / _craft.EngineRatedN,
            _craft.EngineRatedN <= 0 ? 0 : _engineAct / _craft.EngineRatedN);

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

    private static Vector3 QuaternionAngularInverseRotate(Vector3 world, Quaternion orientation) =>
        Vector3.Transform(world, Quaternion.Inverse(Quaternion.Normalize(orientation)));
}
