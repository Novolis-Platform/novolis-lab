# Calypso Helm

Set `CALYPSO_BOOKS_ROOT` to the private Books checkout or `CALYPSO_BUNDLE` to a versioned vessel directory containing `vessel.json` and its source tree. Set only one. The default follows `accepted` in the vessel manifest. `CALYPSO_VARIANT=arr-002` selects the separate review inputs on older H bundles or the same accepted inputs on I bundles. Verification never changes the selected revision.

Generated files go under `CALYPSO_GENERATED_DIRECTORY` (default `%LocalAppData%\Novolis\CalypsoCad`), then `accepted` or `arr-002-review` and the first 16 hex digits of SHA-256 over the arrangement and hull bytes, in that order. Use a clean output root when changing generator versions. Keep private inputs, drawings and captures out of this public repository.

Helm reads the selected outer hull directly. Its station and flight model are simulation adaptations.

Avalonia lab for the Calypso pilot station: panel, keyboard/panel driver, and a simplified 6DOF view. The helm starts on the docking approach, dock camera, alongside a cylinder station with an airlock on a short protrusion. Calypso mates with the Deck 0 port airlock collar; the starboard airlock carries the matching collar. FREE keeps the same station in view.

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

Mass: EMPTY, LOADED, ASYM. DOCKING starts on the approach and selects PORT CAM. FREE starts at the origin with the station still alongside. The command bar groups SAS, DRILL, LOAD, PORT COLLAR, and SESSION. LOCK stays available until the collar mates; UNLOCK stays available while it is locked. PAUSE is live while the drill is running; RESUME is live while it is paused.

Camera choice is a top-view Calypso plan. FWD sits on the bow mount, PORT sits on the Deck 0 port collar housing, and CHASE sits off the port quarter. Those buttons only change the view. PORT CAM is the amber housing on top of the Deck 0 port collar and carries the docking HUD. CHASE sits on the port quarter so that housing stays in view. FWD is the bow camera. The matching housing sits on the starboard collar.

RESET restores the current drill: approach or origin, unlocked collars, EMPTY mass, SAS off, gains at 100%, and the scenario camera.

The station cylinder, airlock protrusion, and port mating plane are solid. The hull and collars stop on contact and cannot fly through. The approach corridor lowers the closing limit as range falls: 2.5 m/s outside 25 m, 1.2 m/s inside 25 m, 0.50 m/s inside 12 m, 0.25 m/s inside 6 m, and 0.15 m/s inside the 4 m capture volume. CORRIDOR reads OVERSPEED when closing exceeds that limit.

LOCK COLLAR mates the port docking collar when CAPTURE reads READY: range ≤ 4 m, closing ≤ 0.15 m/s, lateral drift ≤ 0.08 m/s, offset ≤ 0.40 m, alignment within about 5.7°, and rates ≤ 1.5°/s. INHIBIT names the gates that are still open. UNLOCK COLLAR releases the collar with a small push away from the port. The starboard collar stays OPEN on this drill. The port collar and station airlock tint cyan when capture is ready and green when locked.

On contact the helm measures collar arrest force `F = m |v_collar| / 0.40 s` and a relative force against a 0.50 m/s reference arrest. Smoothness runs LIKE BUTTER, SOFT, FIRM, HARD, SLAM. LIKE BUTTER is relative force at or below 0.12, about 0.06 m/s at the collar. PREDICT shows that grade live; RATING freezes with the collar lock.

EMPTY carries 180 t of propellant; LOADED and ASYM carry 360 t. Thrusters burn at Isp 280 s. RESET and a mass change refill the tanks.

The right-hand station shows RANGE, CLOSING against the corridor limit, LATERAL, OFFSET, ALIGN, CAPTURE, propellant, and body rates as instrument tiles with bars and lamps. The ENG panel carries the RCS board: each thruster is a nozzle, and a firing jet grows with thrust percent and fades along a gradient. Wireframe plumes on the hull follow the same fractions.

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
