# FeiMa F_K16 Macro Pad Lab

Avalonia lab for the full 4×4 FeiMa F_K16 macro pad (`6D7D:DCFC`) with three
rotary controls.

The attached configuration interface is factory firmware: usage `0xFF00/0x01`,
report ID `2`, and 32-byte reports. The lab reads and writes the 25-slot action
table, the command-`0x03` lighting effect (HSV words), the 16-key RGB LED map,
and the macro index/unit tables recovered from the vendor tool on the original
USB stick. Writes are explicit, staged changes are read back, and factory-reset
and bootloader commands are not exposed.

“Stage everyday numpad” assigns ordinary typing keys to the 4×4 pad
(`7 8 9 /`, `4 5 6 -`, `1 2 3 +`, `0 . Enter Backspace`) and media controls
to the knobs. “Stage safe testing map” assigns F13–F24 to the first 12 keys
and consumer/media controls to the remaining keys and all knobs. It also
corrects the inverted volume direction. “Write staged changes” is the
explicit flash write.

A key can play a stored macro by choosing action type `0x07` and a macro slot.
The Macros tab edits press/release events and delays, then writes the packed
tables. The LED map tab edits the 16 per-key colors used by the Custom effect.
Applying a pad color writes that map, because Custom lighting shows the map.
The lighting-effect color is HSV (`F_K16.json` ColorMode), stored as three
big-endian words. RGB bytes in those slots decode as a red/pink fault.
“Blink SOS” is the color acceptance check: Custom mode, then RGB map pulses
blue blue blue, red red red, blue blue blue, then the previous map is restored.

The lab exposes the Avalonia UI agent on pipe
`novolis-avalonia-agent-macropadlab` and the domain agent surface on
`http://127.0.0.1:18801`. Flash writes require an approval token.

```powershell
curl http://127.0.0.1:18801/agent/snapshot
curl -X POST http://127.0.0.1:18801/agent/command -H "content-type: application/json" -d "{\"actionId\":\"pad.verify\"}"
curl -X POST http://127.0.0.1:18801/agent/command -H "content-type: application/json" -d "{\"actionId\":\"pad.sos\",\"approvalToken\":\"sos\"}"
```

Run locally with:

```powershell
dotnet run --project d:\novolis\novolis-lab\labs\avalonia\MacroPadLab\MacroPadLab.csproj -p:NovolisUseProjectReferences=true
```
