# Compiler warnings

Owner: QA (taken over from the retired Warnings role, 2026-12-18). Measured against the released Steam s&box with the two
compiles in `Tools/PreReport.ps1`, which now prints every warning's text:

- **Editor compile**: Tools/EditorCompile, i.e. Steam's Sandbox.Compiling, Sandbox.Razor and Sandbox.Generator. This is
  what the editor reports.
- **Analyzer build**: MSBuild with Microsoft's Razor SDK, Sandbox.Generator as an analyzer and
  `GenerateDocumentationFile=true` (Tools/AnalyzerBuild). Unlike the editor, it also reports the XML-doc warnings
  CS1573, CS1574 and CS0419, plus SB3000.

**Inherited Sandbox code is not counted (QA, 2026-12-18).** `Code/` outside `Code/Roleplay` is the unedited Sandbox core (CLAUDE.md a4681e4). Its warnings are printed as "inherited (Sandbox, not counted)" in the analyzer build and as "inherited warning" in the editor compile, and are left out of the counts. Reverting Warnings' 2ae4a5d brings back 6 CS1573, 1 CS1574, 1 CS0419 and 1 SB3000 there; those land in that list.

**A file moved during the build.** If another role moves or deletes a file while PreReport runs, MSBuild reports CS2001, and Microsoft's Razor generator then fails with hundreds of follow-on errors (GetRenderTreeChecksum, missing nested types). PreReport now shows only the CS2001 line and says to run again. This is what Server saw at 07:25.

## Current: main c496bb9 (2026-12-18, 04:12)

| Compile | f95d18e | 585442c | a33e325 | 585df7f | c496bb9 |
|---|---|---|---|---|---|
| Editor compile, client | 0 | 0 | 0 | 0 | 0 |
| Editor compile, server | failed (CS0103, DrnJoiningView) | 0 | failed (DrnEquipment, untracked) | 0 | 0 |
| Analyzer build, client | 4 | 3 | 3 | 4 | 0 + 1 expected |
| Analyzer build, server | 4 | 3 | failed (same) | 4 | 0 + 1 expected |

On c496bb9 the dlls are 7.9 MB (client) and 9.0 MB (server), so the analyzer build compiles real sources.

**How warnings count now (option B, chosen by the Coordinator).** PreReport lists a warning as "expected (Razor SDK
@ref)" instead of counting it only if all three hold: it is CS0649, it is in a `.razor` file, and that same file binds the
field with `@ref="<field>"`. Microsoft's Razor SDK doesn't see `@ref` assignments; Steam's Sandbox.Razor, which the
editor uses, does. Every other warning still counts, including CS0169, CS0649 in `.cs` files and CS0649 with no
matching `@ref`. QA landed the filter in 02a7a9c, together with a guard that fails the analyzer build if `darkrp_next.dll` is missing or under 1 MB, so an empty build can no longer pass.

| Code | File:line | Owner | Status |
|---|---|---|---|
| CS0649 | Code/Roleplay/Client/Interface/Startup/DrnIntro.razor:101 `nextButton` | Addons | Expected (`@ref`), leave |

Theme silenced its three (`DrnSearch.entry`, `DrnThemeGallery.closeButton`, `DrnTile.textureBox`) in dfee50a by
initialising the fields to `= null`, a source change. The PreReport filter would have covered them anyway.

The floor is therefore 0 counted warnings on every compile. There are none in inherited code (`Code/` outside
`Code/Roleplay`).

**Races with in-progress saves.** PreReport reads the shared working tree, so a file saved mid-build can produce a false
warning or error. At 04:07 the editor compile reported CS0649 on `GameManager.DevProfile.RoleChange`/`NextRequest`
(Server, uncommitted): the untracked `GameManager.DevSession.Jobs.cs`, which assigns both, was written during the
build. At 04:11 the analyzer build reported CS0103 `refused` in `Loadouts/DrnEquipment.razor` (Client UI, uncommitted),
saved at 04:11:11 with the field. Both were gone on re-run or had their cause already fixed in the file. Re-run once
before messaging an owner about a working-tree warning.

### Earlier rechecks

| Compile | f95d18e | 585442c | a33e325 | 585df7f |
|---|---|---|---|---|
| Editor compile, client | 0 | 0 | 0 | 0 |
| Editor compile, server | failed (CS0103, DrnJoiningView) | 0 | failed (DrnEquipment, untracked) | 0 |
| Analyzer build, client | 4 | 3 | 3 | 4 |
| Analyzer build, server | 4 | 3 | failed (same) | 4 |

On 585df7f the fourth warning was Theme's then-uncommitted `DrnTile.razor:45 textureBox`.
`DrnThemeGallery.mainTabs` (CS0169) is gone: Theme removed the unused field (e2c281a).

Rechecked on a33e325 (21:15) with `Tools/PreReport.ps1 -Role warnings`: still 3 warnings per side, the same three, and
the client dll is 7.9 MB again. Between QA's csproj edit and its PreReport update (a33e325, which now requires `-Role`),
PreReport had reported "0 errors, 0 warnings" while compiling no sources (a 4 KB dll). The 585442c counts above were
therefore taken with the committed csproj. If a PreReport run ever shows 0 warnings, check the dll size before you trust it.

On a33e325 the server side failed on an untracked, in-progress Client UI file, not on a warning:
`Loadouts/DrnEquipment.razor` calls `Subscribe`/`Unsubscribe` and `GameManager.EquipmentReply`, which is `#if !SERVER`
(CS0103 and CS0117). Client UI was told; the committed version (8c83e21) compiles.

### Editor log warnings (not compiler warnings)

From the newest `sbox-dev.log` (20:46–20:51). That session ran the old `drn-shaders-d46dac` worktree, not this folder,
so recheck on main after the next editor run. "Content local.darkrp_next: 0 failed" was reported, so none of these stop
the build.

| Warning | Count | Cause | Owner |
|---|---|---|---|
| `Skeleton source art unavailable, skipping compile: weapons/<w>/v_<w>.fbx`, then `<w>.skel: compile failed`, every `<w>/animations/*.anim: describe failed`, `Couldn't load compiled skeleton` and `Error loading resource file "...anim_c" (File not found)` from each `*.ag` | 10 skeletons (usp, toolgun, shotgun, physgun, mp5, m4a1, magnum/revolver, crowbar, colt1911, fists/first_person arms); about 250 lines | The `v_*.fbx` sources are not in the repo, so the skeletons and animations never build. Ship the compiled `.skel_c`/`.anim_c` or the source FBX | Assets |
| `<shader> compiled, but doesn't load here: Resource header version 9, expected 12` | `hud_composite`, `hud_glow`, `hud_icon` | Stale tracked `.shader_c`; commit the editor's fresh compile (see the Shaders note) | HUD |
| Same | `tv_crt_screen`, `physgun_screen`, `toolgun_screen` | Same | Shaders: fixed in 366a0e3 (editor compiles committed) |
| Same | `postprocess/comicprint` (earlier logs) | Same | Shaders |
| `bark.shader: compiled surface is missing. Rebuild its shader_c.` | 1 | Not a tracked file in this repo; likely engine or cloud content | Shaders to confirm |
| `rope_{color,normal,rough}.png` unreadable, 3 `.generated.vtex` failed, `entities/trails/line_rope.vmat` blocked | 1 each | Only in that worktree: main has `line_rope.vmat_c` but no `line_rope.vmat` or rope PNGs | Assets (recheck on main) |
| `Error loading resource file "tool.decal_c"` / `"asset.decal_c"` from `tools/decals/DecalTool.lang` and `defs/DecalTitles.lang` | 2 | Localization strings read as resource references | Assets |
| `Error loading ... eyebrows_bushy.vmdl_c` from `scenes/npc_testing.scene` | 1 | Test scene points at a missing model | Assets |
| `Leaving out N assets outside the publish roots ... Put assets loaded from code in Resources` | 1 | Inherited Sandbox entities (camera, emitter, balloon…) not under the publish roots. Only matters for publishing | Coordinator (decide; publishing is out of scope now) |
| `NullStaticReferences: force-clearing readonly field` (TileBoundsGrid, PreviewMaterial, ModelLoader, DepthOfField, Bloom) | 8 | Engine and editor types, not in this repo | Engine, none |
| `quality profile ... sets unknown convar` (`volume_fog_*`, `r_texture_stream_max_resolution`) | 4 | Engine render-quality profiles | Engine, none |
| `NativeResourceCache: Resource still alive during shutdown` (`materials/gizmo/sprite.vmat`), `Stall detected`, slow frames | few | Engine and editor | Engine, none |

## History: main 3300fcf → branch claude/drn-warnings-254b13 (merged)

How it was measured then: PreReport printed only counts, and the analyzer log was UTF-16. Both are fixed now (79aee3c).

### Counts

| Compile | Before (main 3300fcf) | After (branch claude/drn-warnings-254b13) |
|---|---|---|
| Editor compile, client | 0 | 0 |
| Editor compile, server | 4 | 0 |
| Analyzer build, client | 20 | 3 |
| Analyzer build, server | 24 | 3 |

The 3 that remain come from the tooling and cannot be fixed in source (see below).

### Every warning on main 3300fcf

Line numbers are from the analyzer build and match the source. The editor compile reports the four DrnPlayerSettings
fields at lines 39, 41, 43 and 45, which are positions in the code Sandbox.Generator rewrote, not in the source file.

| Code | File:line | Message | Compile | Owner | Status |
|---|---|---|---|---|---|
| CS1574 | Code/Game/Target.cs:18 | cref `Npc` could not be resolved | analyzer, both | Warnings (inherited) | Fixed: cref is `BaseNpc`, the type `IsNpc` checks |
| CS0419 | Code/Player/Player.cs:162 | Ambiguous cref `ClientInput.GetAnalog` (two overloads) | analyzer, both | Warnings (inherited) | Fixed: `ClientInput.GetAnalog()`, the public overload |
| CS1573 ×4 | Code/UI/Widgets/UIActionProperty.cs:24 | `icon`, `action`, `separator`, `sameLine` have no param tag | analyzer, both | Warnings (inherited) | Fixed: param tags added |
| CS1573 ×2 | Code/Vehicles/INpcDrivable.cs:28 | `handbrake`, `boost` have no param tag | analyzer, both | Warnings (inherited) | Fixed: param tags added |
| SB3000 | Code/Weapons/ToolGun/EntityPlacementTool.cs:6 | Static members in generic types are not processed during hotloads; mark with `[SkipHotload]` | analyzer, both | Warnings (inherited) | Fixed: `[SkipHotload]` on the constant `IgnoreCollision` array, as the analyzer asks. The array never changes, so skipping it on hotload loses nothing |
| CS1573 ×8 | Code/Roleplay/Configuration/Preferences/DrnControls.Model.cs:50-51 | Record `DrnControlDefinition`: only `Console` has a param tag | analyzer, both | Settings | Fixed: param tags for the other 8 (no open branch touches the file) |
| CS0169 | Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.cs:33 | `account` is never used | editor + analyzer, server | Settings | Fixed |
| CS0169 | Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.cs:34 | `saved` is never used | editor + analyzer, server | Settings | Fixed |
| CS0169 | Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.cs:35 | `observed` is never used | editor + analyzer, server | Settings | Fixed |
| CS0649 | Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.cs:36 | `unreadable` is never assigned | editor + analyzer, server | Settings | Fixed: the four saved-record fields are now `#if !SERVER`, like every method that uses them. `NeedsRepair` is `false` on the server, as before: `Load()` already returned null there |
| CS0649 | Code/Roleplay/Client/Interface/Theme/DrnSearch.razor:17 | `entry` is never assigned | analyzer only, both | Theme | Tooling, not fixable in source (below) |
| CS0169 | Code/Roleplay/Client/Interface/Theme/DrnThemeGallery.razor:88 | `mainTabs` is never used | analyzer only, both | Theme | Tooling (below) |
| CS0649 | Code/Roleplay/Client/Interface/Theme/DrnThemeGallery.razor:89 | `closeButton` is never assigned | analyzer only, both | Theme | Tooling (below) |

## Warnings that come from the tooling

**CS0649/CS0169 on `@ref` fields (DrnSearch, DrnThemeGallery), analyzer build only.** s&box `@ref` targets Panels,
not Blazor `IComponent`s. Microsoft's Razor SDK does not recognise that and emits `@ref` as an ordinary string parameter:
`__builder.AddComponentParameter(6, "@ref", "entry")` in `DrnSearch_razor.g.cs`. The field is never written, so Roslyn
warns. Steam's Sandbox.Razor, which the editor uses, does assign the field, and the editor compile reports none of the three.
The project's other `@ref` fields (about 1,700 `.razor` lines use `@ref`) don't warn because code-behind also reads or writes them. Changing
the source to silence the analyzer build would hide a real "unused" signal from the editor, so leave these as they are.
One note for Theme: `DrnThemeGallery.mainTabs` is assigned by `@ref` but never read anywhere. If no focus-restore use is
planned for it, removing the `@ref` and the field is a real cleanup.

No warning came from the engine itself or from Sandbox.Generator's output.

## Not compiler warnings, but found while checking

- `Tools/PreReport.ps1 -Tests` in Windows PowerShell 5.1 stops at the Client suite with `NativeCommandError`. `dotnet`
  writes to stderr, `*>` captures that stderr while `$ErrorActionPreference = 'Stop'`, and 5.1 treats it as a terminating
  error. The editor compile and the analyzer build are unaffected. (QA)
- The Client suite does not build on main: `Code/Roleplay/Client/CityOverlay.cs(208)` uses `DrnDevSession` (f245cb2), but
  `ServerTests/Client/Client.csproj` does not compile `Code/Roleplay/Core/Shared/DrnDevSession.cs`. (QA)
- The ServerTests projects have warnings of their own, for example CS0649 on `DrnPreferences.hotbarOpen` in the generated
  `Preferences.g.cs` and on `JobPicker` fields. They come from the source-extract harness, are test-only and are not counted
  above. (QA)
