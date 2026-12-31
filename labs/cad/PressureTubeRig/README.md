# Pressure tube test rig

Standalone Novolis CAD fixture for proving the slam-shut, double-sliding, and iris closures as airlocks. It is not part of CalypsoCad.

Three independent 3.60 m tubes stand side by side: hinged, double-sliding, and iris. Each tube is 7.20 m long, with a fault chamber and a protected chamber of about 36 m³. Closure sizes follow the accepted Calypso lock in Books: crew slam-shut 1.00 × 1.90 m, airlock double-sliding 1.20 × 1.985 m. The iris is the Books module `assets/modules/iris/iris.cadjson`.

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\PressureTubeRig\PressureTubeRig.csproj -p:NovolisUseProjectReferences=true
```

Optional:

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\PressureTubeRig\PressureTubeRig.csproj -p:NovolisUseProjectReferences=true -- --iris D:\repos\books\assets\modules\iris\iris.cadjson --out $env:LOCALAPPDATA\Novolis\PressureTubeRig
```

Outputs stay under `%LocalAppData%\Novolis\PressureTubeRig\`:

| File | Content |
| --- | --- |
| `pressure-tube-rig.cadjson` | Three tubes, walkways, caps, slam-shut, double-sliding, imported iris |
| `iris.cadjson` | Local copy of the Books iris definition |
| `report.json` | Mesh, seal, plate, vacuum, hold, leak, and 2 atm ramp proof |
| `report.md` | Laboratory report of the measured run. The published copy is `docs/report.md`. |
| `hinged-*.csv`, `sliding-*.csv`, `iris-*.csv` | Protocol, outside-vacuum, 5 s hold, and inside-ramp traces for each tube |
| `hinge-close.csv` | Self-closing hinge run with the magnet released |
| `slam-breach.csv` | Slam-shut sudden outside breach through the slam opening |
| `stills\` | Raylib views, 3D stress / gas / deformed-shape plots, and `index.html`. Optional Raylib MP4 captures of the slam-shut, iris, and sliding protocol. |

`--no-render` writes the CAD and report without Raylib stills. `--movies` writes Raylib H.264 captures. `--movies-only` writes those MP4s from a rebuilt rig.

The slam-shut is the Calypso passive mechanism: three self-closing ball-bearing hinges, weak magnetic hold-open where the fully open leaf meets a small hold-open stop inside the pipe, and the SlamShutAccelerator CAD on that stop. Each hinge has a pin, inner and outer races, balls, a torsion spring, and frame and door leaves. The leaf opens 90 degrees so the swing stays inside the cylindrical shell. The imported accelerator is the pressure capsule, crossbow-style nut and sear, trigger, cocked spring, and plunger from `labs/cad/SlamShutAccelerator`. The nut holds the spring. The sear holds the nut. The capsule only pulls the hair trigger. The rig then adds a measured ship-scale capsule, emergency spring, and plunger so the cellular leaf can trip and seat. Dogs engage at gasket contact and pull the last squeeze. Walkway rails are omitted so they cannot block the swing.

The laboratory measures each tube’s chamber volumes, line bores, pump displacement, bottle volume, and mesh seal paths from the CAD. Mesh gap, contact-path area, plan area, stacked exposed area, plate screening, and cantilever screening come from `CadQuery.Gap`, `CadQuery.ContactPath`, `CadQuery.PlanArea`, `CadQuery.ExposedPlan`, `CadQuery.Plate`, and `CadQuery.Cantilever`. The hinged tube also measures capsule area, spring rate, nut and trigger arms, sear release force, leaf mass, magnet face, hinge pin, balls, torsion-spring wire, gasket land, and dog-pin size. The slam leaf is a cellular steel leaf with 4 mm skins. Dogs engage at gasket contact and pull the last squeeze. The iris tube measures leaf-to-spindle, bushing, seat-ring, lock-shoe, petal, housing-gasket, and frame gaps, plus rotor and coil sizes. The sliding tube measures leaf mass, travel, pinion, motor, steel seats, keepers, guides, and dogs. Each tube starts with the hatch open and both chambers at 1 atm. The sliding motors then close the leaves against guide friction while the outside pump starts. Dogs latch only when the measured seats, keepers, and dogs contact. The iris motors close the leaves against spindle friction while the outside pump starts, so differential pressure can develop before the iris is fully shut. Locks latch only when the measured lock faces contact the seated leaves. The slam-shut stays open unless the measured forces close it. The outside chamber is pumped toward vacuum through the measured vacuum line while the inside is held at 1 atm from the plant-air header. That regulated hold lasts 5 s, then the regulator is isolated for 5 s. The inside pressure is then raised slowly toward 2 atm from the charged bottle while the outside stays under vacuum. A separate slam-shut run opens the fault chamber to a 200 Pa sink through the slam opening. Gauge pressures come from the remaining gas mass, `P = mRT/V`. Fault and protected taps, gauges, and thermometers record that state. Geometric leak area is the integral of the open mesh gap along the sampled CAD seal path. A stable regulated pressure is recorded with the regulator makeup, and it is not treated as an airtight-door result. A separate hinge-close run releases the magnet and lets the measured torsion springs close the leaf against gasket crush. The capsule, sear, plunger, hinges, and leaf move only when the integrated forces move them.

The stills are a 3D simulation plot on the CAD solids. Leaf, bulkhead, cap, and shell colour is the local stress field. Chamber colour is the measured gas pressure. Arrows in the pipe are leak, opening, pump, and charge flow. Force arrows sit on the loaded leaf faces. Stress stills keep true millimetre flex. Deformed-shape stills and force GIFs draw that same flex at 40× so the plate bend can be seen. CSV traces and `report.md` stay with the other LocalAppData outputs so an in-orbit repeat can be compared with this run.

The screening checks measure the tessellated leaves, record mesh seal contact, and solve plate and petal screens at the pressures the plant actually reached. Slam and sliding leaves use the mesh bounds. The cellular slam leaf uses a sandwich-equivalent thickness from the measured skins and envelope. Iris petals report an assumed four-edge Navier plate on the measured radial span and free width, and a cantilever from the measured spindle to the free inner tip. Iris force accounting separates the 1.000 m crew bore, the housing-gasket seal disk, the closed-leaf union, full leaf plan area, and facing-leaf exposed area. Iris load-path screening then follows the measured spindle, bushing, seat-ring, lock-shoe, and frame contacts at prescribed 100 kPa and 200 kPa in both directions. Stacked petals stay non-bearing; each leaf is carried on its own supports. Allowables are lab assumptions, not class scantlings and not a contact finite-element analysis. Leak cases stay measured until an acceptance leak rate exists.
