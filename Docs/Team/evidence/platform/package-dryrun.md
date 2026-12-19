# Packaging dry run (local only, nothing uploaded)

Commit `0be58cea39a9`, run 2026-12-19 05:14 UTC by `Tools/Release/Invoke-PackageDryRun.ps1`. Game ID `local.darkrp_next`.

## Checks

| Check | Result | Detail |
|---|---|---|
| client artifact | PASS | PASSED: no server files, names or strings in the client assembly or code archive |
| clean client | PASS | archive darkrp_next.client.cll: 1,658,743 bytes, 1332 sources, compiler 'local.darkrp_next', whitelist True, defines 'SANDBOX'; PASSED: the archive builds on its own into a 10,930,688 byte assembly |
| addon scripts on a stock clean client | PASS | 3 public .csx readers compile against the shipped archive alone, game types from DarkRPNext only, no server names |
| operator-adapter scripts | PASS | with operator adapter compiled in: PASSED Examples/Addons/AlderYard/Assets/alderyard/AlderYardReader.csx: 0 errors; game types used: CityExamples.AlderYardPresentation; stock clean client (expected to fail by design): FAILED Examples/Addons/AlderYard/Assets/alderyard/AlderYardReader.csx: 1 errors against the clean-client archive |
| game package | PASS | 4656 files, 311.1 MB: client archive only, no server code, sources, docs or tools |
| addon packages | PASS | 15 manifests: addon, no source files, parent local.darkrp_next, resources present, no shared asset paths, no server scripts |

## Public game package would contain

| Top level | Files | Size |
|---|---|---|
| `darkrp_next.sbproj` | 1 | 0.0 MB |
| `.bin` | 1 | 1.6 MB |
| `Assets` | 4291 | 307.6 MB |
| `Localization` | 356 | 1.9 MB |
| `ProjectSettings` | 7 | 0.0 MB |

Assets is an upper bound (307.6 MB of sources): `PublishUsedAssetsOnly` keeps only what the scenes use, and the editor adds compiled `_c` files at publish time.

## Would not contain

- Code/ sources                -> the client gets .bin/darkrp_next.cll only; operators get Code/ in the dedicated bundle
- *.Server.cs and #if SERVER   -> stripped from the .cll (empty stubs); compiled only by the dedicated server
- .bin/*.server.cll            -> never in a Workshop item (Editor.ProjectPublisher.GoesInWorkshop)
- Docs/, Tools/, ServerTests/  -> repository and dedicated bundle only
- Examples/Addons/Compiled     -> source modules compiled into the operator's server build, not public packs
- Editor/, unittest/           -> editor-only, ignored by the compiler
- .drn-data, server data       -> never packaged; lives in the server's FileSystem.Data folder

## Example addon packages

| Package | Manifest | Asset files |
|---|---|---|
| `local.alderyard_board` | `Examples/Addons/AlderYard/alderyard_board.sbproj` | 3 (1 .csx, 1 .drnboard, 1 .lang) |
| `local.ashpier_board` | `Examples/Addons/AshPier/ashpier_board.sbproj` | 2 (1 .csx, 1 .drnboard) |
| `local.bellsquare_board` | `Examples/Addons/BellSquare/bellsquare_board.sbproj` | 2 (1 .csx, 1 .drnboard) |
| `local.canal_garage` | `Examples/Addons/CanalGarage/canal_garage.sbproj` | 1 (1 .drnveh) |
| `local.clocklane_groups` | `Examples/Addons/ClockLane/clocklane_groups.sbproj` | 2 (2 .drnprop) |
| `local.harbor_jobs` | `Examples/Addons/Harbor/harbor_jobs.sbproj` | 1 (1 .drnjob) |
| `local.harboragenda_briefs` | `Examples/Addons/HarborAgenda/harboragenda_briefs.sbproj` | 1 (1 .drnbrief) |
| `local.millhaven_fleet` | `Examples/Addons/Millhaven/millhaven_fleet.sbproj` | 2 (2 .drnveh) |
| `local.papermill_goods` | `Examples/Addons/PaperMill/papermill_goods.sbproj` | 2 (2 .drngood) |
| `local.papermill_vendor` | `Examples/Addons/PaperMillVendor/papermill_vendor.sbproj` | 1 (1 .drnvend) |
| `local.pinesteps_board` | `Examples/Addons/PineSteps/pinesteps_board.sbproj` | 2 (1 .drnboard, 1 .csx) |
| `local.quayside_notices` | `Examples/Addons/Quayside/quayside_notices.sbproj` | 1 (1 .drnboard) |
| `local.reedport_charter` | `Examples/Addons/Reedport/reedport_charter.sbproj` | 2 (2 .drnlaw) |
| `local.willowquay_poll` | `Examples/Addons/WillowQuay/willowquay_poll.sbproj` | 1 (1 .drnpoll) |
| `local.orchardtray_goods` | `Docs/Addons/OrchardTray/orchardtray_goods.sbproj` | 2 (2 .drngood) |

Source modules in `Examples/Addons/Compiled`: 22 `*.Server.cs` (server bundle only, stripped from any client archive) and 11 shared/client files (would ship in the game's client archive if an operator compiles them in).

## Not covered here

- A real Workshop install on a second, clean Steam client: needs a published package, so it waits for a release decision.
- Which assets PublishUsedAssetsOnly keeps, and the compiled asset sizes: only the editor publisher computes them.
