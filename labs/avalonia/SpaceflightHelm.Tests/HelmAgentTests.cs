using Novolis.Agent.Core;
using SpaceflightHelm.Agent;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Session;

namespace SpaceflightHelm.Tests;

public sealed class HelmAgentTests
{
    [Test]
    public async Task Agent_helm_survives_neutral_panel_sample()
    {
        var driver = new HelmDriver();
        driver.SetAgentHelm(1, 0, 0, 0, 0, 0, verticalEnable: false);
        driver.SetPanelTranslation(0, 0, 0, verticalEnable: false, analogZ: true);
        var sample = driver.Sample();
        await Assert.That(sample.Translation.X).IsEqualTo(1);
        await Assert.That(driver.AgentActive).IsTrue();
    }

    [Test]
    public async Task Agent_vertical_requires_enable()
    {
        var driver = new HelmDriver();
        driver.SetAgentHelm(0, 0, 1, 0, 0, 0, verticalEnable: false);
        var gated = driver.Sample();
        await Assert.That(gated.Translation.Z).IsEqualTo(0);

        driver.SetAgentHelm(0, 0, 1, 0, 0, 0, verticalEnable: true);
        var enabled = driver.Sample();
        await Assert.That(enabled.Translation.Z).IsEqualTo(1);
        await Assert.That(enabled.VerticalEnable).IsTrue();
    }

    [Test]
    public async Task Helm_set_then_advance_moves_forward()
    {
        var session = new HelmSession();
        var host = new SpaceflightHelmAgentHost(session);
        var result = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetHelm,
            Params =
            {
                ["fwd"] = "1",
                ["throttle"] = "0.5",
            },
        });
        await Assert.That(result.Ok).IsTrue();

        for (var i = 0; i < 30; i++)
            session.Advance(HelmSimulationDt);

        var snap = host.Snapshot();
        await Assert.That(snap.Line("agent")).IsEqualTo("true");
        await Assert.That(snap.Line("throttle")).IsEqualTo("0.5");
        var fwd = float.Parse(snap.Line("vel").Split(',')[0], System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(fwd).IsGreaterThan(0.01f);
    }

    [Test]
    public async Task Pause_resume_and_clear_round_trip()
    {
        var session = new HelmSession();
        var host = new SpaceflightHelmAgentHost(session);
        host.Execute(new AgentCommand { ActionId = SpaceflightHelmActionIds.SetHelm, Params = { ["fwd"] = "1" } });
        var paused = host.Execute(new AgentCommand { ActionId = SpaceflightHelmActionIds.Pause });
        await Assert.That(paused.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("paused")).IsEqualTo("true");

        session.Advance(0.1);
        await Assert.That(session.Capture().Paused).IsTrue();

        var resumed = host.Execute(new AgentCommand { ActionId = SpaceflightHelmActionIds.Resume });
        await Assert.That(resumed.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("paused")).IsEqualTo("false");

        var cleared = host.Execute(new AgentCommand { ActionId = SpaceflightHelmActionIds.ClearHelm });
        await Assert.That(cleared.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("agent")).IsEqualTo("false");
        await Assert.That(session.SampleInput().Translation.X).IsEqualTo(0);
    }

    [Test]
    public async Task Camera_set_updates_snapshot()
    {
        var host = new SpaceflightHelmAgentHost(new HelmSession());
        var result = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetCamera,
            Params = { ["mode"] = "chase" },
        });
        await Assert.That(result.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("camera")).IsEqualTo("chase");
    }

    private const double HelmSimulationDt = 1.0 / 60.0;
}
