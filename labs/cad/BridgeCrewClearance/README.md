# Bridge crew clearance

Places the CAD 1.80 m painter mannequin on the generated Calypso bridge and measures seated hip height, console reach, knee interference, and headroom.

```powershell
dotnet run --project D:\novolis\novolis-lab\labs\cad\BridgeCrewClearance\BridgeCrewClearance.csproj -p:NovolisUseProjectReferences=true -- --cad C:\Users\frank\AppData\Local\Novolis\CalypsoCad\generated\calypso.cadjson
```

Writes `bridge-crew.cadjson`, PNG views, and `clearance.json` next to the ship bundle under `crew\`.
