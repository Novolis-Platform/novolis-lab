# CAL-INT-ARR-002 implementation candidate (Rev I)

**Review only. Not accepted, not as-built, not a fabrication release.** Rev H remains canonical in the parent directory. This package was generated from the attached implementation patch against base commit `570d0c0785ba9dcf72b0b6e98a2f3ffa218e501e`. Review this alongside [the design requirements](../CAL-INT-ARR-002.md). The [complete review archive](ARR-002-review-package.zip) contains the source patch, CAD model, 51-drawing technical package, other internal sheets, fabrication output and evidence. Extract it locally for the complete directory structure.

## Review the generated geometry

- [Deck -1](docs/internals/CAL-INT-DKM1-001.html), [Deck 0](docs/internals/CAL-INT-DK0-001.html), [Deck +1](docs/internals/CAL-INT-DKP1-001.html)
- [General arrangement](docs/internals/CAL-INT-GA-001.html), [sections](docs/internals/CAL-INT-SEC-001.html), [hold](docs/internals/CAL-INT-HOLD-001.html), [hatches](docs/internals/CAL-INT-HTC-001.html)
- Technical drawing package, CAD drawing manifest, CAD model, candidate lock and candidate hull are in the review archive.
- The fabrication output ZIP is inside the review archive for inspection only; it must **not** be used for fabrication.
- Preliminary walkthrough stills were generated locally; no completed video is represented or included.

## Implemented in the candidate

- Reconciled manufacturer hull vertices to 69 x 20.8 x 12.4 m and a centered cross-section. The existing station vertices show a constant-width aft body, not the nominal 4 m aft taper in its metadata. The candidate retains the actual full-width stern to preserve the hatch/loading interface and corrects that metadata (author confirmation required).
- Crossing nominal clear length 2 m, with fore bulkhead reference at 20.85 m and aft reference at 23 m; forward compartment interfaces moved accordingly.
- EVA dressing rooms with forward lockers and outboard benches; compact B chambers and explicit port/starboard exterior shell apertures. Removed external pods and pseudo-door volumes.
- Port switchback stairs with 1.2 m landing targets and 280 mm treads. Chosen 20 risers per deck rise (195 and 180 mm); lift turned to face central access.
- Hold width target 15.8 m; 6 m fore catwalks at both deck levels inside the hold, with guard geometry.
- Deck plans consume generated space and opening geometry and interpolate floor-height hull intersections. Upper-deck roof/headroom contour lines added.

## Generation evidence

The ordinary SDK build was blocked by Windows registry access in the execution sandbox. All CalypsoCad C# source was compiled with installed .NET 11 Roslyn and existing compiled dependency assemblies; this succeeded with framework-version reference warnings. It is not a substitute for the repository's normal build/test pipeline.

| Gate | Result |
| --- | --- |
| generate-only | [Passed](evidence/generate-only.log) |
| blueprints | [Passed](evidence/blueprints.log) (51 drawings; companion emitted five diagnostics) |
| acceptance | [Passed existing checks](evidence/acceptance.log) |
| fab-release | [Generated](evidence/fab-release.log); fit/precision not certified |
| headless-export | Preliminary stills generated; full walkthrough video not verified |
| Normal SDK build, tests, verification scripts | Not verified |

Existing checks are not sufficient to accept the design requirements.

## Remaining release blockers

- Complete D3 collars/pressure closures and the forward docking collar interface; audit shell/liner connection and pressure topology.
- Implement recessed armory cases, split laundry/workshop, recessed aft-starboard WC and its brown-water tank/service interface.
- Prove stepped stair headroom and lift shaft/car clearances; verify actual clear routes on all three decks, pressure closure, complete cargo/RO-RO swept envelopes, and floor/roof/section agreement.
- Reconcile manufacturer companion mesh/OBJ/PDF and all consumer references with the new shell; validate the explicit aperture mesh and fabrication output, including the skin area discrepancy reported in the package. No dependent Books references changed.
- Finish full headless render/video, inspect outputs, and run all normal builds, tests and verification scripts. Promote Rev I only when the complete ARR-002 gates pass.

## Reproducing the candidate

From a clean checkout of the base commit above, extract the review archive and locate `implementation.patch` and run `git apply --check <path-to-implementation.patch>` followed by `git apply <path-to-implementation.patch>`. Run the standard CalypsoCad pipeline in order: `--generate-only`, `--blueprints`, `--acceptance`, `--fab-release`, `--headless-export`. The patch introduces optional CALYPSO_PROJECT_ROOT and CALYPSO_GENERATED_DIRECTORY environment variables for isolation. Keep the result in a separate checkout until accepted. The generated copies in this directory are evidence, not authoritative source.
