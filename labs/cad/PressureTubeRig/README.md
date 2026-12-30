# Pressure tube test rig

Standalone Novolis CAD fixture for closure, vacuum, over-pressure, and material screening. It is not part of CalypsoCad.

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
| `report.json` | Mechanism, vacuum, over-pressure, and material cases |
| `stills\` | Raylib views and `index.html` |

`--no-render` writes the CAD and report without Raylib stills.

Screening uses thin-wall hoop stress and a linearised gasket squeeze. Those numbers are lab assumptions, not class scantlings.
