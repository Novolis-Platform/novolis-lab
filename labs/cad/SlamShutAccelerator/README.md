# Slam-shut accelerator

CAD reference of the Calypso slam-shut, sized like a wall fire-door magnet (about 86 × 86 × 52 mm): a short spring-and-cylinder trip that pushes a thick steel door shut.

Books [`pressure-hatches.md`](D:\repos\books\src\Fiction\galactic-confederation\the-calypso-cycle\References\ships\calypso\systems\pressure-hatches.md) describes a pressure capsule that withdraws retaining pins and releases a separately cocked high-energy spring. The patent history *The Door That Slams Before You Die* places that capsule inside a small tube: cabin pressure keeps the capsule compressed and the pins engaged; a pressure fall lets the capsule expand, the pins withdraw, and the plunger drive the door shut.

This lab builds that as a bench-scale assembly: thick steel leaf and frame, short windowed cylinder, corrugated capsule, pin pair, spring, and plunger. Outputs stay under `%LocalAppData%\Novolis\SlamShutAccelerator\`.

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\SlamShutAccelerator\SlamShutAccelerator.csproj -p:NovolisUseProjectReferences=true
```

| File | Content |
| --- | --- |
| `slam-shut-accelerator.cadjson` | Closed reference assembly |
| `report.json` | Envelope, mesh, door, pin, capsule, spring, and plunger checks |
| `stills\` | Armed and fired Raylib views, trip GIF, and `index.html` |

`--no-render` writes the CAD and report without stills. `--no-movies` skips the GIF.

The trip GIF drops ambient pressure, expands the capsule, withdraws the pins, and lets the spring drive the plunger into the open steel door until the leaf seats. The housing follows a typical wall fire-door magnet envelope. These sizes are a readable reference, not a certified ship unit.
