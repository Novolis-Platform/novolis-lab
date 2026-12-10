# Calypso functional systems baseline — Rev I

`CAL-INT-GA-001.json` is the single source of truth. Its `designBasis`, `systems`, and `operations` sections are fictional functional intent records used to drive the CAD arrangement and acceptance gates.

## Baseline

| Item | Rev I baseline |
|---|---:|
| Nominal / maximum persons | 5 / 10 |
| Mission endurance | 30 days |
| Cabin / design differential | 101.3 / 101.3 kPa |
| Continuous / peak electrical power | 250 / 500 kW |
| Heat rejection | 1,200 kW |
| Main propulsion | 2 × 300 kN LOX/LCH4 engines |
| Attitude control | 4 RCS clusters |
| Propellant inventory | 120 t LCH4 + 240 t LOX |
| Thermal control | 2 external radiator panels, dual loops |
| Cargo | fixed C40 arrangement: 1 deep × 5 abreast × 3 high |

## Boundary and access intent

- `Habitable`, `Technical`, `Propellant service`, and `Hold` are separate semantic pressure volumes.
- `FUEL`, `ENG`, and `UTILITY_M1` are not members of `Habitable`.
- Port and starboard EVA airlocks retain the D1/D2/D3 double-barrier sequence.
- Propellant transfer uses the lock-defined external service port and remote isolation; routine crew entry into the fuel room is not required during transfer.
- Main-engine loads are represented by engine-mount installation solids and a declared load path into the thrust spine and hull frames.
- Radiators, RCS units, communications masts, navigation sensor, and forward docking collar are explicit exterior system geometry, not silhouette-only pods.

## Boundary and penetration register

`boundaryIntegrity.ratedClosures` names the forward docking collar, propellant service coupler, and both radiator loop penetrations. Each record carries its adjacent zones, clear diameter, pressure or hazard class, normal state, and isolation method. `boundaryIntegrity.penetrations` names the FUEL→ENG, ENG→UTILITY_M1, radiator-loop, and docking interfaces so later detailed pressure, fire, and leak analyses have stable IDs.

## Operational fiction

The lock contains docked, cruise, burn, and safe modes; orbital-freighter and short-haul-ferry mission profiles; cargo transfer through the aft door; four-day turnaround intent; 180-day planned maintenance; and safe-mode/free-drift/airlock-EVA abort modes.

This is a functional fiction and rendering baseline. It is not flight certification, class approval, a pressure-vessel calculation, or a licensed flight operations manual.

## Verification

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --acceptance
dotnet run --project d:\novolis\novolis-lab\labs\cad\CalypsoCad\CalypsoCad.csproj -p:NovolisUseProjectReferences=true -- --headless-export
```

Acceptance checks verify system counts, functional metadata and fabrication IDs, external placement, pressure-zone membership, and the attached operations profile.
