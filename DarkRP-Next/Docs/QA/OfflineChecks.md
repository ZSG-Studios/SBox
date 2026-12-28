# Offline checks

How to build the game assembly and run the offline test suites under `ServerTests/`. Nothing here starts the game or the editor.

**Target engine (2026-12-21):** the local Facepunch master build. Set `FACEPUNCH_ENGINE` to its `game` folder in the process before building; `Tools/PreReport.ps1`, `Tools/EditorCompile` and `Tools/AnalyzerBuild` read it. Where this page says Steam, that is only the fallback when the variable is unset. A user-level `FACEPUNCH_ENGINE` that points at Steam overrides the fallback, so set it per process.

## The compile behind "0 errors": Tools/PreReport.ps1

Run it once per batch of fixes, not per fix or per role, from the repository root. `-Role` is required: your role name in lower case (`client`, `theme`, `hud`, `scoreboard`, `server`, `settings`, `addons`, `protection`, `qa`, `assets`, `shaders`, `warnings`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/PreReport.ps1 -Role <yourrole>
```

It works in Windows PowerShell 5.1 and PowerShell 7. It finds the .NET SDK in `%USERPROFILE%\.dotnet` when it isn't on `PATH`, and sets the guarded build environment itself. It reads the engine from the Steam s&box install and never changes it. It doesn't start the editor or the game, so it doesn't need the editor lock. All output goes under `.data_drn/`, or to `-OutputRoot`, so roles running it at the same time never share a build folder. It writes nothing into the repository: no `obj`, `bin` or project file in `Code/`. Without a valid `-Role` it stops at once with `PRE-REPORT FAILED`. For a change run only the changed module's suite; `-Tests` (every suite) is for the release. It runs two checks, client and server, and ends with `PRE-REPORT PASSED` (exit 0) or `PRE-REPORT FAILED: <steps>` (exit 1):

1. **Editor compile** (`Tools/EditorCompile`). This is the editor's own pipeline, so it's the check that matches the editor. It replaces Theme's standalone Razor check: every `.razor` file goes through Steam's `Sandbox.Razor`, the same `RazorProcessor` Theme's check used, and the summary line reports how many. Then the engine compiles the output together with the C#, runs `Sandbox.Generator` and the whitelist, and applies its diagnostic settings.
2. **Analyzer build** (`Tools/AnalyzerBuild`). This is MSBuild with Microsoft's Razor SDK and Steam's `Sandbox.Generator.dll` and `Sandbox.CodeUpgrader.dll` as analyzers. That's how an IDE builds the project, and how the client and server variants for `Tools/Check.ps1` are built. The tracked template replaces the editor-generated `Code/darkrp_next.csproj`, which goes stale after engine updates. It is built where it is, in `Tools/AnalyzerBuild`, and links the same sources from `Code/` (`DrnCode`) that the generated project picks up. It sets `ProjectDir` to `Code/`, because `Sandbox.Generator` names Razor components that have no `@namespace` after their folder under the project folder. The XML documentation and the generated sources are the same as from a project file inside `Code/`.

A role that changed `.razor` or `.cs` files reports "0 errors" only when both checks pass.

The console shows every error and every warning in full, one line each, followed by a summary line with the counts for each check. Warnings don't fail the check, but report any new ones from files you changed. The analyzer build lists one kind of warning separately, as `expected (Razor SDK @ref)`: a `CS0649` in a `.razor` file whose field that same file binds with `@ref`. Microsoft's Razor SDK doesn't see `@ref` assignments, but the editor's `Sandbox.Razor` does. Every other warning, including `CS0169` and `CS0649` in `.cs` files, counts as a warning. The analyzer build also fails if `darkrp_next.dll` is missing or under 1 MB, because a build that compiled no sources reports 0 errors and 0 warnings too. A failed suite shows the name of the check that failed. Every step writes a UTF-8 log under the output folder (`editor-compile.log`, `analyzer-<side>/build.log`, `test-<suite>.log`). The script never redirects tool output through PowerShell itself: in 5.1 that writes UTF-16 files and turns a tool's error output into script errors.

### Editor compile on its own

```powershell
dotnet run --project Tools/EditorCompile --artifacts-path .data_drn\build\qa\editor-compile -- --side both
```

It compiles `Code/` with the target engine's own compiler (`Sandbox.Compiling` in the Steam s&box `bin/managed`), set up the way the editor sets up a game project. That covers Razor through `Sandbox.Razor`, the `Sandbox.Generator` code generator, code access (whitelist) checks and the engine's diagnostic settings. `--side client` builds without `SERVER`, `--side server` adds `SERVER` as the dedicated server does, and `--side both` runs both. It prints every error with its file and line, then one summary line per side. It exits 1 if any side has errors. Add `--warnings` to list warnings too.

**Why the MSBuild builds aren't enough.** The game csproj (and `Tools/Check.ps1`) compiles Razor with Microsoft's Razor SDK and loads `Sandbox.Generator.dll` as a Roslyn analyzer. The editor does neither. It turns `.razor` into C# with `Sandbox.Razor` and runs `Sandbox.Generator` directly. On 9b5d071, against Steam's assemblies, the MSBuild build with the generator analyzer reported 0 errors. The editor compile reported 12 errors per side, all in `DrnThemeGallery` (`CS1061`, `CS8917`, `CS0029`), after four `ChildContent` collisions (`CS0108`). These are the errors the editor showed for Theme. The editor compile also reproduces HUD's `CS0182` in `DrnPlayerHud.razor.cs` on 5f25f09. Errors in Razor components point at generated files named `_gen_<Component>.razor_<hash>.cs`. The component name tells you which `.razor` file to look at.

Set `-p:SboxGame=<s&box install folder>` if s&box is not at `C:/Program Files (x86)/Steam/steamapps/common/sbox`. The tool reads the engine assemblies from there at run time and never copies or modifies them. It doesn't start the editor or the game, so it doesn't need the editor lock.

## Requirements

| Need | Why | Notes |
|---|---|---|
| .NET SDK 11 | Every suite targets `net11.0` | On this PC the SDK is in the user profile only: put `%USERPROFILE%\.dotnet` first on `PATH` and set `DOTNET_ROOT` to it. `C:\Program Files\dotnet` has runtimes but no SDK. |
| PowerShell 7 (`pwsh`) | `Tools/Check.ps1` | Windows PowerShell 5.1 can't load `System.Reflection.Metadata` (marker checks) or the .NET 5+ APIs `-Full` uses. Check.ps1 now refuses to start under 5.1. |
| Node.js | `Tools/Check.ps1 -Full` only | Acceptance gaps, contract and dispatch tests. |
| `Code/darkrp_next.csproj` | Check.ps1 builds the game assembly from it | The editor generates it and it's gitignored, so a fresh worktree doesn't have it. See below. |
| Steam s&box assemblies | Target engine | `C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed`, read only. Don't use `Documents/S&Box/sbox-public`. |

### Game project in a worktree

Copy the main checkout's `Code/darkrp_next.csproj` into the worktree's `Code/`. Replace every relative engine path (`../../../../../../Program Files (x86)/Steam/steamapps/common/sbox`) with the absolute `C:/Program Files (x86)/Steam/steamapps/common/sbox`. If the file predates the engine's assembly split, also add `Reference` items for `bin/managed/Sandbox.Graphics.dll` and `bin/managed/Sandbox.UI.dll`. In XML, write any `&` in a path as `&amp;`. Check.ps1 overrides the output, intermediate and documentation paths, so the build writes only under `-OutputRoot`.

## Running

Set the guarded build environment first: `MSBUILDDISABLENODEREUSE=1`, `UseSharedCompilation=false`, `DOTNET_CLI_USE_MSBUILD_SERVER=0`. Check.ps1 sets these itself and takes a machine-wide mutex, so only one copy runs at a time.

```powershell
pwsh -NoProfile -File Tools/Check.ps1
```

Default mode builds the client and server variants of the game assembly with MSBuild. That build does not reproduce the editor's Razor and generator output, so run the editor compile above as well. It then checks which server and client symbols each variant exposes and runs every suite under `ServerTests/*/*.csproj`. `-Full` adds the PowerShell sub-checks, acceptance gaps and the Node contract tests, and verifies that no input changed during the run.

### Where the output goes

Every suite builds into `.data_drn/test/` (`ServerTests/Directory.Build.props`) and writes its temporary files to `.data_drn/tmp/` (`ServerTests/DataFolder.cs`). Check scripts dot-source `ServerTests/DataFolder.ps1`. `Tools/Test-All.ps1` runs every suite and script this way. `bin` and `obj` folders left beside suites from before are ignored.

### One suite at a time

Run from the **repository root**. Configuration reads `Docs/Configuration/*.json` relative to the working directory and fails anywhere else.

```powershell
# Temporary files go to .data_drn\tmp; without this line the .NET build still writes some to %TEMP%.
. .\ServerTests\DataFolder.ps1
dotnet run --project ServerTests/Gameplay/Gameplay.csproj
```

| Suite | Covers |
|---|---|
| Client | Razor/UI behaviour on engine doubles, English and French copy, source-text contracts |
| Configuration | Settings schema and example drift, needs, shop integration, Physics Safety config parse, bounds, schema/record match and source rules (`PhysicsSafetyChecks.cs`) |
| Gameplay | Accounts, payments, journals, salaries, ballots, hunger, hotbar layout codec and shortcut stock (`LoadoutChecks.cs`), equipment state, definitions, wire format and RPC order contracts (`EquipmentChecks.cs`), property purchase and release money and title seams, crash repair, races and the host checkpoint (`PropertyMarketChecks.cs`) |
| Property | Acquisition, continuity, provisioning |
| Protection | Prop protection, building policy, paste and copy limits, tools, the `__` engine key allowlist in pasted duplications, the reason recorded for each refused paste, burst and tool setting |
| BuildAccess | Live prefab-instance refusal and reviewed tool modes in `BuildingTools.LiveAllowed`, `DrnToolSettings` revalidation of tool properties and placement configurations, refusal reason codes, their 0.75 s throttle and delivery to the refused player |
| DevSession | The editor dev session stays off outside the editor: `DrnDevSession.Active` truth table, and source checks that no `*.Server.cs` file and no SERVER-compiled line uses a `Dev*` hook or handler, and that every handler checks `DevSessionFor( caller )` first |

Configuration and Protection have an optional `-p:EngineDir=<s&box install folder>` mode that builds against the real engine assemblies. That mode is currently stale (missing types in their file lists) and no script uses it. Without it they use doubles.

## Source-text checks

Many Client checks compare literal source text in `.razor` and `.cs` files. A harmless source edit, such as `Scene` becoming `this.Scene`, can fail one. Before treating such a failure as a defect, read the failing label and the source. If the behaviour is unchanged, QA updates the expected text.
