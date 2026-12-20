# Calypso Helm

Avalonia lab for the Calypso pilot station: panel, keyboard/panel driver, and a simplified 6DOF view. The helm starts on the docking approach, chase camera, alongside a cylinder station with an airlock on a short protrusion. Calypso mates with the Deck 0 port airlock collar; the starboard airlock carries the matching collar. FREE keeps the same station in view.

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

Mass: EMPTY, LOADED, ASYM. DOCKING starts on the approach and selects the dock camera. FREE starts at the origin with the station still alongside. FWD / CHASE / DOCK only change the view.

RESET restores the current drill: approach or origin, unlocked collars, EMPTY mass, SAS off, gains at 100%, and the scenario camera.

The station cylinder, airlock protrusion, and port mating plane are solid. The hull and collars stop on contact and cannot fly through. LOCK COLLAR mates the port docking collar when CAPTURE reads READY: range, closing, lateral drift, offset, alignment, and rates. UNLOCK COLLAR releases the collar with a small push away from the port. The starboard collar stays OPEN on this drill. The port collar and station airlock tint cyan when capture is ready and green when locked.

On contact the helm measures collar arrest force `F = m |v_collar| / 0.40 s` and a relative force against the capture-limit arrest. Smoothness runs LIKE BUTTER, SOFT, FIRM, HARD, SLAM. LIKE BUTTER is relative force at or below 0.12. The rating freezes with the collar lock.

The THC/RHC sticks, Z slider, yaw slider, throttle, and HELM IN readout follow the live command, including agent `helm.set` and keyboard. Grabbing a stick returns that control to the panel.

## Agent

HTTP `http://127.0.0.1:18799`. Snapshot is craft state; commands hold a separate agent helm so the panel loop does not overwrite it.

Avalonia UI agent pipe: `novolis-avalonia-agent-spaceflighthelm`. Drive chrome with `ui.tree` / `ui.click` (`helm.sasRot`, `helm.scenarioDock`, `helm.camDock`, `helm.collarLock`, `helm.collarUnlock`, `helm.pause`, …).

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
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"collar.set\",\"params\":{\"lock\":\"true\"}}"
curl -X POST http://127.0.0.1:18799/agent/command -H "content-type: application/json" -d "{\"actionId\":\"collar.set\",\"params\":{\"lock\":\"false\"}}"
```

Actions: `helm.set`, `helm.clear`, `pause`, `resume`, `reset`, `camera.set`, `sas.set`, `scenario.set`, `mass.set`, `clamps.set`, `collar.set`.
