using Novolis.Physics.Motion;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.Session;

internal sealed class HelmSession
{
    private readonly FixedStepAccumulator _accumulator = new(HelmSimulation.PhysicsDt);
    private readonly HelmDriver _driver = new();
    private readonly HelmSimulation _simulation = new();

    public HelmDriver Driver => _driver;
    public HelmSimulation Simulation => _simulation;
    public HelmSnapshot Snapshot { get; private set; }

    public HelmSession()
    {
        Snapshot = _simulation.Capture();
    }

    public void Advance(double elapsedSeconds)
    {
        if (_driver.Paused)
        {
            _simulation.SetPaused(true);
            Snapshot = _simulation.Capture() with { Paused = true, LastInput = _driver.Sample() };
            return;
        }

        _simulation.SetPaused(false);
        var steps = 0;
        _accumulator.AddTimeAndDrain(elapsedSeconds, _ =>
        {
            if (steps >= HelmSimulation.MaxCatchUpSteps)
                return;
            _simulation.Step(_driver.Sample());
            steps++;
        });

        if (steps >= HelmSimulation.MaxCatchUpSteps && elapsedSeconds > HelmSimulation.PhysicsDt * HelmSimulation.MaxCatchUpSteps)
        {
            _driver.Pause();
            _simulation.SetPaused(true);
        }

        Snapshot = _simulation.Capture() with { Paused = _driver.Paused || _simulation.Paused };
    }

    public void Reset()
    {
        _driver.ResetControls();
        _simulation.Reset();
        Snapshot = _simulation.Capture();
    }
}
