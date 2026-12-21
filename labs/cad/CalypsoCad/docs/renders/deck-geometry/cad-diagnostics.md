# Deck CAD diagnostics

## Per-deck component counts

| Deck | Face tops | Face bots | Rib long | Rib ath | Peri | Other |
| --- | --- | --- | --- | --- | --- | --- |
| `0` | 15 | 15 | 143 | 43 | 60 | 0 |
| `1` | 15 | 15 | 143 | 43 | 60 | 0 |
| `m1` | 13 | 13 | 172 | 44 | 52 | 0 |

## Overlap / duplication

| Duplicate names | Coplanar face overlaps | Ribs past peri (est.) | Placement failures |
| --- | --- | --- | --- |
| 0 | 0 | 0 | 0 |

## Notes

- Total deck-sandwich boxes: 846
- Face-top panels: 43 (each panel should be one bay footprint, not ~1 m slices)
- No coplanar face-sheet overlaps detected.
- No duplicate deck-sandwich names.
- Ribs appear within face half-extents (AABB estimate).
- Deck 0: faces=15, longRibs=143, athRibs=43, peri=60 (~12,4 ribs/panel)
- Deck 1: faces=15, longRibs=143, athRibs=43, peri=60 (~12,4 ribs/panel)
- Deck m1: faces=13, longRibs=172, athRibs=44, peri=52 (~16,6 ribs/panel)
