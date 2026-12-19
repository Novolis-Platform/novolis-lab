# Spaceflight Helm v0

Avalonia lab for the limited virtual helm: panel, keyboard/panel driver, and a simplified 6DOF view of Helm Dart in empty space.

## Run

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\avalonia\SpaceflightHelm\SpaceflightHelm.csproj -p:NovolisUseProjectReferences=true
```

## Test

```powershell
dotnet test d:\novolis\novolis-lab\labs\avalonia\SpaceflightHelm.Tests\SpaceflightHelm.Tests.csproj -p:NovolisUseProjectReferences=true
```

Keyboard: WASD translation, R/F vertical, arrows pitch/roll, Q/E yaw, PageUp/PageDown engine, Escape pause.
