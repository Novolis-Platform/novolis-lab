# Calypso compartment and deck reference

> Reference layout only. This is intentionally separate from the walkthrough minimap and from rendered stills.

## Coordinate frame

- Bow: `+Z`; stern: `-Z`
- Port: `-X`; starboard: `+X`
- Deck-up: `+Y`
- `V` marks a deck-independent full-height volume.
- C40 hold arrangement: **1 deep × 5 abreast × 3 high = 15 containers**.

## Simplified longitudinal layout

```text
BOW / +Z
  DK+1   LOUNGE · PAX_1..PAX_5 · upper CORR_P/CORR_S · STORE_P1
  DK0    BRIDGE · CORR_P/CORR_S · CREW_1..CREW_5 · GALLEY · INFIRMARY
         AIRLOCK_A/B (port + starboard) · ACCESS · CROSSING
  DK-1   FUEL · UTILITY_M1 · lower CORR_P/CORR_S · STAIRS_P · ELEV_S
  ALL    ENG (V, DK0 boundary) · HOLD (V, DK0 boundary; C40 bay)
STERN / -Z
```

The longitudinal sketch is a reading aid. The tables below carry the emitted footprint extents and are the dimensional reference.

## DK-1

| Compartment | X port→starboard (m) | Z stern→bow (m) | Height (m) | Notes |
|---|---:|---:|---:|---|
| `FUEL` | `-2.897 .. 2.897` | `21.575 .. 32.5` | `1.251` | propellant service room |
| `STAIRS_P` | `-4.4 .. -1.5` | `15.5 .. 21.5` | `3.2` | stairs / vertical circulation |
| `ACCESS` | `-1 .. 1` | `15.5 .. 21.5` | `3.2` | access spine |
| `ELEV_S` | `1.5 .. 4.4` | `15.5 .. 21.5` | `3.2` | elevator / vertical circulation |
| `CROSSING` | `-7 .. 7` | `11.5 .. 15.5` | `3.2` | cross-deck passage |
| `UTILITY_M1` | `-4.925 .. 4.925` | `-6.425 .. 11.5` | `3.8` | technical service room |
| `CORR_P` | `-7 .. -5` | `-14.75 .. 11.5` | `3.2` | passageway |
| `CORR_S` | `5 .. 7` | `-14.75 .. 11.5` | `3.2` | passageway |
| `ENG` | `-4.925 .. 4.925` | `-14.75 .. -6.5` | `11.2` | V; source boundary DK0 |
| `HOLD` | `-8.2 .. 8.2` | `-34.45 .. -14.75` | `9.5` | V; source boundary DK0 |

## DK0

| Compartment | X port→starboard (m) | Z stern→bow (m) | Height (m) | Notes |
|---|---:|---:|---:|---|
| `BRIDGE` | `-4 .. 4` | `21.5 .. 31.134` | `3.2` | flight deck |
| `STAIRS_P` | `-4.4 .. -1.5` | `15.5 .. 21.5` | `3.2` | stairs / vertical circulation |
| `ACCESS` | `-1 .. 1` | `15.5 .. 21.5` | `3.2` | access spine |
| `ELEV_S` | `1.5 .. 4.4` | `15.5 .. 21.5` | `3.2` | elevator / vertical circulation |
| `AIRLOCK_A_port` | `-8.6 .. -7` | `11.5 .. 15.5` | `3.2` | airlock chamber |
| `CROSSING` | `-7 .. 7` | `11.5 .. 15.5` | `3.2` | cross-deck passage |
| `AIRLOCK_A_stbd` | `7 .. 8.6` | `11.5 .. 15.5` | `3.2` | airlock chamber |
| `AIRLOCK_B_port` | `-8.6 .. -7` | `8 .. 11.5` | `3.2` | airlock chamber |
| `AIRLOCK_B_stbd` | `7 .. 8.6` | `8 .. 11.5` | `3.2` | airlock chamber |
| `CREW_1` | `-4.96 .. -3.04` | `4.26 .. 11.46` | `2.1` | crew cabin |
| `CREW_2` | `-2.96 .. -1.04` | `4.26 .. 11.46` | `2.1` | crew cabin |
| `CREW_3` | `-0.96 .. 0.96` | `4.26 .. 11.46` | `2.1` | crew cabin |
| `CREW_4` | `1.04 .. 2.96` | `4.26 .. 11.46` | `2.1` | crew cabin |
| `CREW_5` | `3.04 .. 4.96` | `4.26 .. 11.46` | `2.1` | crew cabin |
| `INFIRMARY` | `-4.96 .. -0.04` | `-6.46 .. 4.18` | `3.2` | medical |
| `GALLEY` | `0.04 .. 4.96` | `-6.46 .. 4.18` | `3.2` | food preparation |
| `CORR_P` | `-7 .. -5` | `-14.75 .. 11.5` | `3.2` | passageway |
| `CORR_S` | `5 .. 7` | `-14.75 .. 11.5` | `3.2` | passageway |
| `ENG` | `-4.925 .. 4.925` | `-14.75 .. -6.5` | `11.2` | V; source boundary DK0 |
| `HOLD` | `-8.2 .. 8.2` | `-34.45 .. -14.75` | `9.5` | V; source boundary DK0 |

## DK+1

| Compartment | X port→starboard (m) | Z stern→bow (m) | Height (m) | Notes |
|---|---:|---:|---:|---|
| `LOUNGE` | `-3.872 .. 3.872` | `21.575 .. 32.5` | `2.4` | crew common room |
| `STAIRS_P` | `-4.4 .. -1.5` | `15.5 .. 21.5` | `3.2` | stairs / vertical circulation |
| `ACCESS` | `-1 .. 1` | `15.5 .. 21.5` | `3.2` | access spine |
| `ELEV_S` | `1.5 .. 4.4` | `15.5 .. 21.5` | `3.2` | elevator / vertical circulation |
| `CROSSING` | `-7 .. 7` | `11.5 .. 15.5` | `3.2` | cross-deck passage |
| `PAX_1` | `-4.96 .. -3.04` | `4.26 .. 11.46` | `2.1` | passenger cabin |
| `PAX_2` | `-2.96 .. -1.04` | `4.26 .. 11.46` | `2.1` | passenger cabin |
| `PAX_3` | `-0.96 .. 0.96` | `4.26 .. 11.46` | `2.1` | passenger cabin |
| `PAX_4` | `1.04 .. 2.96` | `4.26 .. 11.46` | `2.1` | passenger cabin |
| `PAX_5` | `3.04 .. 4.96` | `4.26 .. 11.46` | `2.1` | passenger cabin |
| `STORE_P1` | `-4.96 .. 4.96` | `-6.46 .. 4.18` | `3.2` | stores |
| `CORR_P` | `-7 .. -5` | `-14.75 .. 11.5` | `3.2` | passageway |
| `CORR_S` | `5 .. 7` | `-14.75 .. 11.5` | `3.2` | passageway |
| `ENG` | `-4.925 .. 4.925` | `-14.75 .. -6.5` | `11.2` | V; source boundary DK0 |
| `HOLD` | `-8.2 .. 8.2` | `-34.45 .. -14.75` | `9.5` | V; source boundary DK0 |

## Circulation reading

- DK0 is the primary shirtsleeves deck: bridge → port/starboard passageways → crossing/access spine → cabins, galley, infirmary, and airlocks.
- `STAIRS_P` and `ELEV_S` provide the vertical connection to DK−1 and DK+1.
- `ENG` and `HOLD` are single continuous vertical volumes, not repeated per-deck rooms.
- Passageway names are functional tracks; hatch openings are the interfaces between sealed compartments.

The companion JSON contains the exact emitted polygon vertices for each deck plan, including projected `ENG`/`HOLD` footprints.
