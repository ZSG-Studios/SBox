# Release

Hosting, packaging and release checks for DarkRP Next. Owner: Platform & Release. Nothing here publishes or uploads. Every script is local and writes only under `%TEMP%\drn-platform\`. Only `Start-LocalServer.ps1 -Start` starts a server: a hidden, private one on a disposable copy.

| Page or script | What it's for |
|---|---|
| [Hosting.md](Hosting.md) | Operator guide: bundle, configuration, starting `sbox-server`, day-to-day running |
| [StandaloneExport.md](StandaloneExport.md) | The standalone export milestone: requirements and blockers (no export made) |
| [LocalMultiplayer.md](LocalMultiplayer.md) | A real dedicated server and clients on one PC, with nothing published: steps, what works, open items |
| `Tools/Release/Test-ClientArtifact.ps1` | Builds the client like the publisher and fails on any server implementation in the `.dll` or `.cll`. `-Mutant -SelfTest` prove the scanner catches leaks |
| `Tools/Release/Test-DedicatedBundle.ps1` | Stages the operator bundle from `HEAD` and checks contents, privacy, release IDs, build, client artifact and the Ops install check. `-ReleaseId org.ident` once a public ID exists |
| `Tools/Release/Test-HostingContract.ps1` | The lobby policy and dedicated-only settings; part of PreReport |
| `Tools/StageDedicated.ps1` | Quick private snapshot of the working tree (game files only) with a SHA-256 manifest, into `%TEMP%\drn-platform\dedicated\`. `-ExpectedPackage org.ident` checks the game identity. Refuses if any file changes while copying, so on a busy shared checkout use `Test-DedicatedBundle.ps1`, which stages from `HEAD` |
| `Tools/Release/Invoke-PackageDryRun.ps1` | Lays out the public game package and every example addon package, and rebuilds the client archive alone as a clean client would, then compiles every public addon `.csx` against it. `-Evidence` writes [the report](../Team/evidence/platform/package-dryrun.md) |
| `Tools/Release/Start-LocalServer.ps1` | Stages `HEAD` as the disposable `local.drnlocalmp`, adds the editor's compiled resources, and with `-Start` runs a hidden `sbox-server` on loopback for local clients. `-Stop` stops it |

## How the server/client split works

- `*.Server.cs` files and `#if SERVER` blocks compile only on the dedicated server. The engine wraps each `*.Server.cs` in `#if SERVER`, and the publisher strips disabled text, so the client archive carries them as empty stubs.
- The editor's publisher keeps `.server.cll` out of the Workshop item. Server code also runs only from a local project, so operators host from the bundle, which contains the full source.
- One `darkrp_next.sbproj` serves both: there's no separate server project. A second `.sbproj` would only be needed if the public package had to come from a tree without server source at all.

## Open items

- Public release ID: all packages are `local.*`; choosing one is the user's decision.
- A dedicated start runs locally (LocalMultiplayer.md); clients joining it are not seen yet.
- `sbox-server` doesn't compile resources. `Test-DedicatedBundle.ps1` stages the editor's compiled `*_c` files and lists any resource without one in `UNCOMPILED.txt` (24 DarkRP Next ones on 2026-12-19, sent to Assets).
- `AlderYardReader.csx` needs the operator-compiled `CityExamples` adapter: it fails on a stock clean client by design, and the dry run checks it with the adapter compiled in.
- A real Workshop install on a second clean client waits for a release decision.

## Lobby policy

Sandbox's `GameManager` would create a public 32-player lobby that survives the host leaving. Sandbox Core's patch 0002 raises `IHostLobbyEvents.OnCreatingLobby` first, and DarkRP Next's only listener, `Code/Roleplay/Modules/Hosting/DrnHostLobby.cs`, applies the plan:

- dedicated server: one lobby, destroyed when the host leaves;
- editor dev session in play mode: a private, hidden, one-player lobby;
- anything else: cancelled, so players can't host.

`Tools/Release/Test-HostingContract.ps1` pins all of it, plus `LaunchMode: DedicatedServerOnly` and `Networking.config`. It runs in every `Tools/PreReport.ps1`; `-SelfTest` checks 16 mutants.
