# CalypsoCad — agent contract

Lab host for the Calypso tramp freighter CAD (lock → one-model CAD). Not the captain-bridge game.

## Required reading

- [docs/internals/CAL-STRUCT-GLOSSARY.md](docs/internals/CAL-STRUCT-GLOSSARY.md) — structural / CAD terminology (ring frame vs pressure bulkhead, knuckle stringers, sandwich decks, semantic pipeline)
- [README.md](README.md) — modules, run commands, vessel inputs
- [docs/internals/README.md](docs/internals/README.md) — blueprint emit notes

## Authority

Set exactly one of `CALYPSO_BOOKS_ROOT` or `CALYPSO_BUNDLE`. Private vessel files live in Books, not this public lab.

- Lock: selected `engineering/source/CAL-INT-GA-001.json`
- Outer hull: selected `engineering/source/CAL-HULL-CAD-001.json` OML; interiors nest in IML
- Envelope: **69 m LOA · 20.8 m beam · 12.9 m OAH**, lower shell at **−0.50 m** (Rev K)
- Decks (plate tops): −1 @ 0.5 · 0 @ 4.4 · +1 @ 8.0; tPlate 0.1 m
- Corridors: `CORR_W` **2.0 m**. Spine mid = `OAH/2 + bottomUp` = **5.95 m**
- Frames: open transverse web frames at `frames.bayM` (4 m). Heavy BH @ 15 / 20.85 / 23 / 30.28 / 41 / 49.25
- Coordinates: lock `zFromStem` = 0 at bow; CAD +X stbd, +Y up, +Z bow
- Output: `%LocalAppData%\Novolis\CalypsoCad\<accepted|arr-002-review|rigging-review>\<hash16>\`

## Non-negotiables

- C# / PowerShell only — no Node/Python generators
- Regenerate after structure/CAD changes: `--generate-only` → `--blueprints` → `--acceptance` → `--fab-release` → `--curated-stills` (full media: `--headless-export`)
- Keep regenerated vessel data in private Books / hash output. Push tooling to `main`. See README for input selection.
- Do not invent a second exterior hull; do not drag Avalonia into Gaming/Simulation libraries
- Transverse annular rings and longitudinal knuckle paths are first-class — do not resurrect mid-bay axis-aligned knuckle boxes
- Headless / `--silk` / `--explorer` render with `Novolis.Silk`. Default GUI is Avalonia Cad editor.
- Photoreal stills: `--cycles` (`CadCycles` + Blender 5). Silk curated stills remain the visual gate.

## Cursor skills (when relevant)

`calypso-vessel-inputs`, `calypso-vessel-lock`, `calypso-cad-pipeline`, `calypso-generator-map`, `calypso-structure-verify`, `calypso-cad-holistic-review`, `novolis-3d-visual-verify`, `calypso-arrangement-verify`

## Verify

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --generate-only --json-only
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --blueprints
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --acceptance
dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-bh-spine.cs
dotnet run --file d:\novolis\novolis-lab\labs\cad\CalypsoCad\scripts\verify-calypso-arrangement.cs
```
