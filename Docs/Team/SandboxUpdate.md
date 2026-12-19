# Updating Sandbox from upstream

Owner: Sandbox Core. Background and the layering decision: [Architecture.md, "Sandbox core layer"](../Architecture.md#sandbox-core-layer).

Sandbox (everything in `Code/`, `Editor/`, `Assets/` and `Localization/` that `Tools/SandboxCore/upstream.manifest` lists) is a byte-for-byte copy of the Sandbox addon in the released Steam s&box, `C:/Program Files (x86)/Steam/steamapps/common/sbox/addons/sandbox`. Steam updates that copy with the engine. Nobody edits it by hand; DarkRP Next changes behaviour only from `Code/Roleplay`, plus the small hook patches listed under [Patches](#patches), which the update script re-applies.

## The one command

After Steam updates s&box:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Update-Sandbox.ps1 -Mode Apply
```

It runs these steps and stops at the first failure:

1. **Already current?** If the installed package hash (`addons/sandbox/.bin/package.facepunch.sandbox.sha256`) is the one the manifest records, it says so and does nothing. `-Force` re-runs anyway.
2. **Check:** the Sandbox files must match the manifest and have no uncommitted changes. Otherwise someone edited Sandbox: find and move that edit first.
3. **Probe** (outside the repository): compiles the new upstream `Code/` plus our `Code/Roleplay` with the engine's compiler in `%TEMP%/drn-sandboxcore/sandbox-probe`. If it fails, the tree is untouched. Send each error to the role that owns the Roleplay file (role table in `CLAUDE.md`), wait for their fixes, then run Apply again.
4. **Update:** copies every upstream file verbatim, deletes only files that upstream itself removed, and rewrites the manifest. It never deletes a file upstream still ships.
5. **Strays:** a file in `Code/` or `Editor/` outside `Code/Roleplay` that upstream doesn't have stops the run. Its owner moves it into `Code/Roleplay`.
6. **PreReport -Tests:** both editor compiles, the analyzer build, the Sandbox Check and every ServerTests suite.
7. **Commit:** exactly the Sandbox paths that changed plus the manifest, by path (`git add`/`git commit --pathspec-from-file`, literal pathspecs). Nothing else in the shared index is committed. If the index is locked, it waits and retries; it never deletes the lock.

If anything fails after step 4, Apply puts exactly the Sandbox paths it touched back to HEAD (restores changed files, removes files it added) and touches nothing else. `-NoCommit` stops after step 6 and leaves the update uncommitted for review.

Afterwards: tell the Coordinator and every role that Sandbox was updated (commit id, package hash). Editor checks use committed HEAD (`Tools/EditorSnapshot.ps1`), so they pick it up on their next turn.

**When:** after every Steam s&box update, the same day (ruling, PauseReports). Nobody needs to watch Steam: every role's PreReport runs `Check`, and its `[sandbox]` line ends with `WARNING: Steam has a newer Sandbox upstream (package …, manifest …)` once the installed package differs from the manifest. Whoever sees it tells Sandbox Core. `ServerTests/SandboxCore` pins this warning (R-69): a stamp equal to the manifest raises none, a different one puts it on the `[sandbox] … edited` line PreReport shows, and Check still passes.

Run it in the background: Probe and PreReport take several minutes.

## Other modes

| Mode | Changes the tree | Use |
|---|---|---|
| `Check` (default) | no | Gate in PreReport: fails on any edited or missing Sandbox file, or a file added to the Sandbox code area; warns (without failing) when Steam has a newer Sandbox package than the manifest. |
| `Drift` | no | Lists how the repository differs from the installed Steam upstream right now. |
| `Probe` | no | Step 3 alone: will Roleplay compile on the installed upstream? |
| `Manifest` | manifest only | Rewrites the manifest from the installed upstream. |
| `Update` | yes | Step 4 alone, no tests and no commit. |

## What is mirrored

Every file under upstream `Code/`, `Editor/`, `Assets/` and `Localization/`, except:
- what the repository's `.gitignore` ignores, as git itself decides (`git check-ignore`). Compiled `*_c` files are ignored, so they are mirrored only where `.gitignore` has an exception: the weapon animation clips and skeletons, and the buggy vehicle model, materials and textures, which upstream ships only compiled;
- `*.shader_c` (Shaders role; the editor rewrites them);
- project files (`*.csproj`, `obj/`, `bin/`, `.sbproj`).

To start mirroring another compiled-only upstream file, add a `!path` exception to `.gitignore`, then run `-Mode Apply -Force` (or `-Mode Update` plus PreReport and a path commit).

Not Sandbox, and never touched by the script: `Code/Roleplay`, our scenes (`drn_*.scene`), `ProjectSettings/` (our deliberate settings: GameSettings limits, `DestroyLobbyWhenHostLeaves`), `drn_*` localization files and our own assets.

## Extension points we use instead of edits

Upstream Sandbox offers these. Use them from `Code/Roleplay`:

| Need | Upstream hook |
|---|---|
| Veto or follow a spawn (props, entities, mounts, dupes) | `Global.ISpawnEvents.OnSpawn` (cancellable) / `OnPostSpawn` |
| Veto or follow a tool action | `IToolActionEvents.OnToolAction` (cancellable) / `OnPostToolAction` |
| Tool selection on a target | `IToolgunEvent.OnToolgunSelect` |
| Physgun and carry grabs | `IPhysgunEvent`, `ICarryEvent`, the `physgun_disabled` tag |
| Player spawn, death, loadout | `Global.IPlayerEvents` (`OnPlayerLoadout` sets the starting loadout) |
| Joins and leaves | `Global.IConnectionEvents` |
| Admin actions, cleanup, undo, saves | `IAdminEvents`, `ICleanupEvents`, `IUndoEvents`, `Global.ISaveEvents` |
| Vehicle and seat control, explosions | `IControlEvents`, `IExplosionEvents` |
| Weapon world models | `BaseSandboxWeapon.IEvent` |
| HUD and inspector menu bar | `IHudEvents`, `IMenuBarEvent`, `[ContextMenu]` providers |
| Permissions and server rules | `Permissions.Has/Allows`; convars `sandbox.allow.builder`, `sandbox.limit.*`, `sandbox.ownership.checks` |
| Who may act on a prop (grant only) | `IOwnableAccessEvents.OnAccessDenied` (patch 0001) |
| The host's startup lobby (replace or cancel) | `IHostLobbyEvents.OnCreatingLobby` (patch 0002) |
| Refuse a duplicator copy from the world | `IDuplicatorCopyEvents.OnCopying` (patch 0003) |
| Refuse a signal link, unlink or port clear (with a reason) | `ISignalWiringEvents.OnWiring` (patch 0004) |
| Our own state on Sandbox types | partial `GameManager`, `Player`, `PlayerData` in our own files (same assembly) |
| Who hears a player's voice (staff mutes) | partial `SandboxVoice` in our own file overriding the engine's `protected virtual` `Voice.ShouldHearVoice(Connection)` (listener side) and `Voice.ExcludeFilter()` (speaker side); upstream `SandboxVoice.cs` is an empty partial, so no patch. If upstream ever adds its own override, `Probe` fails to compile and Apply stops before writing |
| Sandbox UI players must not see | our own scenes don't mount it; where the inherited player prefab carries a piece (nameplate, damage arrows), a DarkRP `GameObjectSystem` disables it at `StartUpdate` and adds ours (e.g. `DrnNameplateMount`) |
| Sandbox input actions we don't want | clear the action at `StartUpdate` before upstream reads it (`DrnPhotoModeBlock`) |

## Sandbox world saves and player profiles (H1-10)

**Seam:** Sandbox's `SaveSystem` (`Code/Save/SaveSystem.cs`, `internal`) saves the scene as a diff against its scene files and, on load, replaces every root object except the map and objects flagged `DontDestroyOnLoad` or `NotSaved`. It raises `Global.ISaveEvents` on the host: `BeforeSave`, `AfterSave`, `BeforeLoad`, `AfterLoad`. That event is the seam for anything DarkRP Next must do around a world save or load.

**What a load can and can't touch (read 2026-12-18, upstream 0e47577d):**
- Player profiles, balances, inventories and journals are files on the server (`Core/Server/Accounts/LocalStore.Server.cs`, `DrnRevisionStore`), not scene objects, so a save or load never reads or writes them.
- `PlayerData` objects (`PlayerInfo - <name>`, created by `GameManager.CreatePlayerInfo` without `NotSaved`) are in the save. On a load they come back as saved, including DarkRP Next's synced public copies on them (`PublicJobId/Title`, `PublicBusinessName/Role`, appearance) and Sandbox's kills and deaths. These are display copies; the files stay authoritative, but the copies would show save-time values until republished.
- Sandbox's `PlayerLoadout` stores loadouts in the save's metadata (`Loadout_<steamid>`).

**Reachable today?** No. `SaveSystem` is `internal`; its only callers are Sandbox's spawn-menu save UI (`UI/SpawnMenu/SaveMenu.razor`, `Saves/SavesPage.cs`) and workshop browser, which DarkRP Next doesn't mount ("Only DarkRP Next UI"); there's no save or load console command.

**Rows:** Server: if world saves are ever offered (e.g. staff map management), republish every `PlayerData` public copy from the profile files in `Global.ISaveEvents.AfterLoad`, and never restore a profile from a save. QA can pin now: (1) no code outside `Code/Save` and Sandbox's unmounted save UI calls `SaveSystem.Save`/`Load`/`LoadWorkshop`; (2) the profile stores write only under the server data folder, never into scene objects; (3) once Server's `AfterLoad` handler exists, a load restores no public copy older than the profile.

**Pinned (Sandbox Core, `ServerTests/SandboxCore/SaveRoutes.cs`):** pin (1) runs in the SandboxCore suite. Outside `Code/Save`, only `PlayerLoadout.cs` (metadata), `SandboxWorkshop.cs` (version filter) and Sandbox's unmounted save UI (`SaveMenu.razor`, `SavesPage.cs`, `WorkshopBrowser.razor`) name `SaveSystem`. A new Sandbox caller after an upstream update fails until it is reviewed. `Code/Roleplay` names neither `SaveSystem` nor that UI. Pins (2) and (3) stay with QA and Server.

## Patches

User decision (CLAUDE.md, "Sandbox patch hooks", 2026-12-18): when DarkRP Next needs an extension point Sandbox lacks, Sandbox Core adds it as a small patch in `Tools/SandboxCore/patches/`. A patch only adds a hook; with no listener, Sandbox behaves exactly as upstream. Any edit outside a listed patch is still forbidden.

**How the tooling treats them:**
- Patches apply in file-name order (`0001-…`, `0002-…`), with `git apply`.
- `-Mode Check` / `Drift`: a patched file passes only if removing exactly the listed patches gives back the upstream bytes. An edit outside a patch, an edit inside a patched hunk, a listed patch that isn't applied, or a patched file whose patch isn't listed all fail. The manifest keeps describing pure upstream.
- `-Mode Update` (and so `Apply`) applies the patches to a copy of the new upstream first. If one no longer applies, it stops with the tree untouched; rework the patch against the new upstream, then run again.
- `-Mode Probe` compiles our code on upstream plus the patches.
- `ServerTests/SandboxCore` tests every patch and the Check rules above; add a scenario and its mutants there with each new patch.

**Adding or changing a patch (Sandbox Core only):** edit the Sandbox file, then `git diff --no-color --full-index -- <file> > Tools/SandboxCore/patches/NNNN-name.patch` (keep the file's CRLF line endings), run Check, PreReport `-Tests`, add an entry below with its tests, and commit the patch, the file and this doc by path. If several patches touch one file, generate each against the previous one.

### 0001-ownable-access-hook.patch (`Code/Components/Ownable.cs`)

**Adds:** `IOwnableAccessEvents.OnAccessDenied( OwnableAccessEvent e )` with `Caller`, `Target` (the Ownable's GameObject), `Owner`, `Granted` and `Grant()`. `Ownable.CallerHasAccess` raises it only when its own rule refused: ownership checks are on, an owner is set, it isn't the caller, and the caller isn't an admin. It runs only on the host; on clients and with no listener the answer is Sandbox's unchanged "no".

**Why:** friends, parties, shares, trusted builders and business staff must be able to use the tool gun and inspector on props they were granted (Protection, 2026-12-18). About 25 Sandbox host RPCs end in `HasAccess`: tools via `ToolMode.CanTarget`, the inspector (`GameManager.ContextMenu.cs`), component, material and body-group edits (`GameManager.cs`), wiring (`Signals/SignalSystem.*`). None of them fires an event that can allow. The physgun doesn't use ownership: grabs are vetoed through `IPhysgunEvent`, which Protection already controls.

**Rejected alternatives (no existing seam can grant):** the tool action event can only cancel and runs after `CanTarget`; `Ownable` is sealed and `HasAccess` is static; admin is a global engine permission, not per object; the engine has no public filter for incoming RPCs; ownership checks off would leave the inspector, component and wiring RPCs open to any client; lending `Ownable.Owner` per action races RPC order and moves spawn-limit counts.

**Guarantees:** widen only (it runs after Sandbox refused, and a grant can't be taken back, since `Granted` has no public setter); host only; the host and player-object branches of `HasAccess` come before it, so it can never open another player's own objects; no listener → no change.

**Not included:** a `Source` (which tool asked). `ToolMode.CanTarget` is static and `BuilderTool` calls it from a static method, so naming the tool would mean patching three files. A listener can read the caller's selected tool on the host if it needs one.

**Our side:** Protection's host `GameObjectSystem` `DrnAccessGrants` (`Modules/BuildAccess/Server`) calls `e.Grant()` when `PropProtection.GrantsAccess( caller, target, held tool )` passes. City objects stay locked: their owner is the host connection and the city never grants.

**Routes (U6-29 / D-55):** every Sandbox ownership refusal reaches the hook, so no second patch is needed. Sandbox refuses on ownership in exactly one place, `OwnableExtensions.HasAccess`, which ends in `CallerHasAccess`, so the hook runs after every refusal. Every host RPC that acts on a named object either calls it or has no ownership check at all:
- **Through `HasAccess`, directly or via a helper:**
  - the inspector's actions (delete, break, ignite, extinguish, collisions, axis locks, breakable);
  - body and material groups, material overrides and property edits (via `CanEditComponent`);
  - signal wiring;
  - the face poser;
  - every targeting tool, through `ToolMode.CanTarget`: constraints, weld, colour, material, remover, trail, hoverball;
  - every placement tool, through `EntityPlacementTool.ShouldPlace` → `CanTarget`: balloon, button, emitter, light, thruster, wheel;
  - the builder's weld-to (via `CanWeld` → `CanTarget`).
- **No ownership check upstream, so nothing for the hook to widen:**
  - the physgun grab, freeze, unfreeze and launch only ask `IPhysgunEvent` and tags;
  - hand carry and throw ask `ICarryEvent`;
  - use paths (NPC follow, buttons) and prop driving check only permissions;
  - the duplicator's copy (`MakeCopy`) copies whatever it is pointed at.

  Protection decides these from our own components, e.g. `DrnPropGuard` on `IPhysgunEvent`. The dupe copy has no ownership refusal upstream either; patch 0003 adds a host veto there (`IDuplicatorCopyEvents`), which Protection uses.
- **Client-side limit:** `PipSignalWire.CanEdit` asks `HasAccess( Connection.Local )` on the client, where the hook never runs. A player granted access can still wire on the host, but the client UI hides the wire editor from them.

`ServerTests/SandboxCore/AccessRoutes.cs` pins this table. It fails on:
- a new host RPC on a named object;
- a guard that disappears;
- an ownership check that appears outside `HasAccess`;
- a direct `CallerHasAccess` call.

Re-classify after each upstream update.

**Tests:** `ServerTests/SandboxCore` (Sandbox Core; runs in PreReport -Tests, compiles the real patched file with the engine's Roslyn and requires every listed mutant to be caught). It covers: the patch applies cleanly to the upstream file and Check passes; with no listener, a non-owner, non-admin caller is still refused; a listener's grant allows it; a second listener can't revoke a grant (`Granted` can't be set back); on a client (`Networking.IsHost` false) nothing is raised and the answer stays "no"; the owner, admins, the host, ownership checks off and player objects behave exactly as upstream; `HasAccess` reaches the owner rule and hook (mutant); the route table above holds, and five route mutants are caught: the remover skips `CanTarget`, `CanTarget` skips `HasAccess`, the physgun and the dupe copy grow their own owner checks, and the inspector calls `CallerHasAccess` directly.

**Upstream:** if Facepunch ever ships an equivalent hook, drop this patch and move Protection's listener to it.

### 0002-host-lobby-hook.patch (`Code/GameLoop/GameManager.cs`)

**Adds:** `IHostLobbyEvents.OnCreatingLobby( HostLobbyEvent e )`, raised in `GameManager`'s `ISceneStartup.OnHostInitialize` just before Sandbox creates its default lobby. `e.Config` starts as Sandbox's lobby (public, 32 players, named "Sandbox", kept when the host leaves); a listener may replace it, or call `e.Cancel()` so Sandbox creates none. Sandbox creates `e.Config` only if not cancelled and no lobby exists yet (a listener may have opened its own).

**Why:** rows H1-02 and H1-05 (ruling 81c65c9). The upstream reset brought back Sandbox's public 32-player lobby that survives the host leaving, which breaks DarkRP Next's lobby policy: only the guarded startup lobby, no player hosting or migration. `OnHostInitialize` order between systems isn't defined, so our own `ISceneStartup` can't reliably run first; the lobby call itself has no event.

**Guarantees:** no listener → the same lobby as upstream, created at the same moment. Host only (it's in `OnHostInitialize`). A cancel can't be undone by another listener.

**Our side:** Platform & Release's `DrnHostLobby` (c97b1a0): on a dedicated server it sets `DestroyWhenHostLeaves = true`; in editor play with the dev session it supplies the private, hidden, one-player dev lobby; otherwise it cancels. `Tools/Release/Test-HostingContract.ps1` (in PreReport) pins this patch site, so **tell Platform & Release before reshaping patch 0002**, including when reworking it after an upstream update.

**Tests:** `ServerTests/SandboxCore` (same suite). It covers: the patch applies cleanly to the upstream file and Check passes; with no listener, the config passed to `CreateLobby` equals upstream's; a listener's replaced config is the one used; `Cancel()` means no `CreateLobby` call; with a lobby already active, nothing is created; the event fires once per host start.

### 0003-duplicator-copy-hook.patch (`Code/Weapons/ToolGun/Modes/Duplicator/DuplicatorTool.cs`)

**Adds:** in the host RPC `MakeCopy`, after upstream's own caller check and before the held copy is touched, a host-only event `IDuplicatorCopyEvents.OnCopying( DuplicatorCopyEvent e )`. The event carries:
- `Caller`;
- `Target` (the pointed-at object's root);
- `Objects` (every root the copy would take, from a separate `LinkedGameObjectBuilder` scan, players excluded);
- `Cancel()`.

A cancelled copy returns before anything else happens: nothing is cleared, copied, kept or sent.

**Why:** upstream's duplicator copies any object it is pointed at, without `HasAccess` and without `IToolActionEvents`, so nothing on our side could refuse copying another player's contraption (U6-29 / D-55 routes, Protection v2's request).

**Rejected alternatives:**
- Calling `CanTarget` in `MakeCopy` would change Sandbox behaviour on its own.
- Raising `IToolActionEvents` here would also reach Sandbox's own listeners (stats, limits) with an input they never saw before.
- A client-side check isn't authoritative.

**Guarantees:**
- No listener → exactly upstream.
- Host only.
- Upstream's caller check still runs first.
- A refusal can't be undone by another listener.
- The scan uses its own builder, so a refused additive copy keeps the selection the player already holds.

**Our side:** Protection's listener cancels when `PropProtection.Can( caller, root, PropAction.Duplicate )` fails (other players' props unless shared or granted, paid props, city fixtures) and sends refusal code 9 or 10.

**Tests:** `ServerTests/SandboxCore` (same suite; the real `MakeCopy` body and patch types in a stand-in tool). It covers:
- no listener behaves as upstream;
- a listener is asked once with the caller, the root and every joined root;
- `Cancel()` keeps and sends nothing, and leaves the held selection untouched (both additive and fresh copies);
- a later listener can't undo a refusal;
- a caller not holding the tool is refused by upstream before any event;
- the host is asked like anyone;
- no target and not-host raise nothing.

Six mutants are caught. The routes table lists `MakeCopy` under "no ownership check upstream", because the veto is ours.

**Upstream:** if Facepunch adds an ownership check or a copy event to `MakeCopy`, re-classify the route and drop or reshape this patch.

### 0004-signal-wiring-hook.patch (`Code/Signals/SignalSystem.Wiring.cs`)

**Adds:** a host-only event `ISignalWiringEvents.OnWiring( SignalWiringEvent e )`, raised through one helper, `WiringRefused`, in three places:
- `CreateLinkRpc`: once per link, `Connecting` true;
- `SetConnectionRpc`: once per call, `Connecting` equal to the request;
- `UnlinkOnHost`: once per wire, `Connecting` false. `ClearPort` unlinks through it, so a cleared port raises one event per wire it would remove.

Each is raised right after upstream's "both ends valid" check and before Sandbox's `HasAccess` checks. The event carries `Caller`, `Source` (the output's component), `Target` (the input's component), `Connecting`, `Cancelled` and `Cancel()`. A cancelled call returns at once: no wire, no link pair, no notice, no undo. In a cleared port, a refused wire stays and the others still go.

**Why:** U3-23 (wiring allowed, user decision through the Coordinator). Protection must refuse wiring on props the caller may not edit, city fixtures and links past the operator's `MaxWireLinks`, and tell the player why. Sandbox's `HasAccess` refuses silently, and patch 0001 can only grant.

**Rejected alternatives:**
- A refusal through patch 0001 can't carry a reason, and would refuse every other action on the prop.
- `IToolActionEvents` isn't raised by the wiring RPCs.
- A client-side check isn't authoritative.

**Guarantees:**
- No listener → exactly upstream.
- Host only.
- `HasAccess` still runs after a listener lets the call through, as the second line.
- A refusal can't be undone by another listener.

`ClearPort`'s own `HasAccess` on the clicked component still comes first, so a caller with no access to it gets upstream's silent refusal.

**Our side:** Protection's listener refuses when either end fails `PropProtection.Can( Edit )` (untracked ends fall back to Sandbox's rule), city fixtures for non-admins, and new links past `MaxWireLinks`, and sends a refusal code.

**Tests:** `ServerTests/SandboxCore` (same suite; the real four RPCs, the helper and the patch types in a stand-in `SignalSystem`). It covers:
- no listener behaves as upstream, and `HasAccess` still refuses on its own;
- a listener is asked once per link with the caller, both ends and `Connecting`;
- a refused link or set changes nothing and returns before `HasAccess`;
- the listener is asked even where `HasAccess` would refuse;
- set connects and disconnects with the right `Connecting`, and a refusal leaves the wire as it was;
- upstream's contraption rule still applies after the event;
- a cleared port asks once per wire, keeps refused wires and removes the rest;
- a later listener can't undo a refusal;
- an invalid end and not-host raise nothing;
- the host is asked like anyone.

Ten mutants are caught. The routes table keeps `ClearPort`, `CreateLinkRpc` and `SetConnectionRpc` under `HasAccess`.

**Upstream:** if Facepunch adds a wiring event, drop this patch and move Protection's listener to it.
