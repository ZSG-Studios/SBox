# Release

Hosting, packaging and release checks for DarkRP Next. Owner: Platform & Release. Nothing here publishes or uploads. Every script is local and writes only under `.data_drn\` (`Tools/Clean-Data.ps1` shows its size and, with `-Delete`, empties it). Only `Start-LocalServer.ps1 -Start` starts a server (private, on a disposable copy, in a visible window that does not take focus), and only `Start-LocalClient.ps1` starts a client.

All scripts use the local master engine (`Documents/Codex/2026-12-21/gr/outputs/sbox/game`). A Steam path in `FACEPUNCH_ENGINE` is ignored, and a Steam `-SboxDir` is refused.

| Page or script | What it's for |
|---|---|
| [Hosting.md](Hosting.md) | Operator guide: bundle, configuration, starting `sbox-server`, day-to-day running |
| [ReleaseNotes.md](ReleaseNotes.md), [Credits.md](Credits.md) | What changed, for GitHub, and who made what |
| [pages/](pages/UploadList.md) | Steam page text, change notes, screenshot list and the upload order |
| [StandaloneExport.md](StandaloneExport.md) | The standalone export milestone: requirements and blockers (no export made) |
| [LocalMultiplayer.md](LocalMultiplayer.md) | A real dedicated server and clients on one PC, with nothing published: steps, what works, open items |
| `Tools/Release/Test-ClientArtifact.ps1` | Builds the client like the publisher and fails on any server implementation in the `.dll` or `.cll`. `-Mutant -SelfTest` prove the scanner catches leaks |
| `Tools/Release/Test-DedicatedBundle.ps1` | Stages the operator bundle from `HEAD` and checks contents, privacy, required compiled assets, release IDs, build, client artifact and the Ops install check. `-ReleaseId org.ident` once a public ID exists; add `-Rehearse` to prove an ID on copies before changing the repository |
| `Tools/Release/Test-HostingContract.ps1` | The lobby policy and dedicated-only settings; part of PreReport |
| `Tools/Release/Test-ReleaseGate.ps1` | Refuses a release until `Tools/Acceptance.mjs` accepts every case of `-Report` for the build `-Digest` and the release ID is public. `-SelfTest`; `-Record` writes [what blocks today](../Team/evidence/platform/release-gate.md). Needs Node (`DRN_NODE` or PATH) and blocks without it |
| `Tools/StageDedicated.ps1` | Quick private snapshot of the working tree (game files only) with a SHA-256 manifest, into `.data_drn\runs\platform\dedicated\` (replaced by each run). `-ExpectedPackage org.ident` checks the game identity. Refuses if any file changes while copying, so on a busy shared checkout use `Test-DedicatedBundle.ps1`, which stages from `HEAD` |
| `Tools/Release/Invoke-PackageDryRun.ps1` | Lays out the public game package and every example addon package, and rebuilds the client archive alone as a clean client would, then compiles every public addon `.csx` against it. `-Evidence` writes [the report](../Team/evidence/platform/package-dryrun.md) |
| `Tools/Release/Start-LocalServer.ps1` | Stages `HEAD` (or `-WorkingTree`) as the disposable `local.drnlocalmp` with the compiled resources; `-Start` runs `sbox-server` in a visible, unfocused window, `-Command` sends it a console command, `-Stop` sends `quit` |
| `Tools/Release/Start-LocalClient.ps1` | A client on that server; its window is visible and does not take focus; `-Play` is for a person |
| `Tools/Release/Test-PublishResources.ps1` | Fails when code names an asset that `PublishUsedAssetsOnly` would leave out; the package dry run runs the same check. Text walk, not a publish preview |
| `Tools/Release/Test-ReleaseChecks.ps1` | Offline fixtures for the package rules: leaks, shader sources, required compiled assets, engine choice |
| `Tools/Release/Test-LocalRun.ps1` | Runs both local scripts against stand-in programs; no s&box process |

## How the server/client split works

- `*.Server.cs` files and `#if SERVER` blocks compile only on the dedicated server. The engine wraps each `*.Server.cs` in `#if SERVER`, and the publisher strips disabled text, so the client archive carries them as empty stubs.
- The editor's publisher keeps `.server.cll` out of the Workshop item. Server code also runs only from a local project, so operators host from the bundle, which contains the full source.
- One `darkrp_next.sbproj` serves both: there's no separate server project. A second `.sbproj` would only be needed if the public package had to come from a tree without server source at all.

## Open items

- The Steam items are `zsg.darkrp_next` and `zsg.darkrp_next_dev`; the repository's packages are `local.*`. See [Hosting.md](Hosting.md#what-players-download).
- `sbox-server` doesn't compile resources. The bundle and package scripts take compiled `*_c` files from this checkout's `Assets` (`-CompiledAssets` to change it) and fail on a required one that is missing. Open the project in the editor and let it finish compiling first. No check can tell that a source was saved again after its compile.
- The publisher ships every shader source it finds in `Assets`. A publish folder must hold `.shader_c` only; `Get-PackageLeaks` (`ReleaseRules.ps1`) checks a file list.
- `AlderYardReader.csx` needs the operator-compiled `CityExamples` adapter: it fails on a stock clean client by design, and the dry run checks it with the adapter compiled in.
- A real Workshop install on a second clean client waits for a release decision.

## Lobby policy

Sandbox's `GameManager` would create a public 32-player lobby that survives the host leaving. `Code/Roleplay/Modules/Hosting/DrnHostLobby.cs` makes DarkRP Next's own lobby before that (`OnHostPreInitialize`; no Sandbox change). A lobby counts as active at once, so Sandbox's is skipped. The plan:

- dedicated server: one lobby, destroyed when the host leaves;
- editor dev session in play mode: a private, hidden, one-player lobby;
- anything else: cancelled, so players can't host.

`Tools/Release/Test-HostingContract.ps1` pins all of it, plus `LaunchMode: DedicatedServerOnly` and `Networking.config`. It runs in every `Tools/PreReport.ps1`; `-SelfTest` checks 17 mutants.

## Building from a clone

The Sandbox files (at Sandbox's own paths, everything in `Code/`, `Editor/`, `Assets/` and `Localization/` that the lock names) and Buildkit's tool folders are not stored in this repository. After
cloning, one command fetches them at the locked commits, applies our hooks and runs the check:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Setup.ps1
```

- Sandbox: from <https://github.com/Facepunch/sbox-public> at the commit in `Tools/Sandbox/sandbox.lock`; images, sounds, fonts and models
  from the s&box install, else <https://artifacts.sbox.game> (Facepunch's public download).
- Buildkit's tools: `../buildkit` if it is there, else a clone of <https://github.com/ZSG-Studios/buildkit>, at the
  commit in `Tools/Sandbox/addons.lock`.

The lock must name commits those places have, so it takes public commits before a release. Git archives hold none
of the fetched files: `Tools/Sandbox/Copy-Module.ps1` adds them to every release and server stage (their asset files are then taken out of what we hand out: players and servers load them from their own s&box), and fails if a file is absent or
differs.

`Tools/Release/Test-AddonPackaging.ps1` fails if the `Resources` rules would leave any of them out of the published
package, or put a `.server.csx` in it. Server scripts stay with the operator bundle, which `Test-DedicatedBundle.ps1`
fills the same way.
