# Calypso CAD

Lab host: lock → one-model CAD, explore / validate / dump. Ship Designer Lab consumes generated `.cadjson`.

Shared CAD primitives stay in libraries (`Novolis.Cad.*`, `Novolis.Ship.*`, `Novolis.Silk`). This host is **Calypso-only**, sliced by module.

## Modules (source of truth)

| Module | Namespace | Owns |
|--------|-----------|------|
| **Structure** | `CalypsoCad.Structure` | Lock → cadjson: BH, open web frames, girders, sandwich decks, nest, drafting |
| **Fabrication** | `CalypsoCad.Fabrication` | CAL-MFG-002 emit, cut collect, hull fab, material map, fab gates |
| **Review** | `CalypsoCad.Review` | `--acceptance`, DNV-style design review |
| **Blueprints** | `CalypsoCad.Blueprints` | ISO internals / structure detail HTML |
| **Session** | `CalypsoCad.Session` | Session, layers, view/wire modes, Silk host, viewport controller |
| **Viewport** | `CalypsoCad.Viewport` | Silk 3D draw (renderer + exterior) |
| **Explorer** | `CalypsoCad.Explorer` | Avalonia `--explorer` chrome |
| **Export** | `CalypsoCad.Export` | Headless PNG / walkthrough / orbit / structure audit |
| **Canvas** | `CalypsoCad.Canvas` | Cursor canvas TSX emitters |
| **Agent** | `CalypsoCad.Agent` | `calypso.*` agent surface |

```text
Program.cs          CLI router only
docs/               tool documentation
docs/internals/     ISO blueprint notes + CAL-STRUCT-GLOSSARY.md
tools/              one-off scripts (not compiled into the host)
```

Dependency intent (downward only):

```text
Agent / Explorer / Canvas / Export / Blueprints / Review / Fabrication
        ↓
    Session ← Viewport
        ↓
    Structure
```

Do not put generic CAD types here — extend `Novolis.Cad.Primitives` / `Novolis.Ship.Structure` instead.

## Vessel inputs

Set `CALYPSO_BOOKS_ROOT` to the private Books checkout or `CALYPSO_BUNDLE` to a versioned vessel directory containing `vessel.json` and its source tree. Set only one. The default follows `accepted` in the vessel manifest (currently Rev K). Optional `CALYPSO_VARIANT` is `accepted`, `arr-002`, `rev-j`, `rev-k`, or `rigging`. `arr-002` / `rev-k` select the candidate directory only when that revision is not already accepted. `rigging` requires accepted Rev J. Verification never changes the selected revision.

Generated files go under `CALYPSO_GENERATED_DIRECTORY` (default `%LocalAppData%\Novolis\CalypsoCad`), then `accepted`, `arr-002-review`, or `rigging-review`, and the first 16 hex digits of SHA-256 over the arrangement and hull bytes, in that order. Use a clean output root when changing generator versions. Keep private inputs, drawings and captures out of this public repository.

| Spec | Value |
|------|-------|
| Outer hull | `engineering/source/CAL-HULL-CAD-001.json` OML; interiors nest in IML |
| Envelope | **69 m LOA · 20.8 m beam · 12.9 m OAH** (Rev K, lower shell at −0.50 m) |
| Frames | Open transverse web frames at `frames.bayM` (ring + chords); few pressure `bh-*` |
| Hold | HILS-C40 **1 deep × 5 abreast × 3 high**; aft door **14×8.5** |
| Bridge | Rev K fitout: 10×2 video wall, 2×2 station banks, captain / pilots / jump seats |
| Systems | Functional fiction baseline: 2 main engines, 4 RCS clusters, dual radiators, reactor/battery buses, ECLSS, avionics, two side docking interfaces, service port; see `engineering/source/CAL-INT-SYS-001.txt` |
| Decks | **−1 @ 0.5 · 0 @ 4.4 · +1 @ 8.0** (lock plate tops) |

## Arrangement verification

From this directory, run `dotnet run --file scripts/verify-calypso-arrangement.cs` after the selected model, drawings and fabrication package are generated. It reads the emitted solids, openings, sheet coordinates and cut profiles. The report, station table and service overlay are written under the selected output directory. The pressure tests model command and passive release states. Capacity, materials qualification and emergency closure timing require independent engineering evidence.

## Run

| Mode | Invocation | Does |
|------|------------|------|
| **GUI** | (default) | Avalonia Cad editor + Raylib shaded preview |
| **Silk inspection** | `--explorer` / `--silk` | Avalonia `--explorer` chrome or Silk window |
| **Headless export** | `--headless-export` | Generate + ISO blueprints + DNV-style `docs/blueprints/` package (structure/volumes/BOM) + 8K stills + ship OBJ/STL/GLB (+ FBX/DAE when Assimp supports) + 4K videos |
| **Cycles stills** | `--cycles` | Photoreal Blender 5 stills under selected-output `docs/renders/cycles/`. `--cycles-standard` uses the Standard preset. Silk `--curated-stills` remains the visual gate. |

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --headless-export
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --generate-only --json-only
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --acceptance
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --fab-release
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --blueprints
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --cycles
```

Holistic fab / visual / blueprint gates (file-based apps next to this lab, not governance):

```powershell
dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-fab-release.cs
dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-visual-gate.cs
dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-blueprints.cs
dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-bh-spine.cs
```

Use `--ship-objects` to regenerate the mesh manifest separately. A malformed optional GLB is excluded. Run `--curated-stills` for the quick visual comparison. Run `scripts/verify-calypso-arrangement.cs` for the candidate after generating drawings. The visual gate checks SHA-256 pins in the selected vessel's `engineering/checks`. Only set `CALYPSO_PREVIEW_SYNC=1` to record reviewed stills, then unset it before checking a fresh run. `--skip-emit` consumes existing renders. The older public snapshots and the partial ZIP remain available at lab commit `232aaf8e8a60865046e4a37155d30376facbf583`.

## Repair map

Cursor skill `calypso-generator-map` — symptom → owning module file.

## Rev K installation views

After generating the Rev K model, run `dotnet run --file scripts/render-installed.cs` in this directory with the same bundle and output settings. The twelve PNGs in `installed/` isolate the stairs, elevator, airlocks, pallet bed, folding gratings and crossing armoury. The P1 view applies both 90 degree hinge rotations from the model. The two upper landing views use the same screw stroke and travel sequence as the arrangement checks.

The 1.66 m edge faces the operator. Both leaves pivot toward the centered post. A 40 mm web connects the shoe to the bed through a 60 mm slot. The bed waits during each screw stroke. The clearance check samples all six routes with the 1.60 x 0.80 x 1.95 m combined load envelope. The warning logic models permission to move, fault holds and release after lock feedback. The model leaves the slot exposed. It does not establish stopping distance, sensor coverage or load capacity.
