using System.Numerics;
using Novolis.Agent.Core;
using SpaceflightHelm.Agent;
using SpaceflightHelm.Driver;
using SpaceflightHelm.Session;
using SpaceflightHelm.Simulation;
using SpaceflightHelm.View;

namespace SpaceflightHelm.Tests;

public sealed class HelmTrainingTests
{
    [Test]
    public async Task Default_camera_is_dock_and_frame_stays_body()
    {
        var session = new HelmSession();
        var host = new SpaceflightHelmAgentHost(session);
        await Assert.That(host.Snapshot().Line("camera")).IsEqualTo("dock");
        await Assert.That(host.Snapshot().Line("frame")).IsEqualTo("body");
        await Assert.That(host.Snapshot().Line("scenario")).IsEqualTo("dock");
        await Assert.That(host.Snapshot().Line("clamps")).IsEqualTo("approach");
        await Assert.That(host.Snapshot().Line("inhibit")).Contains("RANGE");
        await Assert.That(host.Snapshot().Line("zEnable")).IsEqualTo("false");
        await Assert.That(float.Parse(host.Snapshot().Line("range"), System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(40f);
        await Assert.That(float.Parse(host.Snapshot().Line("propKg"), System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(180_000f);
    }

    [Test]
    public async Task Docking_scenario_brings_relative_motion_clamps_and_dock_camera()
    {
        var host = new SpaceflightHelmAgentHost(new HelmSession());
        var result = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetScenario,
            Params = { ["scenario"] = "dock" },
        });
        await Assert.That(result.Ok).IsTrue();
        var snap = host.Snapshot();
        await Assert.That(snap.Line("scenario")).IsEqualTo("dock");
        await Assert.That(snap.Line("camera")).IsEqualTo("dock");
        await Assert.That(snap.Line("frame")).IsEqualTo("body");
        await Assert.That(snap.Line("clamps")).IsEqualTo("approach");
        await Assert.That(float.Parse(snap.Line("range"), System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(40f);
    }

    [Test]
    public async Task Camera_change_does_not_change_scenario_or_frame()
    {
        var host = new SpaceflightHelmAgentHost(new HelmSession());
        host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetScenario,
            Params = { ["scenario"] = "dock" },
        });
        var result = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetCamera,
            Params = { ["mode"] = "fwd" },
        });
        await Assert.That(result.Ok).IsTrue();
        var snap = host.Snapshot();
        await Assert.That(snap.Line("camera")).IsEqualTo("fwd");
        await Assert.That(snap.Line("scenario")).IsEqualTo("dock");
        await Assert.That(snap.Line("frame")).IsEqualTo("body");
        await Assert.That(snap.Line("clamps")).IsEqualTo("approach");
    }

    [Test]
    public async Task Loaded_mass_accelerates_less_than_empty()
    {
        var empty = PulseForward(HelmMassKind.Empty);
        var loaded = PulseForward(HelmMassKind.Loaded);
        await Assert.That(loaded).IsLessThan(empty);
        await Assert.That(loaded).IsGreaterThan(0);
    }

    [Test]
    public async Task Asymmetric_mass_shifts_center_of_mass()
    {
        var craft = new HelmDartDefinition();
        craft.ApplyMass(HelmMassKind.Asymmetric);
        await Assert.That(craft.CenterOfMassBody.Length()).IsGreaterThan(1f);
        await Assert.That(craft.MassKg).IsEqualTo(780_000);
    }

    [Test]
    public async Task Neutral_coast_keeps_world_speed_and_inertial_attitude()
    {
        var sim = new HelmSimulation();
        var pulse = HelmInput.Neutral with { Translation = new Vector3(1, 0, 0) };
        for (var i = 0; i < 60; i++)
            sim.Step(pulse);
        var moving = sim.Capture();
        await Assert.That(moving.WorldVelocity.Length()).IsGreaterThan(0.05f);

        for (var i = 0; i < 30; i++)
            sim.Step(HelmInput.Neutral);
        var coast = sim.Capture();
        await Assert.That(Math.Abs(coast.WorldVelocity.Length() - moving.WorldVelocity.Length())).IsLessThan(0.05f);
        await Assert.That(coast.Thrusters.Length).IsGreaterThan(0);
    }

    [Test]
    public async Task Dock_camera_keeps_collar_and_port_in_frame()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        var snap = sim.Capture();
        HelmScene.CameraPose(snap, HelmCameraMode.Dock, out var eye, out var target, out var fovDeg);
        var collarWorld = HelmDockingTarget.CollarFaceWorld(snap.Position, snap.Orientation);
        var mountWorld = snap.Position + Vector3.Transform(
            HelmDockingTarget.PortDockCameraEyeBody,
            Quaternion.Normalize(snap.Orientation));
        var collar = CraftFrame.ToModeling(collarWorld);
        var port = CraftFrame.ToModeling(snap.Target.PortPosition);
        var look = Vector3.Normalize(target - eye);
        var halfFov = fovDeg * 0.5f * (MathF.PI / 180f);
        await Assert.That(Vector3.Distance(CraftFrame.ToCraft(eye), mountWorld)).IsLessThan(0.05f);
        await Assert.That(mountWorld.Z).IsGreaterThan(collarWorld.Z + HelmDockingTarget.CollarHalfUpM);
        await Assert.That(Vector3.Distance(eye, collar)).IsLessThan(4f);
        await Assert.That(AngleTo(look, collar - eye)).IsLessThan(halfFov);
        await Assert.That(AngleTo(look, port - eye)).IsLessThan(halfFov);
        await Assert.That(HelmDockingTarget.PortDockCameraBody.Z)
            .IsGreaterThan(HelmDockingTarget.CollarFaceBody.Z + HelmDockingTarget.CollarHalfUpM);

        HelmScene.CameraPose(snap, HelmCameraMode.Chase, out var chaseEye, out _, out _);
        var craft = CraftFrame.ToModeling(snap.Position);
        var starboard = Vector3.Transform(Vector3.UnitZ, CraftFrame.ToModeling(snap.Orientation));
        await Assert.That(Vector3.Dot(chaseEye - craft, -starboard)).IsGreaterThan(8f);
    }

    [Test]
    public async Task Forward_camera_is_mounted_on_the_bow()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        var snap = sim.Capture();
        HelmScene.CameraPose(snap, HelmCameraMode.Forward, out var eye, out var target, out _);
        var bow = CraftFrame.ToModeling(
            snap.Position + Vector3.Transform(
                HelmDockingTarget.ForwardCameraBody,
                Quaternion.Normalize(snap.Orientation)));
        await Assert.That(Vector3.Distance(eye, bow)).IsLessThan(0.05f);
        await Assert.That(Vector3.Distance(eye, CraftFrame.ToModeling(snap.Position)))
            .IsLessThan(HelmDockingTarget.BowOffsetM);
        await Assert.That(target.X).IsGreaterThan(eye.X);
    }

    [Test]
    public async Task Slow_frame_does_not_stop_the_helm_loop()
    {
        var session = new HelmSession();
        session.Advance(0.25);
        var afterHitch = session.Capture();
        await Assert.That(afterHitch.Paused).IsFalse();
        await Assert.That(afterHitch.Tick).IsGreaterThan(0);

        session.Advance(0.25);
        var later = session.Capture();
        await Assert.That(later.Paused).IsFalse();
        await Assert.That(later.Tick).IsGreaterThan(afterHitch.Tick);
    }

    [Test]
    public async Task Free_scenario_still_shows_the_station()
    {
        var host = new SpaceflightHelmAgentHost(new HelmSession());
        host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetScenario,
            Params = { ["scenario"] = "free" },
        });
        var snap = host.Snapshot();
        await Assert.That(snap.Line("scenario")).IsEqualTo("free");
        await Assert.That(snap.Line("clamps")).IsEqualTo("approach");
        await Assert.That(float.Parse(snap.Line("range"), System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(20f);
    }

    [Test]
    public async Task Clamps_lock_when_the_capture_envelope_is_met_and_release_undocks()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0.15f, -1.2f, -0.1f),
            Quaternion.Identity,
            new Vector3(0f, 0.08f, 0f));
        var ready = sim.Capture();
        await Assert.That(ready.Target.CaptureReady).IsTrue();
        await Assert.That(sim.TryEngageClamps()).IsTrue();
        var locked = sim.Capture();
        await Assert.That(locked.Target.Clamps).IsEqualTo(HelmClampStatus.Locked);
        await Assert.That(locked.WorldVelocity.Length()).IsLessThan(0.001f);

        sim.Step(HelmInput.Neutral with { Translation = new Vector3(1, 0, 0) });
        var held = sim.Capture();
        await Assert.That(held.Position.Y).IsEqualTo(HelmDockingTarget.DockedPosition.Y);
        await Assert.That(sim.ReleaseClamps()).IsTrue();
        var released = sim.Capture();
        await Assert.That(released.Target.Clamps).IsNotEqualTo(HelmClampStatus.Locked);
        await Assert.That(released.WorldVelocity.Y).IsLessThan(0f);
    }

    [Test]
    public async Task Gentle_dock_measures_contact_force_and_rates_like_butter()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0.1f, -0.4f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 0.03f, 0f));
        await Assert.That(sim.Capture().Target.CaptureReady).IsTrue();
        await Assert.That(sim.TryEngageClamps()).IsTrue();
        var locked = sim.Capture();
        await Assert.That(locked.Contact.Frozen).IsTrue();
        await Assert.That(locked.Contact.ForceN).IsGreaterThan(0f);
        await Assert.That(locked.Contact.RelativeForce).IsLessThanOrEqualTo(0.12f);
        await Assert.That(locked.Contact.Rating).IsEqualTo(HelmDockRating.LikeButter);
        await Assert.That(HelmDockContactMeter.Label(locked.Contact.Rating)).IsEqualTo("LIKE BUTTER");
    }

    [Test]
    public async Task Fast_legal_dock_rates_below_like_butter()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0.1f, -0.4f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 0.14f, 0f));
        await Assert.That(sim.Capture().Target.CaptureReady).IsTrue();
        await Assert.That(sim.TryEngageClamps()).IsTrue();
        var locked = sim.Capture();
        await Assert.That(locked.Contact.Frozen).IsTrue();
        await Assert.That(locked.Contact.RelativeForce).IsGreaterThan(0.12f);
        await Assert.That(locked.Contact.Rating).IsEqualTo(HelmDockRating.Soft);
        await Assert.That(locked.Contact.Rating).IsNotEqualTo(HelmDockRating.LikeButter);
    }

    [Test]
    public async Task Capture_refuses_closing_above_the_berthing_limit()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0.1f, -0.4f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 0.48f, 0f));
        var snap = sim.Capture();
        await Assert.That(snap.Target.CaptureReady).IsFalse();
        await Assert.That(snap.Target.Inhibit.HasFlag(HelmCaptureInhibit.Closing)).IsTrue();
        await Assert.That(sim.TryEngageClamps()).IsFalse();
    }

    [Test]
    public async Task Approach_corridor_tightens_near_the_port()
    {
        await Assert.That(HelmDockingTarget.CorridorClosingLimitMps(40f)).IsEqualTo(2.5f);
        await Assert.That(HelmDockingTarget.CorridorClosingLimitMps(8f)).IsEqualTo(0.50f);
        await Assert.That(HelmDockingTarget.CorridorClosingLimitMps(3f)).IsEqualTo(HelmDockingTarget.CaptureClosingMps);

        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0f, -8f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 1.2f, 0f));
        var snap = sim.Capture();
        await Assert.That(snap.Target.CorridorOk).IsFalse();
        await Assert.That(snap.Target.CorridorLimitMps).IsEqualTo(0.50f);
    }

    [Test]
    public async Task Thruster_burn_consumes_propellant_and_reset_refills_the_tanks()
    {
        var sim = new HelmSimulation();
        var start = sim.Capture().PropellantKg;
        var pulse = HelmInput.Neutral with { Translation = new Vector3(1, 0, 0) };
        for (var i = 0; i < 120; i++)
            sim.Step(pulse);
        var burned = sim.Capture();
        await Assert.That(burned.PropellantUsedKg).IsGreaterThan(1.0);
        await Assert.That(burned.PropellantKg).IsLessThan(start);

        sim.Reset();
        var restored = sim.Capture();
        await Assert.That(restored.PropellantKg).IsEqualTo(start);
        await Assert.That(restored.PropellantUsedKg).IsEqualTo(0);
    }

    [Test]
    public async Task Collar_lock_and_unlock_round_trip_on_the_agent_surface()
    {
        var session = new HelmSession();
        var host = new SpaceflightHelmAgentHost(session);
        session.Simulation.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0.1f, -0.4f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 0.03f, 0f));
        session.Advance(0);
        var locked = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetCollar,
            Params = { ["lock"] = "true" },
        });
        await Assert.That(locked.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("collarPort")).IsEqualTo("locked");
        await Assert.That(host.Snapshot().Line("collarStbd")).IsEqualTo("open");
        await Assert.That(host.Snapshot().Line("rating")).IsEqualTo("LIKE BUTTER");

        var unlocked = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetCollar,
            Params = { ["lock"] = "false" },
        });
        await Assert.That(unlocked.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("collarPort")).IsNotEqualTo("locked");
        await Assert.That(host.Snapshot().Line("docked")).IsEqualTo("false");

        session.Reset();
        session.Advance(0);
        var refused = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetCollar,
            Params = { ["lock"] = "true" },
        });
        await Assert.That(refused.Ok).IsFalse();
        await Assert.That(host.Snapshot().Line("collarPort")).IsEqualTo("open");
    }

    [Test]
    public async Task Docked_pose_mates_the_port_airlock_collar_to_the_station()
    {
        var face = HelmDockingTarget.CollarFaceWorld(
            HelmDockingTarget.DockedPosition,
            HelmDockingTarget.DockedOrientation);
        await Assert.That(face.X).IsEqualTo(HelmDockingTarget.PortPosition.X);
        await Assert.That(face.Y).IsEqualTo(HelmDockingTarget.PortPosition.Y);
        await Assert.That(face.Z).IsEqualTo(HelmDockingTarget.PortPosition.Z);
        await Assert.That(HelmDockingTarget.CollarFaceBody.Y).IsGreaterThan(HelmDockingTarget.HullHalfBeamM);
        await Assert.That(HelmDockingTarget.StarboardCollarFaceBody.Y).IsLessThan(-HelmDockingTarget.HullHalfBeamM);
        await Assert.That(Math.Abs(HelmDockingTarget.CollarFaceBody.X)).IsLessThan(HelmDockingTarget.BowOffsetM - 10f);
    }

    [Test]
    public async Task Port_collar_cannot_pass_through_the_station_mating_plane()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0f, -0.8f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 1.6f, 0f));
        var drive = HelmInput.Neutral with { Translation = new Vector3(0f, 1f, 0f) };
        for (var i = 0; i < 180; i++)
            sim.Step(drive);

        var snap = sim.Capture();
        var collar = HelmDockingTarget.CollarFaceWorld(snap.Position, snap.Orientation);
        await Assert.That(collar.Y).IsLessThanOrEqualTo(HelmDockingTarget.PortPosition.Y + 0.03f);
        await Assert.That(snap.Position.Y).IsLessThanOrEqualTo(HelmDockingTarget.DockedPosition.Y + 0.03f);
        await Assert.That(snap.Target.RangeM).IsLessThan(0.2f);
        await Assert.That(snap.Contact.RelativeSpeedMps).IsGreaterThan(0.4f);
        await Assert.That(snap.Contact.Rating).IsEqualTo(HelmDockRating.Slam);
    }

    [Test]
    public async Task Hull_stops_on_the_airlock_protrusion_when_the_collar_is_missed()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Dock);
        sim.Place(
            new Vector3(22.25f, 20f, 2.5f),
            Quaternion.Identity,
            new Vector3(0f, 1.2f, 0f));
        var drive = HelmInput.Neutral with { Translation = new Vector3(0f, 1f, 0f) };
        for (var i = 0; i < 240; i++)
            sim.Step(drive);

        var snap = sim.Capture();
        await Assert.That(snap.Position.Y + HelmDockingTarget.HullHalfBeamM)
            .IsLessThanOrEqualTo(HelmDockingTarget.PortPosition.Y + 0.05f);
        await Assert.That(snap.Position.Y).IsLessThan(HelmDockingTarget.DockedPosition.Y + 2f);
    }

    [Test]
    public async Task Hull_cannot_enter_the_station_cylinder()
    {
        var sim = new HelmSimulation();
        sim.SetScenario(HelmScenarioKind.Free);
        var inside = HelmDockingTarget.StationCenter + new Vector3(0f, -20f, 0f);
        sim.Place(inside, Quaternion.Identity, Vector3.Zero);
        sim.Step(HelmInput.Neutral);
        var snap = sim.Capture();
        var radial = new Vector3(0f, snap.Position.Y - HelmDockingTarget.StationCenter.Y, snap.Position.Z - HelmDockingTarget.StationCenter.Z);
        await Assert.That(radial.Length()).IsGreaterThan(HelmDockingTarget.StationRadiusM - HelmDockingTarget.HullHalfBeamM);
    }

    [Test]
    public async Task Reset_restores_the_docking_drill_from_a_locked_collar()
    {
        var session = new HelmSession();
        var host = new SpaceflightHelmAgentHost(session);
        host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetScenario,
            Params = { ["scenario"] = "dock" },
        });
        host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetMass,
            Params = { ["mass"] = "loaded" },
        });
        host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetSas,
            Params = { ["rotational"] = "true", ["translational"] = "true" },
        });
        session.Simulation.Place(
            HelmDockingTarget.DockedPosition + new Vector3(0.1f, -0.4f, 0f),
            Quaternion.Identity,
            new Vector3(0f, 0.03f, 0f));
        session.Advance(0);
        await Assert.That(host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetCollar,
            Params = { ["lock"] = "true" },
        }).Ok).IsTrue();

        var reset = host.Execute(new AgentCommand { ActionId = SpaceflightHelmActionIds.Reset });
        await Assert.That(reset.Ok).IsTrue();
        var snap = host.Snapshot();
        await Assert.That(snap.Line("scenario")).IsEqualTo("dock");
        await Assert.That(snap.Line("camera")).IsEqualTo("dock");
        await Assert.That(snap.Line("mass")).IsEqualTo("empty");
        await Assert.That(snap.Line("sasRot")).IsEqualTo("false");
        await Assert.That(snap.Line("sasTrans")).IsEqualTo("false");
        await Assert.That(snap.Line("collarPort")).IsEqualTo("open");
        await Assert.That(snap.Line("docked")).IsEqualTo("false");
        await Assert.That(snap.Line("rating")).IsEqualTo("");
        await Assert.That(float.Parse(snap.Line("propKg"), System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(180_000f);
        await Assert.That(float.Parse(snap.Line("range"), System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(40f);
        await Assert.That(snap.Line("paused")).IsEqualTo("false");
    }

    [Test]
    public async Task Mass_set_updates_snapshot()
    {
        var host = new SpaceflightHelmAgentHost(new HelmSession());
        var result = host.Execute(new AgentCommand
        {
            ActionId = SpaceflightHelmActionIds.SetMass,
            Params = { ["mass"] = "loaded" },
        });
        await Assert.That(result.Ok).IsTrue();
        await Assert.That(host.Snapshot().Line("mass")).IsEqualTo("loaded");
    }

    private static float AngleTo(Vector3 look, Vector3 toward)
    {
        var direction = Vector3.Normalize(toward);
        return MathF.Acos(Math.Clamp(Vector3.Dot(look, direction), -1f, 1f));
    }

    private static float PulseForward(HelmMassKind mass)
    {
        var sim = new HelmSimulation();
        sim.SetMass(mass);
        var pulse = HelmInput.Neutral with { Translation = new Vector3(1, 0, 0) };
        for (var i = 0; i < 60; i++)
            sim.Step(pulse);
        return sim.Capture().BodyVelocity.X;
    }
}
