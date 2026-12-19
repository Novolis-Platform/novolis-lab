using System.Numerics;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.Tests;

public sealed class HelmSimulationTests
{
    [Test]
    public async Task Neutral_input_does_not_brake_existing_motion()
    {
        var sim = new HelmSimulation();
        var pulse = HelmInput.Neutral with { Translation = new Vector3(1, 0, 0) };
        for (var i = 0; i < 60; i++)
            sim.Step(pulse);
        var afterPulse = sim.Capture();
        await Assert.That(afterPulse.BodyVelocity.X).IsGreaterThan(0.05f);

        for (var i = 0; i < 60; i++)
            sim.Step(HelmInput.Neutral);
        var coast = sim.Capture();
        await Assert.That(coast.BodyVelocity.X).IsGreaterThan(afterPulse.BodyVelocity.X * 0.95f);
        await Assert.That(Math.Abs(coast.BodyVelocity.X - afterPulse.BodyVelocity.X)).IsLessThan(0.05f);
    }

    [Test]
    public async Task Translation_gain_changes_acceleration_not_existing_velocity()
    {
        var full = new HelmSimulation();
        var half = new HelmSimulation();
        var fullInput = HelmInput.Neutral with { Translation = new Vector3(1, 0, 0), TranslationGain = 1 };
        var halfInput = fullInput with { TranslationGain = 0.5 };
        full.Step(fullInput);
        half.Step(halfInput);
        var before = full.Capture().BodyVelocity.X;
        await Assert.That(half.Capture().BodyVelocity.X).IsLessThan(before);
        await Assert.That(half.Capture().BodyVelocity.X).IsGreaterThan(before * 0.3f);

        var drifting = new HelmSimulation();
        for (var i = 0; i < 30; i++)
            drifting.Step(fullInput);
        var velocity = drifting.Capture().BodyVelocity.X;
        drifting.Step(fullInput with { TranslationGain = 0.1 });
        await Assert.That(drifting.Capture().BodyVelocity.X).IsGreaterThan(velocity);
    }

    [Test]
    public async Task Off_axis_rotation_pulse_changes_rate()
    {
        var sim = new HelmSimulation();
        var yaw = HelmInput.Neutral with { Rotation = new Vector3(0, 0, 1) };
        for (var i = 0; i < 48; i++)
            sim.Step(yaw);
        var snap = sim.Capture();
        await Assert.That(Math.Abs(snap.BodyAngularRate.Z)).IsGreaterThan(0.01f);
    }

    [Test]
    public async Task Replay_is_repeatable()
    {
        var inputs = new HelmInput[90];
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i] = HelmInput.Neutral with
            {
                Translation = new Vector3(i < 30 ? 1 : 0, i is >= 20 and < 50 ? 1 : 0, 0),
                Rotation = new Vector3(0, i >= 40 ? 0.5f : 0, 0),
                VerticalEnable = true,
                EngineThrottle = i >= 10 ? 0.4 : 0,
            };
        }

        var a = HelmSimulation.Replay(inputs);
        var b = HelmSimulation.Replay(inputs);
        await Assert.That(a.Length).IsEqualTo(b.Length);
        var lastA = a[^1];
        var lastB = b[^1];
        await Assert.That(Vector3.Distance(lastA.Position, lastB.Position)).IsLessThan(1e-5f);
        await Assert.That(Vector3.Distance(lastA.BodyVelocity, lastB.BodyVelocity)).IsLessThan(1e-5f);
        await Assert.That(Math.Abs(lastA.EngineAct - lastB.EngineAct)).IsLessThan(1e-6);
    }

    [Test]
    public async Task Requested_force_tracks_translation_command()
    {
        var sim = new HelmSimulation();
        sim.Step(HelmInput.Neutral with { Translation = new Vector3(1, 0, 0), VerticalEnable = true });
        var snap = sim.Capture();
        await Assert.That(snap.RequestedForce.X).IsGreaterThan(1000);
        await Assert.That(snap.DeliveredForce.X).IsGreaterThan(100);
    }
}
