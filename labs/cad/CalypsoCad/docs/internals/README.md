# Calypso drawing tools

Set `CALYPSO_BOOKS_ROOT` to the private Books checkout or `CALYPSO_BUNDLE` to a versioned vessel directory containing `vessel.json` and its source tree. Set only one. The default is the accepted arrangement from `vessel.json` (currently Rev K). Optional `CALYPSO_VARIANT` is `accepted`, `arr-002`, `rev-j`, `rev-k`, or `rigging`. An engineering check never changes the accepted revision.

Generated files go under `CALYPSO_GENERATED_DIRECTORY` (default `%LocalAppData%\Novolis\CalypsoCad`), then `accepted`, `arr-002-review`, or `rigging-review`, and the first 16 hex digits of SHA-256 over the arrangement and hull bytes, in that order. Use a clean output root when changing generator versions. Keep private inputs, drawings and captures out of this public repository.

Run `--generate-only`, `--blueprints`, `--acceptance`, `--fab-release` and `--curated-stills` in order. Use `--headless-export` for the full media suite. Use `--cycles` for photoreal Blender stills; they do not replace the Silk visual gate. The deck sheets are in `docs/internals`, hull sheets in `docs/manufacturer` and the drawing register in `docs/blueprints` under the selected output. See [host commands](../../README.md) and [structural terminology](CAL-STRUCT-GLOSSARY.md).
