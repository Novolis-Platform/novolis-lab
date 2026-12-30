# Pressure tube test rig

Standalone Novolis CAD fixture for proving the slam-shut, double-sliding, and iris closures as airlocks. It is not part of CalypsoCad.

The tube, grated walkway, and end caps are generated here. Closure sizes follow the accepted Calypso lock in Books: crew slam-shut 1.00 × 1.90 m, airlock double-sliding 1.20 × 1.985 m. The iris is the Books module `assets/modules/iris/iris.cadjson`.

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
| `pressure-tube-rig.cadjson` | Tube, walkway, caps, slam-shut, double-sliding, imported iris |
| `iris.cadjson` | Local copy of the Books iris definition |
| `report.json` | Mesh, seal, plate, vacuum, and over-pressure proof |
| `report.md` | Laboratory report of the measured run |
| `decompression.csv` | Pump-down gauges, masses, reconstruction, and slam state |
| `hold.csv` | 60 s isolated hold |
| `overpressure.csv` | Charge-bottle fill of the closed cabin |
| `hinge-close.csv` | Self-closing hinge run with the magnet released |
| `stills\` | Raylib views, slam-shut / iris / sliding GIFs, and `index.html` |

`--no-render` writes the CAD and report without Raylib stills. `--no-movies` skips the GIFs. `--movies-only` writes the GIFs from a rebuilt rig.

The slam-shut is the Calypso passive mechanism: three self-closing ball-bearing hinges, weak magnetic hold-open where the fully open leaf meets a small hold-open stop inside the pipe, and the SlamShutAccelerator CAD on that stop. Each hinge has a pin, inner and outer races, balls, a torsion spring, and frame and door leaves. The leaf opens 90 degrees so the swing stays inside the cylindrical shell. The imported accelerator is the pressure capsule, retaining pins, cocked spring, and plunger from `labs/cad/SlamShutAccelerator`. Walkway rails are omitted so they cannot block the swing.

The laboratory measures chamber volumes, line bores, pump displacement, bottle volume, capsule area, spring rate, leaf mass, magnet face, hinge pin, balls, and torsion-spring wire from the CAD. Pump-down removes aft air through the measured vacuum line at the pump displacement and 24 rev/s. Over-pressure opens the charged bottle into the closed cabin chamber. Gauge pressures come from the remaining gas mass, `P = mRT/V`. Aft and cabin taps, gauges, and thermometers record that state. A 60 s hold isolates the pump. A separate hinge-close run releases the magnet and lets the measured torsion springs close the leaf. The capsule, pins, plunger, hinges, and leaf move only when the integrated forces move them. Force GIFs play that recorded run. Plate bend uses the measured ΔP and is drawn at true scale. CSV traces and `report.md` stay with the other LocalAppData outputs so an in-orbit repeat can be compared with this run.

The proof measures the tessellated leaves, checks closed mesh and seal contact, and solves a simply supported plate on those measured spans at the pressures the plant actually reached. Allowables are lab assumptions, not class scantlings and not a 3D solid FEA.
