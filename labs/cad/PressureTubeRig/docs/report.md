# Pressure tube laboratory report

This run is a laboratory model of three independent tubes: hinged, double-sliding, and iris. Each tube starts with the hatch open and both chambers at 1 atm. The sliding and iris hatches then close. The slam-shut stays where the integrated forces leave it. The outside chamber is pumped toward vacuum while the inside is held at 1 atm by the plant-air regulator. That regulated hold lasts 5 s. The regulator is then isolated for 5 s so makeup cannot hide a leak. After that the inside pressure is raised slowly toward 2 atm from the charged bottle while the outside stays under vacuum. A separate slam-shut run opens the fault chamber to a 200 Pa sink through the slam opening. Chamber pressures come from remaining dry-air mass, `P = mRT/V`. The gauge reconstruction uses that same state, so it is an internal consistency check. Geometric leak area is the integral of the open mesh gap along the sampled CAD seal path, after the 1.50 mm squeeze allowance. Slam and sliding leaf stress use a simply supported Navier plate on the mesh bounds. Iris petals use the measured radial span and the free circumferential width after bearing neighbour overlap. Plan overlap is reported separately from Z mesh gap. These are screening numbers, not a contact finite-element analysis.

## Instruments

- Fault and protected pressure taps with gauges on each tube
- Bottle gauge on each tube
- Fault and protected thermometers at 293.15 K
- Gauge reconstruction from the same mass, volume, and temperature used by the model
- 5 s regulated hold at 1 atm inside, then 5 s isolated hold with the regulator off
- Slow inside ramp from 1 atm to 2 atm with vacuum outside
- Slam-shut sudden breach: fault chamber opened to a 200 Pa sink through the slam opening

## Measured plant

| Tube | Fault m³ | Protected m³ | Pump m³ | Bottle m³ | Max path gap µm | Open gap µm | Path m | Geometric area mm² |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| hinged | 36.644 | 36.644 | 0.0097 | 0.495 | 0.238 | 0.000 | 5.864 | 0.000 |
| sliding | 36.644 | 36.644 | 0.0097 | 0.495 | 84.898 | 0.000 | 15.148 | 0.000 |
| iris | 36.644 | 36.644 | 0.0097 | 0.495 | 320.304 | 0.000 | 61.410 | 0.000 |

Capsule area 254.5 mm², emergency spring 13010.2 N, nut 4.62:1, trigger 4.25:1, sear release 1.44 N, leaf mass 145.6 kg, magnet hold 205.0 N.

## Self-closing ball-bearing hinges

The slam leaf hangs on 3 self-closing ball-bearing hinges. Each hinge has a pin, inner and outer races, balls, and a torsion spring.

| Quantity | Value |
| --- | --- |
| Pin radius | 8.00 mm |
| Ball diameter | 8.00 mm |
| Spring wire | 6.00 mm |
| Spring mean diameter | 40.00 mm |
| Rate per hinge | 16.88 N·m/rad |
| Close torque at 90° | 97.24 N·m |
| Ball-bearing friction | 0.003 N·m |
| Gasket crush torque | 50111.35 N·m |
| Gasket land | 0.093 m² |
| Dog pin radius | 12.00 mm |
| Dog screening torque | 56382.42 N·m |
| Dog contact | True |
| Released close time | 0.74 s |
| Released leaf open | 0.00 |

Gasket crush torque is the seated elastomer force times the leaf arm. It opposes the last squeeze. Dogs engage when the leaf reaches gasket contact and pull the last squeeze if the measured dog-pin screening torque exceeds that crush. Dogs latch only after the leaf reaches the squeeze angle. The close time is the rigid-body result of the measured torsion springs, bearing friction, dog pull, and that crush ramp. It does not include stop impact.

## Slam-shut sudden breach

Open hatch, then the fault chamber is opened to a 200 Pa sink through the slam opening of 1.900 m². End time 2.20 s, outside 35.08 kPa, inside 82.32 kPa, door open 0.00, dogs True. The cabin regulator stayed on.

## hinged

Open hatch at 0.00 s: outside 101.33 kPa, inside 101.33 kPa, door open 1.00.

Outside vacuum 101.28 → 1.50 kPa. Inside 101.31 kPa. Pump removed 43.48 kg. Door open 0.00.

Regulated hold inside 101.31 → 101.31 kPa over 4.9 s. Outside 1.45 kPa. Makeup 0.000000 kg/s. Leak 0.000000 kg/s.

Isolated hold inside 101.31 → 101.31 kPa over 4.9 s. Outside 1.41 kPa. Leak 0.000000 kg/s. Makeup 0.000000 kg/s.

Inside ramp 101.43 → 202.58 kPa. Outside 0.85 kPa, ΔP 201.73 kPa. Bottle 10024.66 → 2530.98 kPa.

3D stress plot: `stills/hinged-stress.png`. 3D gas plot: `stills/hinged-gas.png`. Deformed shape at 40×: `stills/hinged-deformed.png`.

## sliding

Open hatch at 0.00 s: outside 101.33 kPa, inside 101.33 kPa, door open 1.00.

Outside vacuum 101.28 → 1.50 kPa. Inside 101.31 kPa. Pump removed 43.48 kg. Door open 0.00.

Regulated hold inside 101.31 → 101.31 kPa over 4.9 s. Outside 1.45 kPa. Makeup 0.000000 kg/s. Leak 0.000000 kg/s.

Isolated hold inside 101.31 → 101.31 kPa over 4.9 s. Outside 1.41 kPa. Leak 0.000000 kg/s. Makeup 0.000000 kg/s.

Inside ramp 101.33 → 202.48 kPa. Outside 0.85 kPa, ΔP 201.64 kPa. Bottle 10032.22 → 2537.88 kPa.

3D stress plot: `stills/sliding-stress.png`. 3D gas plot: `stills/sliding-gas.png`. Deformed shape at 40×: `stills/sliding-deformed.png`.

## iris

Open hatch at 0.00 s: outside 101.33 kPa, inside 101.33 kPa, door open 1.00.

Outside vacuum 101.27 → 1.50 kPa. Inside 101.31 kPa. Pump removed 43.48 kg. Door open 0.00.

Regulated hold inside 101.31 → 101.31 kPa over 4.9 s. Outside 1.45 kPa. Makeup 0.000000 kg/s. Leak 0.000000 kg/s.

Isolated hold inside 101.31 → 101.31 kPa over 4.9 s. Outside 1.41 kPa. Leak 0.000000 kg/s. Makeup 0.000000 kg/s.

Inside ramp 101.37 → 202.51 kPa. Outside 0.85 kPa, ΔP 201.67 kPa. Bottle 10029.17 → 2535.48 kPa.

3D stress plot: `stills/iris-stress.png`. 3D gas plot: `stills/iris-gas.png`. Deformed shape at 40×: `stills/iris-deformed.png`.

## Witness checks

hinged: outside 36.644 m³, inside 36.644 m³, measured gap 0.238 µm, open gap 0.000 µm, perimeter 5.864 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 166.5 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 74.6 Pa. sliding: outside 36.644 m³, inside 36.644 m³, measured gap 84.898 µm, open gap 0.000 µm, perimeter 15.148 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 158.0 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 168 Pa. iris: outside 36.644 m³, inside 36.644 m³, measured gap 320.304 µm, open gap 0.000 µm, perimeter 61.410 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 159.4 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 136 Pa.

- Gauge reconstruction matches the model state: pass
- Pump-down time to P/e matches plant τ: pass (161.3 s against 157.3 s)
- Regulated hold stayed near the setpoint: pass
- Inside ramp reached the model 2 atm target on closed hatches: pass

## Cases

| Case | Result | Detail |
| --- | --- | --- |
| Slam-shut under slow fault-chamber pump-down | pass | Slow pump-down. Trip at 20.30 s with outside 95.59 kPa and inside 95.61 kPa. Dogs at 20.40 s. Both chambers fall together until the leaf seats. This is not a sudden-breach closure. Fault 101.28→1.50 kPa. |
| Self-closing ball-bearing hinges with the magnet released | pass | Released hinges closed the leaf in 0.74 s. Measured close torque 97.24 N·m against ball-bearing friction 0.003 N·m. Seated gasket crush is 50111.35 N·m and opposes the last squeeze. |
| Slam-shut sudden outside breach | pass | After the open hatch, the fault chamber was opened to a 200 Pa sink through the slam opening. Trip 2.04 s, dogs 2.10 s. End outside 35.08 kPa, inside 82.32 kPa, door open 0.00. Cabin regulator stayed on. This is the sudden-breach case, not the slow pump-down. |
| hinged outside vacuum with inside held at 1 atm | pass | Pump removed 43.48 kg from the 36.644 m³ outside chamber. Outside gauge 101.28→1.50 kPa, inside gauge 101.31 kPa, ΔP 99.80 kPa, shell hoop 5.99 MPa. |
| sliding outside vacuum with inside held at 1 atm | pass | Pump removed 43.48 kg from the 36.644 m³ outside chamber. Outside gauge 101.28→1.50 kPa, inside gauge 101.31 kPa, ΔP 99.80 kPa, shell hoop 5.99 MPa. |
| iris outside vacuum with inside held at 1 atm | pass | Pump removed 43.48 kg from the 36.644 m³ outside chamber. Outside gauge 101.27→1.50 kPa, inside gauge 101.31 kPa, ΔP 99.80 kPa, shell hoop 5.99 MPa. |
| sliding closed-door isolation | measured | Regulated hold. Inside 101.31 kPa against outside 1.45 kPa. Regulator makeup 0.000000 kg/s. Stable pressure includes makeup. |
| iris closed-door isolation | measured | Regulated hold. Inside 101.31 kPa against outside 1.45 kPa. Regulator makeup 0.000000 kg/s. Stable pressure includes makeup. |
| hinged slow inside ramp to 2 atm with vacuum outside | pass | Inside rose from 101.43 kPa to 202.58 kPa. Outside 0.85 kPa, measured ΔP 201.73 kPa. Shell hoop 12.10 MPa. Gasket bearing 2.52 MPa uses an assumed land of 8% of the opening area. Bottle 15000.0→2530.98 kPa. Door open 0.00. |
| sliding slow inside ramp to 2 atm with vacuum outside | pass | Inside rose from 101.33 kPa to 202.48 kPa. Outside 0.85 kPa, measured ΔP 201.64 kPa. Shell hoop 12.10 MPa. Gasket bearing 2.52 MPa uses an assumed land of 8% of the opening area. Bottle 15000.0→2537.88 kPa. Door open 0.00. |
| iris slow inside ramp to 2 atm with vacuum outside | pass | Inside rose from 101.37 kPa to 202.51 kPa. Outside 0.85 kPa, measured ΔP 201.67 kPa. Shell hoop 12.10 MPa. Gasket bearing 2.52 MPa uses an assumed land of 8% of the opening area. Bottle 15000.0→2535.48 kPa. Door open 0.00. |
| Double-sliding motor close, seat, and dog while outside pump-down starts | measured | Sliding motors closed, seated, and dogged the leaves. The leaves seated at 3.40 s with inside 100.90 kPa and outside 100.85 kPa. Door open 0.00. Motor force 814.3 N. |
| Iris motor close and lock while outside pump-down starts | measured | Iris motors closed and locked the leaves. The leaves seated at 6.10 s with inside 100.04 kPa and outside 99.99 kPa. Door open 0.00. Motor torque 0.64 N·m from each leaf rotor. That close is near-equal-pressure operation. |
| Iris steel load path through spindles, bushings, seats, and locks | measured | Spindle contact True at worst 1.032 mm. Bushing path 0.000 mm. Seat gap 0.000 mm. Seat-to-frame 0.000 mm. Lock contact True at shoe path 0.000 mm. Neighbour gap 37.500 mm. Independent leaf support True. Housing gasket contact True. |
| hinged geometric leak and isolated hold | measured | Traced mesh path max gap 0.238 µm, open gap after 1.50 mm squeeze 0.000 µm, path 5.864 m, geometric area 0.000 mm². Area is the integral of open gap along the sampled CAD seal path. Regulated makeup 0.000000 kg/s. Isolated leak 0.000000 kg/s. Isolated decay 0.000 Pa/s. Acceptance is not determined. |
| sliding geometric leak and isolated hold | measured | Traced mesh path max gap 84.898 µm, open gap after 1.50 mm squeeze 0.000 µm, path 15.148 m, geometric area 0.000 mm². Area is the integral of open gap along the sampled CAD seal path. Regulated makeup 0.000000 kg/s. Isolated leak 0.000000 kg/s. Isolated decay 0.000 Pa/s. Acceptance is not determined. |
| iris geometric leak and isolated hold | measured | Traced mesh path max gap 320.304 µm, open gap after 1.50 mm squeeze 0.000 µm, path 61.410 m, geometric area 0.000 mm². Area is the integral of open gap along the sampled CAD seal path. Regulated makeup 0.000000 kg/s. Isolated leak 0.000000 kg/s. Isolated decay 0.000 Pa/s. Acceptance is not determined. |
| hinged tube-shell hoop at measured pressures | pass | Tube-shell hoop only. Pump-down 5.99 MPa, charge 12.10 MPa, yield 250 MPa. This is not the hatch retention path. |
| sliding tube-shell hoop at measured pressures | pass | Tube-shell hoop only. Pump-down 5.99 MPa, charge 12.10 MPa, yield 250 MPa. This is not the hatch retention path. |
| iris tube-shell hoop at measured pressures | pass | Tube-shell hoop only. Pump-down 5.99 MPa, charge 12.10 MPa, yield 250 MPa. This is not the hatch retention path. |
| Inside ramp mass from the charged bottle | pass | Sliding inside mass change 44.05 kg. Iris inside mass change 44.05 kg. Hinged inside mass change 44.05 kg. |
| Gauge reconstruction, pump-curve, regulated hold, and ramp checks | pass | hinged: outside 36.644 m³, inside 36.644 m³, measured gap 0.238 µm, open gap 0.000 µm, perimeter 5.864 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 166.5 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 74.6 Pa. sliding: outside 36.644 m³, inside 36.644 m³, measured gap 84.898 µm, open gap 0.000 µm, perimeter 15.148 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 158.0 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 168 Pa. iris: outside 36.644 m³, inside 36.644 m³, measured gap 320.304 µm, open gap 0.000 µm, perimeter 61.410 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 159.4 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 136 Pa. |

## Screening checks

| Check | Result | Detail |
| --- | --- | --- |
| Slam leaf mesh | pass | slam-leaf: 224 tris, min edge 25.06 mm, volume 0.019 m³, closed. |
| Slam gasket contact | pass | slam-leaf to slam-gasket-top: mesh gap 0.00 mm, overlap 1032×16 mm. slam-leaf to slam-gasket-bottom: mesh gap 0.00 mm, overlap 1032×16 mm. slam-leaf to slam-gasket-port: mesh gap 0.00 mm, overlap 16×1900 mm. slam-leaf to slam-gasket-starboard: mesh gap 0.00 mm, overlap 16×1900 mm. |
| Slam leaf land | pass | Measured land around the 1.00 × 1.90 m opening is 40.0 mm. |
| slam-leaf design-100 | measured | design-100: simply supported Navier plate on the mesh bounds, 1.980×1.080×49.2 mm equivalent, δ=0.59 mm, σ=27.8 MPa, min mesh edge 25.06 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slam-leaf design-200 | measured | design-200: simply supported Navier plate on the mesh bounds, 1.980×1.080×49.2 mm equivalent, δ=1.18 mm, σ=55.5 MPa, min mesh edge 25.06 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slam-leaf vacuum | measured | vacuum: simply supported Navier plate on the mesh bounds, 1.980×1.080×49.2 mm equivalent, δ=0.59 mm, σ=27.8 MPa, min mesh edge 25.06 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slam-leaf overpressure | measured | overpressure: simply supported Navier plate on the mesh bounds, 1.980×1.080×49.2 mm equivalent, δ=1.19 mm, σ=56.0 MPa, min mesh edge 25.06 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| Slam dogs | pass | Four dogs are present on the closed leaf. |
| Accelerator capsule, nut, sear, trigger, and spring cylinder | pass | The imported accelerator capsule, nut, sear, trigger, and spring cylinder sit on the hold-open stop inside the pipe. |
| Magnetic hold-open | pass | The weak magnet and leaf keeper are present on the hold-open stop for the parked-open leaf. |
| Accelerator trip sequence | pass | Capsule expands 4.0 mm, upper pin withdraws 5.0 mm, plunger travels 8.0 mm into the parked leaf, and the leaf seats. Armed plunger gap 2.0 mm. |
| Slam leaf swing envelope | pass | The leaf and hold-open gear stay inside the pipe through the GIF swing. Worst radius 1769.6 mm against inner radius 1800.0 mm. Closest leaf-to-spring 33.5 mm, leaf-to-stop 51.0 mm. Spring max X -589.6 mm, leaf min X -556.0 mm. |
| slide-leaf-port mesh | pass | slide-leaf-port: 84 tris, min edge 7.00 mm, volume 0.074 m³, closed. |
| slide-leaf-starboard mesh | pass | slide-leaf-starboard: 84 tris, min edge 7.00 mm, volume 0.074 m³, closed. |
| Sliding meeting stile | pass | Closed leaves meet with 0.00 mm gap and 2005 mm vertical overlap. |
| slide-leaf-port seat | pass | slide-leaf-port to slide-seat-port: mesh gap 0.00 mm, overlap 10×1985 mm. |
| slide-leaf-starboard seat | pass | slide-leaf-starboard to slide-seat-starboard: mesh gap 0.00 mm, overlap 10×1985 mm. |
| Sliding frame gasket | pass | slide-leaf-port to slide-gasket-top: mesh gap 0.00 mm, overlap 620×10 mm. slide-leaf-starboard to slide-gasket-top: mesh gap 0.00 mm, overlap 620×10 mm. slide-leaf-port to slide-gasket-bottom: mesh gap 0.00 mm, overlap 620×10 mm. slide-leaf-starboard to slide-gasket-bottom: mesh gap 0.00 mm, overlap 620×10 mm. slide-leaf-port to slide-gasket-port: mesh gap 0.00 mm, overlap 10×1985 mm. slide-leaf-starboard to slide-gasket-starboard: mesh gap 0.00 mm, overlap 10×1985 mm. slide-leaf-port to slide-gasket-meeting: mesh gap 0.00 mm, overlap 22×2005 mm. slide-leaf-starboard to slide-gasket-meeting: mesh gap 0.00 mm, overlap 22×2005 mm. |
| slide-leaf-port design-100 | measured | design-100: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.05 mm, σ=7.7 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-starboard design-100 | measured | design-100: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.05 mm, σ=7.7 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-port design-200 | measured | design-200: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.09 mm, σ=15.4 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-starboard design-200 | measured | design-200: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.09 mm, σ=15.4 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-port vacuum | measured | vacuum: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.05 mm, σ=7.7 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-starboard vacuum | measured | vacuum: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.05 mm, σ=7.7 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-port overpressure | measured | overpressure: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.09 mm, σ=15.6 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| slide-leaf-starboard overpressure | measured | overpressure: simply supported Navier plate on the mesh bounds, 2.005×0.620×60.0 mm equivalent, δ=0.09 mm, σ=15.6 MPa, min mesh edge 7.00 mm. Screening stays below the lab yield and gasket-squeeze numbers. This is not a contact FEA or a qualification. |
| Sliding steel guides, seats, and keepers | pass | Guide gap 0.000 mm. Steel seat gap 0.000 mm. Keeper gap 0.000 mm. Dog gap 0.000 mm. Travel 0.620 m. |
| Sliding motor close, seat, and dog under developing pressure | measured | Sliding motors closed, seated, and dogged the leaves. The leaves seated at 3.40 s with inside 100.90 kPa and outside 100.85 kPa. Door open 0.00. Motor force 814.3 N from measured rotor and pinion. |
| Iris leaf meshes | pass | 24 iris leaves tessellate with measurable volume. |
| Closed iris bore | measured | Closed iris covers 77/77 bore sample points. Sample coverage is not a continuous compressed seal. |
| Iris neighbour overlap | measured | Worst plan overlap 54.8 mm on iris-closure/door/leaves/leaf-14. Neighbour mesh gap 37.500 mm. Bearing overlap 0.0 mm. Independent leaf support True. Plan overlap without Z contact is not a compressed steel bearing. Stacked petals are carried by each leaf's spindle, bushing, seat, and lock. |
| Iris seals | measured | 29 iris seal or seat parts are present. Presence is not a compressed continuous seal. |
| Iris leaves design-100 | fail | 24 leaves at 100.00 kPa. Pressure acts on the closed petal union from r=0.000 m to r=1.500 m. Each petal is carried at its spindle r=1.458 m and seat ring from r=1.492 m. The inner tip has no seat. Neighbour steel does not bear. Assumed four-edge Navier plate, worst leaf iris-closure/door/leaves/leaf-01: radial 1.500 m, free width 0.262 m, plan overlap 57.9 mm, bearing overlap 0.0 mm, neighbour mesh gap 37.500 mm, δ=0.17 mm, σ=32.9 MPa. Measured-support cantilever from spindle to inner tip: length 1.458 m, width 0.262 m, thickness 12.5 mm, δ=1736.86 mm, σ=4083.4 MPa. The Navier numbers assume edge supports that the CAD does not show. This is not a contact FEA. |
| Iris leaves design-200 | fail | 24 leaves at 200.00 kPa. Pressure acts on the closed petal union from r=0.000 m to r=1.500 m. Each petal is carried at its spindle r=1.458 m and seat ring from r=1.492 m. The inner tip has no seat. Neighbour steel does not bear. Assumed four-edge Navier plate, worst leaf iris-closure/door/leaves/leaf-01: radial 1.500 m, free width 0.262 m, plan overlap 57.9 mm, bearing overlap 0.0 mm, neighbour mesh gap 37.500 mm, δ=0.34 mm, σ=65.8 MPa. Measured-support cantilever from spindle to inner tip: length 1.458 m, width 0.262 m, thickness 12.5 mm, δ=3473.73 mm, σ=8166.8 MPa. The Navier numbers assume edge supports that the CAD does not show. This is not a contact FEA. |
| Iris leaves vacuum | fail | 24 leaves at 100.07 kPa. Pressure acts on the closed petal union from r=0.000 m to r=1.500 m. Each petal is carried at its spindle r=1.458 m and seat ring from r=1.492 m. The inner tip has no seat. Neighbour steel does not bear. Assumed four-edge Navier plate, worst leaf iris-closure/door/leaves/leaf-01: radial 1.500 m, free width 0.262 m, plan overlap 57.9 mm, bearing overlap 0.0 mm, neighbour mesh gap 37.500 mm, δ=0.17 mm, σ=32.9 MPa. Measured-support cantilever from spindle to inner tip: length 1.458 m, width 0.262 m, thickness 12.5 mm, δ=1738.00 mm, σ=4086.1 MPa. The Navier numbers assume edge supports that the CAD does not show. This is not a contact FEA. |
| Iris leaves overpressure | fail | 24 leaves at 201.78 kPa. Pressure acts on the closed petal union from r=0.000 m to r=1.500 m. Each petal is carried at its spindle r=1.458 m and seat ring from r=1.492 m. The inner tip has no seat. Neighbour steel does not bear. Assumed four-edge Navier plate, worst leaf iris-closure/door/leaves/leaf-01: radial 1.500 m, free width 0.262 m, plan overlap 57.9 mm, bearing overlap 0.0 mm, neighbour mesh gap 37.500 mm, δ=0.34 mm, σ=66.3 MPa. Measured-support cantilever from spindle to inner tip: length 1.458 m, width 0.262 m, thickness 12.5 mm, δ=3504.72 mm, σ=8239.6 MPa. The Navier numbers assume edge supports that the CAD does not show. This is not a contact FEA. |
| Iris spindles, motors, and locks | measured | Measured 24 spindles, 24 rotors, and 24 lock guides. Support ring inner radius 1525.3 mm, outer 1625.0 mm. |
| Iris closed-pose steel contacts | measured | Leaf-to-spindle worst 1.032 mm. Spindle-to-ring worst 47.918 mm. Bushing path worst 0.000 mm. Motor-to-ring worst 0.000 mm. Leaf-to-ring worst 63.831 mm. Leaf-to-seat worst 0.000 mm. Seat-to-frame worst 0.000 mm. Leaf-to-annulus worst 95.833 mm. Leaf-to-support worst 124.643 mm. Pad worst 54.000 mm. Finger worst 53.750 mm. Lock-shoe path worst 0.000 mm. Neighbour steel gap worst 37.500 mm. Housing gasket contact True. Independent leaf support True. Petal steel bearing False. |
| Iris pressure-area force balance | measured | Crew bore area 3.142 m² is the 1.000 m opening. Housing-gasket inner radius 1.480 m gives seal-disk area 6.882 m². Closed leaves cover a union of 6.052 m². Sum of full leaf plan areas 7.267 m² counts overlapping petals twice. Cabin-facing exposed sum 6.052 m² and fault-facing exposed sum 6.052 m² assign each covered point to one leaf. Worst cabin-facing leaf 0.302 m², worst fault-facing leaf 0.307 m². Leaves run from r=0.000 m to r=1.500 m. Spindles sit at r=1.458 m. Seat rings start at r=1.492 m. |
| Iris load path design-100 cabin-high | measured | design-100 cabin-high: crew-bore force 314.2 kN on 3.142 m². Seal-disk force 688.2 kN on gasket inner radius 1.480 m. Union leaf force 605.2 kN. Exposed leaf-force sum 605.2 kN. Full-leaf force sum 726.7 kN counts overlap. Worst exposed leaf 30.17 kN. Spindle shear 27.31 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.48 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path design-100 fault-high | measured | design-100 fault-high: crew-bore force 314.2 kN on 3.142 m². Seal-disk force 688.2 kN on gasket inner radius 1.480 m. Union leaf force 605.2 kN. Exposed leaf-force sum 605.2 kN. Full-leaf force sum 726.7 kN counts overlap. Worst exposed leaf 30.73 kN. Spindle shear 27.82 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.48 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path design-200 cabin-high | measured | design-200 cabin-high: crew-bore force 628.3 kN on 3.142 m². Seal-disk force 1376.5 kN on gasket inner radius 1.480 m. Union leaf force 1210.4 kN. Exposed leaf-force sum 1210.4 kN. Full-leaf force sum 1453.4 kN counts overlap. Worst exposed leaf 60.33 kN. Spindle shear 54.63 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.96 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path design-200 fault-high | measured | design-200 fault-high: crew-bore force 628.3 kN on 3.142 m². Seal-disk force 1376.5 kN on gasket inner radius 1.480 m. Union leaf force 1210.4 kN. Exposed leaf-force sum 1210.4 kN. Full-leaf force sum 1453.4 kN counts overlap. Worst exposed leaf 61.46 kN. Spindle shear 55.65 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.96 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path vacuum cabin-high | measured | vacuum cabin-high: crew-bore force 314.4 kN on 3.142 m². Seal-disk force 688.7 kN on gasket inner radius 1.480 m. Union leaf force 605.6 kN. Exposed leaf-force sum 605.6 kN. Full-leaf force sum 727.2 kN counts overlap. Worst exposed leaf 30.19 kN. Spindle shear 27.33 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.48 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path vacuum fault-high | measured | vacuum fault-high: crew-bore force 314.4 kN on 3.142 m². Seal-disk force 688.7 kN on gasket inner radius 1.480 m. Union leaf force 605.6 kN. Exposed leaf-force sum 605.6 kN. Full-leaf force sum 727.2 kN counts overlap. Worst exposed leaf 30.75 kN. Spindle shear 27.84 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.48 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path overpressure cabin-high | measured | overpressure cabin-high: crew-bore force 633.9 kN on 3.142 m². Seal-disk force 1388.7 kN on gasket inner radius 1.480 m. Union leaf force 1221.2 kN. Exposed leaf-force sum 1221.2 kN. Full-leaf force sum 1466.3 kN counts overlap. Worst exposed leaf 60.87 kN. Spindle shear 55.12 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.96 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris load path overpressure fault-high | measured | overpressure fault-high: crew-bore force 633.9 kN on 3.142 m². Seal-disk force 1388.7 kN on gasket inner radius 1.480 m. Union leaf force 1221.2 kN. Exposed leaf-force sum 1221.2 kN. Full-leaf force sum 1466.3 kN counts overlap. Worst exposed leaf 62.01 kN. Spindle shear 56.15 MPa on Ø37.50 mm from that worst exposed leaf. Housing gasket compression 0.96 MPa uses the seal-disk force and is a seal check, not the steel path. Support gap on this face 0.000 mm. Spindle contact True, spindle supported True, lock contact True, frame contact True, independent leaf support True. Measured steel contacts carry this prescribed load in screening. Exposed leaf forces sum to the union area. This is not a contact FEA. |
| Iris motor close and lock under developing pressure | measured | Iris motors closed and locked the leaves. The leaves seated at 6.10 s with inside 100.04 kPa and outside 99.99 kPa. Door open 0.00. Motor torque 0.64 N·m from measured rotor size and the lab air-gap shear. That close is near-equal-pressure operation, not emergency close against a large developing differential. |
| Bulkhead walkway slots | pass | Bulkhead plates remain continuous at the walkway sample points. |
| Measured plant volumes and pressures | pass | hinged: outside 36.644 m³, inside 36.644 m³, pump 0.0097 m³, bottle 0.495 m³. Outside 101.28→1.50 kPa. Inside hold 101.31 kPa. Inside ramp 101.43→202.58 kPa. sliding: outside 36.644 m³, inside 36.644 m³, pump 0.0097 m³, bottle 0.495 m³. Outside 101.28→1.50 kPa. Inside hold 101.31 kPa. Inside ramp 101.33→202.48 kPa. iris: outside 36.644 m³, inside 36.644 m³, pump 0.0097 m³, bottle 0.495 m³. Outside 101.27→1.50 kPa. Inside hold 101.31 kPa. Inside ramp 101.37→202.51 kPa. |
| Inside isolation after the 1 atm hold | measured | Regulated 5 s hold. Inside 101.31 kPa against outside 1.45 kPa. Makeup 0.000000 kg/s. This is pressure control, not an airtight-door result. |
| Inside isolation after the 1 atm hold | measured | Regulated 5 s hold. Inside 101.31 kPa against outside 1.45 kPa. Makeup 0.000000 kg/s. This is pressure control, not an airtight-door result. |
| Inside isolation after the 1 atm hold | measured | Regulated 5 s hold. Inside 101.31 kPa against outside 1.45 kPa. Makeup 0.000000 kg/s. This is pressure control, not an airtight-door result. |
| Geometric leak and isolated hold | measured | Traced mesh seal path: max gap 0.238 µm, open gap 0.000 µm, path 5.864 m, geometric area 0.000 mm². Isolated leak 0.000000 kg/s, decay 0.000 Pa/s. Acceptance is not determined. |
| Geometric leak and isolated hold | measured | Traced mesh seal path: max gap 84.898 µm, open gap 0.000 µm, path 15.148 m, geometric area 0.000 mm². Isolated leak 0.000000 kg/s, decay 0.000 Pa/s. Acceptance is not determined. |
| Geometric leak and isolated hold | measured | Traced mesh seal path: max gap 320.304 µm, open gap 0.000 µm, path 61.410 m, geometric area 0.000 mm². Isolated leak 0.000000 kg/s, decay 0.000 Pa/s. Acceptance is not determined. |
| Self-closing ball-bearing hinges | pass | Three ball-bearing hinges carry 3 torsion springs. Measured ball 8.00 mm, spring wire 6.00 mm, mean diameter 40.00 mm, close torque 97.24 N·m, bearing friction 0.003 N·m, seated gasket crush 50111.35 N·m opposing the last squeeze. Released hinges seated the leaf in 0.74 s. |
| Gauge reconstruction and plant consistency | pass | hinged: outside 36.644 m³, inside 36.644 m³, measured gap 0.238 µm, open gap 0.000 µm, perimeter 5.864 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 166.5 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 74.6 Pa. sliding: outside 36.644 m³, inside 36.644 m³, measured gap 84.898 µm, open gap 0.000 µm, perimeter 15.148 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 158.0 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 168 Pa. iris: outside 36.644 m³, inside 36.644 m³, measured gap 320.304 µm, open gap 0.000 µm, perimeter 61.410 m, geometric leak area 0.000 mm². Gauge reconstruction error 0.000 Pa. Outside vacuum to P/e 159.4 s against τ 157.3 s. Isolated-hold decay 0.000 Pa/s. Ramp target error 136 Pa. |

## CSV traces and 3D simulation plots

- `hinged-protocol.csv`
- `hinged-decompression.csv`
- `hinged-hold.csv`
- `hinged-isolated-hold.csv`
- `hinged-overpressure.csv`
- `sliding-protocol.csv`
- `sliding-decompression.csv`
- `sliding-hold.csv`
- `sliding-isolated-hold.csv`
- `sliding-overpressure.csv`
- `iris-protocol.csv`
- `iris-decompression.csv`
- `iris-hold.csv`
- `iris-isolated-hold.csv`
- `iris-overpressure.csv`
- `hinge-close.csv`
- `slam-breach.csv`

## Conclusion

The self-closing ball-bearing hinges close the leaf when the magnet is released. That ordinary close is a measured hinge-spring result.

The slam-shut seated during a slow pump-down. Both chambers fall together until the leaf closes. That does not establish a sudden-breach closure.

The sudden-breach run ended with inside 82.32 kPa. A slow pump-down result is not emergency-closure evidence.

A stable regulated hold is not an airtight-door result. The isolated-hold traces, geometric leak areas, and regulator makeup are the leak record. No acceptance leak rate is applied, so leak cases stay measured.

The earlier 219 mm iris path mixed the Books frame seals, which sit 114.6 mm from the leaves, with neighbour fallback stations. The current path follows the petal gaskets, the housing gasket, and the adapter. Neighbour petals overlap in plan and remain 4.167 mm or 37.500 mm apart in Z, so that plan overlap is not a compressed steel bearing. Petal gaskets occupy those stacked joints: measured gasket Z span 31.2–64.5 mm. Zero geometric leak still follows from applying the 1.50 mm squeeze allowance to the measured mesh gaps. The laboratory does not solve gasket deformation, compression continuity, or a section through the stacked junctions.

Iris force accounting: crew-bore area 3.142 m², seal-disk area 6.882 m² at gasket inner radius 1.480 m, leaf union 6.052 m², full-leaf plan sum 7.267 m², cabin-facing exposed sum 6.052 m², fault-facing exposed sum 6.052 m². Full leaf area includes overlap. Exposed area assigns each covered point to the facing leaf. Leaves run from r=0.000 m to r=1.500 m. Spindles sit at r=1.458 m. Seat rings start at r=1.492 m.

Iris steel contacts at the closed pose: leaf-to-spindle worst 1.032 mm, bushing path worst 0.000 mm, seat gap worst 0.000 mm, seat-to-frame worst 0.000 mm, lock-shoe path worst 0.000 mm, neighbour gap worst 37.500 mm. Housing gasket contact is True. Independent leaf support is True. Load-path screening uses those contacts at prescribed 100 kPa and 200 kPa in both directions. Stacked petals stay non-bearing. Seals are not the steel path. Leaf screening reports both the assumed four-edge Navier plate and a cantilever from the spindle to the free inner tip.

Iris close is commanded when the hatch window ends, and the outside pump starts at the same time. Each leaf motor torque is 0.64 N·m from the measured rotor and the lab air-gap shear 15.0 kPa. Spindle friction uses μ=0.15 and the measured leaf area. Locks latch only when the measured lock faces contact the seated leaves. After pump-down the iris door open fraction is 0.00. The leaves seated at 6.10 s with inside 100.04 kPa and outside 99.99 kPa. That close is near-equal-pressure operation, not emergency close against a large developing differential.

Sliding close is commanded when the hatch window ends, and the outside pump starts at the same time. Motor force is 814.3 N from the measured rotor and pinion. Dogs latch only when the measured seats, keepers, and dogs contact. After pump-down the sliding door open fraction is 0.00. The leaves seated at 3.40 s with inside 100.90 kPa and outside 100.85 kPa.

After the regulated hold, the double-sliding tube had inside 101.31 kPa against outside 1.45 kPa. After the ramp it had inside 202.48 kPa against outside 0.85 kPa. The iris tube had inside 101.31 kPa against outside 1.45 kPa after the regulated hold, and inside 202.51 kPa against outside 0.85 kPa after the ramp.

On this run the slam-shut, double-sliding, and iris closures seated and held the measured protocol pressures. Iris leaf screening on the measured spindle supports does not keep the 12.5 mm petals inside yield and gasket squeeze at 100 kPa or 200 kPa. That is a laboratory screening result, not a class qualification. Leak cases stay measured until an acceptance leak rate exists.

An in-orbit repeat of this setup uses the same taps, gauges, thermometers, regulated hold, isolated hold, CSV columns, and 3D screening plots. Compare those traces with this report.
