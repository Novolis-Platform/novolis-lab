# Calypso Helm

Avalonia lab for the Calypso pilot station: panel, keyboard/panel driver, and a simplified 6DOF view. Free flight defaults to chase. The docking drill is a cylinder station with an airlock on a short protrusion.

Books layout used here: Mira flies from the pilot station; the command chair can call docking cameras, relative motion, and clamp status together. Camera choice is presentation only. The control frame stays BODY.

## Run

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\avalonia\SpaceflightHelm\SpaceflightHelm.csproj -p:NovolisUseProjectReferences=true
```

## Test

```powershell
dotnet test d:\novolis\novolis-lab\labs\avalonia\SpaceflightHelm.Tests\SpaceflightHelm.Tests.csproj -p:NovolisUseProjectReferences=true
```

Keyboard: WASD translation, R/F vertical, arrows pitch/roll, Q/E yaw, PageUp/PageDown engine, Escape pause.

SAS ROT damps angular rates on axes with a neutral RHC. SAS TRANS damps residual body velocity on axes with a neutral THC. Both start off and stay independent.

A slow frame drops excess catch-up time and keeps the flight loop running. Escape, PAUSE, and focus loss still pause.

Mass: EMPTY, LOADED, ASYM. Scenario DOCKING starts on the approach, shows relative motion and clamps, and selects the dock camera. FWD / CHASE / DOCK only change the view.

## Agent

HTTP `http://127.0.0.1:18799`. Snapshot is craft state; commands hold a separate agent helm so the panel loop does not overwrite it.

Avalonia UI agent pipe: `novolis-avalonia-agent-spaceflighthelm`. Drive chrome with `ui.tree` / `ui.click` (`helm.sasRot`, `helm.scenarioDock`, `helm.camDock`, `helm.pause`, …).

```powershell
curl http://127.0.0.1:18799/agent/snapshot
curl http://127.0.0.1:18799/agent/actions
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"helm.set\",\"params\":{\"fwd\":\"1\",\"throttle\":\"0.4\"}}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"helm.clear\"}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"pause\"}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"resume\"}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"camera.set\",\"params\":{\"mode\":\"chase\"}}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"sas.set\",\"params\":{\"rotational\":\"true\",\"translational\":\"true\"}}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"scenario.set\",\"params\":{\"scenario\":\"dock\"}}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"mass.set\",\"params\":{\"mass\":\"loaded\"}}"
```

Actions: `helm.set`, `helm.clear`, `pause`, `resume`, `reset`, `camera.set`, `sas.set`, `scenario.set`, `mass.set`.
