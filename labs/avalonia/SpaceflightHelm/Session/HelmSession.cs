using Novolis.Physics.Motion;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.Session;

public sealed class HelmSession
{
    private readonly object _gate = new();
    private FixedStepAccumulator _accumulator = new(HelmSimulation.PhysicsDt);
    private readonly HelmDriver _driver = new();
    private readonly HelmSimulation _simulation = new();
    private HelmCameraMode _camera = HelmCameraMode.Chase;

    public HelmDriver Driver => _driver;
    public HelmSimulation Simulation => _simulation;
    public HelmSnapshot Snapshot { get; private set; }
    public bool ChaseCamera => Camera == HelmCameraMode.Chase;

    public HelmCameraMode Camera
    {
        get
        {
            lock (_gate)
                return _camera;
        }
    }

    public bool AgentActive
    {
        get
        {
            lock (_gate)
                return _driver.AgentActive;
        }
    }

    public HelmAgentView CaptureAgentView()
    {
        lock (_gate)
        {
            return new HelmAgentView(
                Snapshot,
                Snapshot.LastInput,
                _camera == HelmCameraMode.Chase,
                _camera,
                _driver.AgentActive,
                _driver.EngineThrottle,
                _driver.EngineGain,
                _driver.TranslationGain,
                _driver.RotationGain);
        }
    }

    public HelmSession()
    {
        Snapshot = _simulation.Capture();
    }

    public void Advance(double elapsedSeconds)
    {
        lock (_gate)
        {
            if (_driver.Paused)
            {
                _simulation.SetPaused(true);
                Snapshot = _simulation.Capture() with { Paused = true, LastInput = _driver.Sample() };
                return;
            }

            _simulation.SetPaused(false);
            var maxElapsed = HelmSimulation.PhysicsDt * HelmSimulation.MaxCatchUpSteps;
            if (elapsedSeconds > maxElapsed)
                elapsedSeconds = maxElapsed;

            _accumulator.AddTimeAndDrain(elapsedSeconds, _ => _simulation.Step(_driver.Sample()));
            Snapshot = _simulation.Capture() with { Paused = false, LastInput = _driver.Sample() };
        }
    }

    public HelmSnapshot Capture()
    {
        lock (_gate)
            return Snapshot;
    }

    public HelmInput SampleInput()
    {
        lock (_gate)
            return _driver.Sample();
    }

    public void SetAgentHelm(
        float fwd,
        float port,
        float up,
        float roll,
        float pitch,
        float yaw,
        bool verticalEnable,
        double? throttle,
        double? engineGain,
        double? translationGain,
        double? rotationGain)
    {
        lock (_gate)
        {
            _driver.SetAgentHelm(fwd, port, up, roll, pitch, yaw, verticalEnable);
            if (throttle is { } eng)
                _driver.SetEngineThrottle(eng);
            if (engineGain is { } eg)
                _driver.NudgeGain(GainChannel.Engine, eg - _driver.EngineGain);
            if (translationGain is { } tg)
                _driver.NudgeGain(GainChannel.Translation, tg - _driver.TranslationGain);
            if (rotationGain is { } rg)
                _driver.NudgeGain(GainChannel.Rotation, rg - _driver.RotationGain);
        }
    }

    public void ClearAgentHelm()
    {
        lock (_gate)
            _driver.ClearAgentHelm();
    }

    public void Pause()
    {
        lock (_gate)
        {
            _driver.Pause();
            _simulation.SetPaused(true);
            Snapshot = _simulation.Capture() with { Paused = true };
        }
    }

    public void Resume()
    {
        lock (_gate)
        {
            _driver.ResumeFromAgent();
            _simulation.SetPaused(false);
            Snapshot = _simulation.Capture() with { Paused = false };
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _driver.ResetControls();
            _simulation.SetMass(HelmMassKind.Empty);
            _simulation.Reset();
            _accumulator = new FixedStepAccumulator(HelmSimulation.PhysicsDt);
            _camera = _simulation.Scenario == HelmScenarioKind.Dock
                ? HelmCameraMode.Dock
                : HelmCameraMode.Chase;
            Snapshot = _simulation.Capture();
        }
    }

    public void SetChaseCamera(bool chase) =>
        SetCamera(chase ? HelmCameraMode.Chase : HelmCameraMode.Forward);

    public void SetCamera(HelmCameraMode camera)
    {
        lock (_gate)
            _camera = camera;
    }

    public void SetScenario(HelmScenarioKind scenario)
    {
        lock (_gate)
        {
            _driver.ResetControls();
            _simulation.SetScenario(scenario);
            _camera = scenario == HelmScenarioKind.Dock ? HelmCameraMode.Dock : HelmCameraMode.Chase;
            Snapshot = _simulation.Capture();
        }
    }

    public bool TryEngageClamps()
    {
        lock (_gate)
        {
            var engaged = _simulation.TryEngageClamps();
            Snapshot = _simulation.Capture();
            return engaged;
        }
    }

    public bool ReleaseClamps()
    {
        lock (_gate)
        {
            var released = _simulation.ReleaseClamps();
            Snapshot = _simulation.Capture();
            return released;
        }
    }

    public void SetMass(HelmMassKind mass)
    {
        lock (_gate)
        {
            _simulation.SetMass(mass);
            Snapshot = _simulation.Capture();
        }
    }

    public void SetSas(bool rotational, bool translational)
    {
        lock (_gate)
            _driver.SetSas(rotational, translational);
    }

    public void SetPanelTranslation(float fwd, float port, float up, bool verticalEnable, bool analogZ)
    {
        lock (_gate)
            _driver.SetPanelTranslation(fwd, port, up, verticalEnable, analogZ);
    }

    public void SetPanelRotation(float roll, float pitch, float yaw)
    {
        lock (_gate)
            _driver.SetPanelRotation(roll, pitch, yaw);
    }

    public void SetEngineThrottle(double throttle)
    {
        lock (_gate)
            _driver.SetEngineThrottle(throttle);
    }

    public void NudgeGain(GainChannel channel, double delta)
    {
        lock (_gate)
            _driver.NudgeGain(channel, delta);
    }

    public void SetKey(string key, bool down)
    {
        lock (_gate)
            _driver.SetKey(key, down);
    }

    public void NotifyFocusLost()
    {
        lock (_gate)
            _driver.NotifyFocusLost();
    }

    public void NotifyFocusRestored()
    {
        lock (_gate)
            _driver.NotifyFocusRestored();
    }

    public bool TryResume()
    {
        lock (_gate)
            return _driver.TryResume();
    }

    public bool Paused
    {
        get
        {
            lock (_gate)
                return _driver.Paused;
        }
    }

    public double EngineThrottle
    {
        get
        {
            lock (_gate)
                return _driver.EngineThrottle;
        }
    }

    public double EngineGain
    {
        get
        {
            lock (_gate)
                return _driver.EngineGain;
        }
    }

    public double TranslationGain
    {
        get
        {
            lock (_gate)
                return _driver.TranslationGain;
        }
    }

    public double RotationGain
    {
        get
        {
            lock (_gate)
                return _driver.RotationGain;
        }
    }

    public bool SasRotational
    {
        get
        {
            lock (_gate)
                return _driver.SasRotational;
        }
    }

    public bool SasTranslational
    {
        get
        {
            lock (_gate)
                return _driver.SasTranslational;
        }
    }
}
