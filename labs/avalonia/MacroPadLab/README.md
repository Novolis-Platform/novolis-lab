# FeiMa F_K16 Macro Pad Lab

Avalonia lab for the full 4×4 FeiMa F_K16 macro pad (`6D7D:DCFC`) with three
rotary controls.

The attached configuration interface is factory firmware: usage `0xFF00/0x01`,
report ID `2`, and 32-byte reports. The lab reads and writes the 25-slot action
table, the command-`0x03` lighting effect, the 16-key RGB LED map, and the
macro index/unit tables recovered from the vendor tool on the original USB
stick. Writes are explicit, staged changes are read back, and factory-reset
and bootloader commands are not exposed.

The “Stage safe testing map” action assigns F13–F24 to the first 12 keys and
consumer/media controls to the remaining keys and all knobs. It also corrects
the inverted volume direction. “Write staged changes” is the explicit flash
write.

A key can play a stored macro by choosing action type `0x07` and a macro slot.
The Macros tab edits press/release events and delays, then writes the packed
tables. The LED map tab edits the 16 per-key colors used by the Custom effect.

Run locally with:

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\avalonia\MacroPadLab\MacroPadLab.csproj -p:NovolisUseProjectReferences=true
```
