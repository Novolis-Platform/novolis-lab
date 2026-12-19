using System.Numerics;
using Novolis.Agent.Core;
using SpaceflightHelm.Agent;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Session;
using SpaceflightHelm.Simulation;

namespace SpaceflightHelm.Tests;

public sealed class HelmSasTests
{
    [Test]
    public async Task Translational_sas_damps_residual_velocity()
    {
        var coast = PulseThenCoast(sasTranslational: false);
        var damped = PulseThenCoast(sasTranslational: true);
        await Assert.That(damped).IsLessThan(coast * 0.7f);
        await Assert.That(damped).IsGreaterThan(0);
    }

    [Test]
    public async Task Rotational_sas_damps_residual_rate()
    {
        var coast = YawThenCoast(sasRotational: false);
        var damped = YawThenCoast(sasRotational: true);
        await Assert.That(Math.Abs(damped)).IsLessThan(Math.Abs(coast) * 0.7f);
    }

    [Test]
    public async Task Translational_sas_does_not_cancel_held_thc()
    {
        var sim = new HelmSimulation();
        var held = HelmInput.Neutral with
        {
            Translation = new Vector3(1, 0, 0),
            SasTranslational = true,
        };
        for (var i = 0; i < 60; i++)
            sim.Step(held);
        await Assert.That(sim.Capture().BodyVelocity.X).IsGreaterThan(0.05f);
    }

    [Test]
    public async Task Sas_toggles_are_retained_and_reset_clears_them()
    {
        var driver = new HelmDriver();
        driver.SetSas(rotational: true, translational: true);
        driver.SetKey("W", true);
        var held = driver.Sample();
        await Assert.That(held.SasRotational).IsTrue();
        await Assert.That(held.SasTranslational).IsTrue();

        driver.NotifyFocusLost();
        var paused = driver.Sample();
        await Assert.That(paused.SasRotational).IsTrue();
        await Assert.That(paused.Translation.X).IsEqualTo(0);

        driver.ResetControls();
        var reset = driver.Sample();
        await Assert.That(reset.SasRotational).IsFalse();
        await Assert.That(reset.SasTranslational).IsFalse();
    }

    [Test]
    public async Task Agent_sas_set_updates_snapshot()
    {
        var host = new SpaceflightHelmAgentHost(new HelmSession());
        var result = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetSas,
            Params =
            {
                ["rotational"] = "true",
                ["translational"] = "false",
            },
        });
        await Assert.That(result.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("sasRot")).IsEqualTo("true");
        await Assert.That(host.Snapshot().Line("sasTrans")).IsEqualTo("false");
    }

    private static float PulseThenCoast(bool sasTranslational)
    {
        var sim = new HelmSimulation();
        var pulse = HelmInput.Neutral with { Translation = new Vector3(1, 0, 0) };
        for (var i = 0; i < 60; i++)
            sim.Step(pulse);
        var coast = HelmInput.Neutral with { SasTranslational = sasTranslational };
        for (var i = 0; i < 90; i++)
            sim.Step(coast);
        return sim.Capture().BodyVelocity.X;
    }

    private static float YawThenCoast(bool sasRotational)
    {
        var sim = new HelmSimulation();
        var pulse = HelmInput.Neutral with { Rotation = new Vector3(0, 0, 1) };
        for (var i = 0; i < 48; i++)
            sim.Step(pulse);
        var coast = HelmInput.Neutral with { SasRotational = sasRotational };
        for (var i = 0; i < 90; i++)
            sim.Step(coast);
        return sim.Capture().BodyAngularRate.Z;
    }
}
