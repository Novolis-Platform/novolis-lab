# Bridge crew clearance

Places the CAD 1.80 m painter mannequin on the generated Calypso bridge and measures seated hip height, console reach, knee interference, and headroom.

Generate Calypso CAD first (`CALYPSO_BOOKS_ROOT` or `CALYPSO_BUNDLE`). Then:

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\cad\BridgeCrewClearance\BridgeCrewClearance.csproj -p:NovolisUseProjectReferences=true -- --cad C:\Users\frank\AppData\Local\Novolis\CalypsoCad\accepted\<hash16>\calypso.cadjson
```

If `--cad` is omitted, the host uses the newest `%LocalAppData%\Novolis\CalypsoCad\accepted\*\calypso.cadjson`.

Writes `crew\bridge-crew.cadjson`, PNG views, and `clearance.json` next to the ship bundle.
