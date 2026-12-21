# CAL-INT-ARR-002 - Revised Calypso internal arrangement

Status: author-approved design direction, 2026-12-21; CAD implementation and acceptance pending. This is a change specification, not an as-built drawing or a replacement for machine lock CAL-INT-GA-001 Rev H. Supersede Rev H only after the complete generation and acceptance gates below pass.

A [generated implementation candidate](arr-002-candidate/README.md) is available for review. It is not an accepted revision; the parent-directory Rev H lock and drawings remain authoritative.

## Datums and retained geometry

All dimensions are metres. Use the existing coordinate convention: zFromStem increases aft from 0 to 69, transverse y is negative port and positive starboard, up is measured from the hull underside. Retain the 69 x 20.8 x 12.4 pressure hull, blunt faceted bow, 17 m fore taper, 4 m aft taper and existing shell loft. Do not increase hull size to make a compartment fit. Retain finished floors at up = 0.5 (-1), 4.4 (0), 8.0 (+1). Use actual sloped inner hull surfaces and structural thicknesses for clearances, not a projected mid-height silhouette.

The following are nominal layout coordinates and clear-space targets. Resolve partition thickness, jambs, equipment clearance and actual hull intersections during detailed CAD implementation; do not label gross envelopes as unobstructed clear dimensions.

| Element | Station z | Transverse y | Deck / notes |
| --- | --- | --- | --- |
| Bridge pressure compartment | 4-15 | -4 to +4 nominal, clipped | 0; retained bridge fitout |
| Fuel volume | forward envelope to 14.925 | hull-clipped | -1; no walkable floor assumed in taper |
| Lounge | 4-14.925 | nominal -4 to +4, clipped | +1; vaulted crown |
| Central access | 15-21 | -1 to +1 clear | all |
| Port stair allocation | 15-20.5 | -4.1 to -1.1 nominal | all |
| Starboard lift allocation | 17.5-20 | +1.1 to +3.5 nominal | all |
| Recessed locker zone | 20.5-21 | beside central access, either side | 0 only |
| Straight crossing | 21-23 | -7 to +7 nominal | all; 2 m clear width |
| Aft passageways | 23 onward | existing inner/outer walls | all; retained |
| EVA dressing room A | 19-23 | abs(y) 7-10.15 nominal | 0, mirrored |
| Vacuum lock B | 23-25 reserved | abs(y) 8.5 to shell | 0, mirrored |
| Hold | 49.25-69 | see hold section | one shared volume |
| Fore catwalks | 49.25-55.25 | within hold | 0 and +1 |

Move forward accommodation, access and structural interfaces aft to accommodate the narrower crossing; retain the crossing aft face at station 23 and aft accommodation, engineering and cargo stations. Structural transverse bulkhead reference stations are 15, 21, 23, 30.28, 41 and 49.25; retain the existing aft structure. Reconcile intermediate frames and plate cut-outs, not just room metadata.

The crossing is a straight unobstructed transverse route. The two longitudinal aft-going passageways meet it flush; neither airlock creates a recess, jog or widened corner in the route.

## Deck 0

Retain five cabins, infirmary, galley, engineering and bridge fitout. Access, crossing and longitudinal routes are continuous with actual openings through any intervening structural plates.

Two recessed armory lockers per side, P2/P1 and S1/S2, are adjacent to the crossing's fore wall, facing aft. Their cases occupy the forward-side fitout allowance, not the crossing floor. Retain two vertically stacked doors per locker, lower compartment for armor and upper compartment for stunners and power packs. Model closed-door envelopes and hinges independently from structural partitions. Verify no collision with stair or lift openings or door mechanisms.

Each airlock has two compartments and three pressure hatches in series:

- D1: crossing to A, in the inboard wall.
- A: normally pressurized EVA dressing room, nominal 3.15 x 4 m envelope, with suit lockers against its forward wall (0.6 m nominal depth), benches along the outboard wall (0.45 m nominal depth) and a usable dressing area. Keep a continuous route between D1 and D2; account for suited occupants and furniture.
- D2: A to B, through A's aft boundary.
- B: compact pump-down chamber, target approximately 1.6 x 1.8 m usable footprint. Reserve up to 2 m longitudinal gross depth for structural and hatch allowances. It is the routinely cycled gas volume, not the dressing room.
- D3: B directly to exterior vacuum through the actual outboard shell. Build the hatch opening, collar and pressure closure on the actual hull surface. There must be no intermediate unlabelled interior volume between D3 and vacuum. Do not invent external pods or draw an exterior hatch on an interior aft wall.

Both A and B are isolated by pressure-rated boundaries. Preserve interlocks and existing normal pressure-loss behavior. Retain normal shirtsleeves circulation independently of these chambers. Show real shell and door openings in 3D, plan and sections.

## Vertical circulation

The stairs and lift share the same shaft positions on all three decks. Both are entered from the central access passage through their inboard side, not through the locker wall.

Stair: nominal 3.0 x 5.5 m allocation, two-flight switchback, 1.25 m clear flight width, target 0.19 m riser and 0.28 m tread, nominal 1.2 m landings. Calculate integer risers separately for the 3.9 m and 3.6 m rises. Verify landing depth and unobstructed headroom from actual stepped geometry, floor cuts, stringers and upper flight. Locate a real side opening at the deck landing. Do not shorten treads or eliminate landings to force the fit; report any required local fitout adjustment.

Lift: nominal 2.4 x 2.5 m shaft allocation and 1.6 x 1.8 m usable car target; provide actual car, guide and landing clearances. Landing door faces the central passage at each deck, 1.0 x 2.1 m clear target. Prove shaft continuity, door/landing alignment and car travel without obstruction. Do not use an aft-facing door. Confirm overhead and pit/enclosure allowances in section.

## Deck +1

Retain passenger accommodation, stores and upper engineering. The lounge continues into the bow and fits under its faceted, vaulted crown. No perfectly flat rectangular room volume may protrude through the actual hull. Draw the hull outline at floor level, ceiling/roof section geometry, and headroom contours from the loft (including the 2.1 m standing-height boundary). Mark any reduced-headroom regions; do not use outer-mold-line projection as a floor outline. Nominal general deck ceiling is up 11.2; nominal lounge ceiling up 10.4, subject to the actual crown.

## Deck -1

Keep corresponding general passageway alignment; no bridge, armory or EVA airlocks on this deck. Fuel is a hull-clipped technical volume beneath the bridge, not a room with a rectangular walkable floor. Preserve lower engineering. Allocate a small laundry and fabrication/workshop room in the utility volume, each with direct corridor access. Detailed equipment and partitions remain fitout design items; maintain technical access and a continuous route to the hold.

Provide a small utility WC in the extreme aft starboard hold wall above the brown-water tank, entered from the hold. Target approximately 0.9 x 1.6 m usable footprint, recessed into the utility-wall volume. Neither the room nor its door may protrude outside the pressure hull or into the cargo/loading clearance envelope. The short waste path permits use under degraded services. Verify the tank position, drainage interface, door clearance, ventilation and hull taper at this location; do not represent the WC as a separate outboard appendage.

## Shared cargo hold

The single hold spans the three deck levels, with usable floor width target 15.8 m, nominal longitudinal envelope 19.75 m, nominal geometric height 9.5 m. At up 0.5, the existing midbody outer loft is approximately 16.606 m wide before shell, structure and fitout deductions; the wider mid-height shell dimension is not a usable rectangular floor width. Recalculate the floor, crown and aft taper with the actual loft. Check the minimum clear section along the loading route, not only the midbody.

Provide internal fore catwalks on both deck 0 and deck +1, station 49.25-55.25, within the hold walls, at their respective finished-floor heights. Nominal catwalk depth 6 m and width 15.8 m, reduced only as required by the actual clear hold boundary. Provide guards and access from the respective passageways. Neither catwalk extends laterally outside the hold or obstructs the cargo stack. No full deck plate crosses the cargo stack volume.

The two fore mezzanines are multipurpose working platforms for incidental cargo outside the automated C40 system, exercise equipment and crew recreation, including informal badminton when the space is clear. The nominal 15.8 x 6 m envelope is intentionally generous; usable sports space depends on fitout, overhead clearance and cargo occupancy. Keep access routes and guards clear, and secure loose equipment and cargo for operation.

Provide a small utility goods lift at the port aft corner of the mezzanines (the green location in the author-approved sketch). It serves the hold floor at deck -1 and both mezzanines at decks 0 and +1. Size its clear platform and access for a loaded EUR pallet (0.8 x 1.2 m) on a manual pallet mover, including the mover and its handle; the nominal target is approximately 1.1 x 2.0 m, subject to detailed fitout and swept-clearance checks. The operator places the load on the lift, selects or summons it to the required mezzanine and retrieves it at that level. The lift is for goods, not personnel. Provide secure landing gates, a guarded shaft opening, load restraint and interlocked travel. Retain the 15 C40 positions and transfer sweep.

Provide two narrow, steep access ladders at the forward outboard corners of the mezzanines, one port and one starboard (the red locations in the author-approved sketch). Align the ladders vertically to serve the hold floor and both mezzanines. Provide safe landing clearances, handholds and protected floor openings. These are convenient working access routes within the hold, not substitutes for the main stairs or lift. Their exact geometry and the goods-lift envelope must be verified against the actual hull and structure.


Retain fifteen HILS-C40 positions: five across, three high, one longitudinal row. C40 dimensions 12.192 x 2.438 x 2.591 m; four 0.2 m inter-column gaps give 12.99 m total pack width; three container heights give 7.773 m before sled and handling allowances. Stack stations 55.808-68. Retain the 14 x 8.5 m clear aft hatch, external 12.25 m loading apron and automated RO-RO sleds. Validate full container, sled, door and transfer sweep in 3D, including the aft taper, sill, hold guards and recessed WC. Geometric fit is not payload certification.

## Implementation and release

1. Update the authoritative C# dimensions, compartment rings, station schedules, structure, hatches, fitout and pressure/circulation topology. Treat plan rings as derived data; do not simply patch the SVGs. Update CAL-INT-GA-001.json and sot-table.json consistently with the implemented revision. Review any hard-coded station and hatch data in Structure/CalypsoLockGenerator.cs, Review/CalypsoInteriorGeometryChecks.cs, Review/CalypsoAcceptance.cs, Blueprints/InternalsBlueprintEmitter.cs, scripts/verify-calypso-bh-spine.cs and the legacy tools/Patch-PassageContiguousAirlocks.cs; align or retire obsolete patch paths.
2. Audit generated hull and compartment geometry for interference, openings, pressure connectivity and valid solids. Check the forward docking collar against the actual hull surface as part of the exterior-access audit; do not relocate it without establishing its intended interface.
3. Generate deck -1, 0 and +1 plans at identical scale/datums with floor and roof intersections distinguished, cutaways, sections, door schedules, manufacturer general arrangement, and fabrication outputs. Include stairs/landings, lift side doors, both catwalks, goods lift and paired ladders with landing protection, recessed WC, EVA furniture and compact B chambers. Draw openings from the generated hatch/structure entities, not independent symbols on inaccessible walls.
4. Verify all occupied envelopes are inside the true shell, plates do not seal required openings, no unintended overlaps occur, all stairs/lift landings are reachable, each D3 opens directly to exterior, and the airlocks remain pressure-isolated from the shirtsleeves circulation network. Check projection and section agreement and cargo transfer sweep. Preserve unaffected compartment assignments, bridge fitout and overall hull dimensions.
5. Run repository-required .NET generation, blueprint, acceptance, fabrication-release and headless-export pipeline in order (--generate-only, --blueprints, --acceptance, --fab-release, --headless-export). Run build/tests and applicable verification scripts; inspect generated plans, meshes, drawings and manifest. Treat any failed or skipped gate as an incomplete release.
6. Commit implementation, lock, regenerated technical drawings, meshes, export assets and verification evidence together. Update dependent Books reference plans and other consumers to the accepted revision. Remove the implementation-pending notices only after the new geometry and linked illustrations are verified.

Until these gates pass, Rev H remains the last generated baseline and its illustrations must not be represented as the revised arrangement.
