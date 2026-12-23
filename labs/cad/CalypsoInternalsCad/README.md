# CalypsoInternalsCad

Dogfood app that turns the Calypso **internals drawing pack** into Novolis CAD companions and Wavefront 3D meshes.

| Input | Role |
| --- | --- |
| `engineering/source/CAL-INT-GA-001.json` | Lock / fabrication SoT (decks, compartments, hatches, airlocks) |
| `engineering/source/CAL-HULL-CAD-001.json` | Outer hull OML/IML mesh |

| Output (`selected output / internals-cad`) | Role |
| --- | --- |
| `calypso.cadjson` (+ layers/shapes) | Novolis CAD (ShipDesigner-import compatible names) |
| `calypso-internals.cadjson` (+ sidecars) | Same document under this app’s stable names |
| `calypso-internals.obj` / `.mtl` | Tessellated 3D (hull + spaces + walls) |
| `manifest.json` | Counts + file list |

The lab calls `CalypsoCad`’s lock generator through a project reference and uses the same lock files. It owns the Wavefront export and orbit viewer for the internals pack.

Set `CALYPSO_BOOKS_ROOT` to the private Books checkout or `CALYPSO_BUNDLE` to a versioned vessel directory containing `vessel.json` and its source tree. Set only one. The default follows `accepted` in the vessel manifest (currently Rev K). Optional `CALYPSO_VARIANT` is `accepted`, `arr-002`, `rev-j`, `rev-k`, or `rigging`. Verification never changes the selected revision.

Generated files go under `CALYPSO_GENERATED_DIRECTORY` (default `%LocalAppData%\Novolis\CalypsoCad`), then `accepted`, `arr-002-review`, or `rigging-review`, and the first 16 hex digits of SHA-256 over the arrangement and hull bytes, in that order. Use a clean output root when changing generator versions. Keep private inputs, drawings and captures out of this public repository. `--view` still opens a Raylib orbit.

## Run

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoInternalsCad\CalypsoInternalsCad.csproj -p:NovolisUseProjectReferences=true
```

Generate + orbit view:

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoInternalsCad\CalypsoInternalsCad.csproj -p:NovolisUseProjectReferences=true -- --view
```

Custom output directory:

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoInternalsCad\CalypsoInternalsCad.csproj -p:NovolisUseProjectReferences=true -- --out d:\novolis\artifacts\calypso-internals
```

HTML deck sheets use the shared output directory (`--blueprints`). This app is CAD + 3D only.
