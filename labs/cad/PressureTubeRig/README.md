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
| `stills\` | Raylib views and `index.html` |

`--no-render` writes the CAD and report without Raylib stills.

The proof measures the tessellated leaves, checks closed mesh and seal contact, and solves a simply supported plate on those measured spans under 101.3 kPa and 202.6 kPa. Allowables are lab assumptions, not class scantlings and not a 3D solid FEA.
