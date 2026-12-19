# Custody settings

## Manual custody checks

`Modules.Custody` defaults to `true`, including for older settings files that omit it. The dedicated host requires Custody, Characters and Moderation for both manual checks. The actor and target must be different accounts with current connections and ready profiles. Only the actor needs the matching [detain or release grant](ModerationRoles.md#custody-permissions). The switch grants no permission. No custody command or player movement is active.

To block manual checks, merge this fragment into `darkrp/settings.json` or the selected `darkrp/maps/<id>.json` in server data.

```json
{ "Modules": { "Custody": false } }
```

Run `rp_settings_preview`, review the change, then run `rp_settings_reload`. Confirm `Modules.Custody = disabled` in `rp_settings_status`. A map override takes precedence. Set the effective switch back to `true` to opt back in, or remove the override to inherit the operator value. Preview and reload again. A failed same-map reload keeps the previous state.

Disabling Custody preserves assignments and other module settings. Automatic expiry and recovery must remain independent of manual authority. Neither switch changes nor role edits start or extend timers.

## Offline placement preflight

**Current result — placement unverified.** Keep custody inactive. The checked-in launch scenes alone provide zero of the three required destinations. A mounted map may add descendants when loaded. Its contents, collision geometry and any live occupants cannot be inferred from the loader.

| Inspect | Checked-in result |
| --- | --- |
| [darkrp_next.sbproj](../../darkrp_next.sbproj) | DedicatedServerOnly, unrestricted map selection, map required. DefaultMap is `3834411495`. MapList contains `thieves.rpdowntown3t`. |
| [Assets/scenes/minimal.scene](../../Assets/scenes/minimal.scene) | Startup scene. Enabled `MapLoader` has one enabled `Sandbox.MapInstance`, `UseMapFromLaunch = true`, `MapName = thieves.rpdowntown3t` and no serialized children. |
| [Assets/scenes/system.scene](../../Assets/scenes/system.scene) | System scene. No additional launch instance, custody markers or public spawn. |

### Inspect serialized scenes offline

Run [Inspect-CustodyScene.ps1](Inspect-CustodyScene.ps1) from the project root in PowerShell 7 with [SceneInventory.Private.ps1](SceneInventory.Private.ps1) and [PolicyReaders.Private.ps1](PolicyReaders.Private.ps1) alongside it. Pass explicit local `.scene` files. Use ordinary files without links. Missing files, malformed hierarchies and unsupported file extensions stop the command before it publishes any reports.

```powershell
$files = './Assets/scenes/minimal.scene','./Assets/scenes/system.scene'
& ./Docs/Configuration/Inspect-CustodyScene.ps1 -Scene $files | Format-List
```

**Shipped output**, with local paths shortened and empty arrays shown as counts.

| Scene | EnabledLaunchRoots | Markers | PublicCandidates | Issues |
| --- | ---: | ---: | ---: | --- |
| `minimal.scene` | 1 | 0 | 0 | Missing Detention marker, Missing Release marker, Missing public SpawnPoint |
| `system.scene` | 0 | 0 | 0 | Missing enabled launch root |

Read each file separately. The system scene is a companion, so its empty inventory does not cancel the startup scene's root. In `minimal.scene`, `LaunchRoots` reports `Path=/[1]MapLoader`, `MapName=thieves.rpdowntown3t` and `Enabled=True`. That name is a serialized map reference. The empty `Children` array tells you only that this file embeds no descendants there. It does not tell you which map a host loaded or which markers a mounted map supplies.

- `LaunchRoots` lists serialized `Sandbox.MapInstance` components with `UseMapFromLaunch = true`, their authored map names and enabled state. With zero or multiple enabled roots the inspector records an issue and leaves the destination lists empty. Equal names do not resolve ambiguity.
- With one enabled root, `Markers` shows descendant object paths, point IDs and purposes. `Detention` and `Release` also accept serialized enum numbers 1 and 2 respectively. `PublicCandidates` lists descendant `Sandbox.SpawnPoint` paths and raw priority when present. Capture the command output without `Format-List` to examine the arrays in full.
- The inspector walks `GameObjects` and nested `Children` only. Array indices distinguish same-named objects. It treats omitted `Enabled` and `__enabled` flags as enabled and excludes explicitly disabled components and descendants of disabled objects. It flags root markers, invalid or repeated IDs, unknown purposes and multiple markers on a single object. Counts include suspect descendant entries, so read `Issues` as well.

These are authored objects only. The script never follows prefab or map references, resolves world transforms, validates the launch ID, tests clearance or chooses a fallback. Even an empty issue list says nothing about runtime readiness, movement or authorization. Continue with the checks below.

#### When all destinations disappear together

In a disposable `qa.city` scene, one launch root contained a shared parent with three children. With that parent enabled, the inspector listed `qa.cell` (Detention), `qa.exit` (Release) and one public spawn with serialized priority 3. `Issues` was empty. This confirms only that the authored inventory contains the three entries.

With only that parent disabled, `EnabledLaunchRoots` stayed at 1. Both destination arrays became empty and all three missing-destination messages appeared. Check the common ancestor’s `Enabled` flag before adding replacement points. If the root count instead drops to zero, check the launch object, its ancestors and its `MapInstance` first.

### Compare two authored scenes

From the project root, supply two explicit local copies to [Compare-CustodyScene.ps1](Compare-CustodyScene.ps1). Keep the custody inspector and both private helpers alongside it. Each file must have exactly one enabled launch root.

```powershell
$diff = & ./Docs/Configuration/Compare-CustodyScene.ps1 -Before ./before.scene -Candidate ./candidate.scene
$diff | Format-List Before, Candidate, BeforeIssues, CandidateIssues
$diff.Changes | Format-Table -Wrap
```

Read both issue lists even if `Changes` is empty. A comparison of `minimal.scene` with itself has no changes and the same three missing destinations on each side. Disabled descendants appear separately in the inspector’s `DisabledMarkers` and `DisabledPublicCandidates`. Disabling the shared parent in the example above produces three `Disabled` rows. Removing the components instead produces three `Missing` rows.

- Markers match by exact `PointId`. Changing `qa.cell` from Detention to Release gives `Changed`. Changing its ID gives `Missing` and `Added`. Movement under the same ID is invisible.
- Public spawns match by indexed object path. Renaming or reordering objects can produce a removal and addition. Compare raw priority and enabled state in the two columns. A newly added disabled entry reads `Added` with a disabled candidate.
- Repeated IDs or public paths on either side give `Ambiguous`, even for disabled entries. Inspect both inventories before drawing conclusions. The comparison checks neither map identity nor actual fallback selection, mounted assets, transforms or clearance.

### Check a candidate map without starting the game

1. **Identify the actual map.** Review the launch selection and the candidate map's authored hierarchy or a trusted export. Record the map identifier and revision. Both configured identifiers above have valid syntax. The [settings selector](../../Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs) uses the loaded launch instance's `MapName`. It cannot establish that the two identifiers refer to the same content. Check `darkrp/maps/3834411495.json` only for that numeric selection and `darkrp/maps/thieves.rpdowntown3t.json` only for that package selection. An absent override inherits operator settings.
2. **Reject invalid selection.** A missing or unloaded launch instance, scenery alone, or two loaded launch instances even with equal names cannot select a map. Reject an empty name, asset path, leading-zero numeric ID or invalid [package ID](README.md#map-selection-and-overrides). A changed map with invalid settings loses the active snapshot. A rejected same-map reload can retain older values. Validate both settings layers against the [settings schema](settings.schema.json) and check the three manual switches above.
3. **Inventory the launch root.** For each active descendant record its object path, component, purpose, ID, world position and rotation. Include public spawn priority. Exclude disabled objects, unrelated scene siblings and other maps. If external content or world transforms are unavailable, record the missing evidence and stop short of declaring the map ready.
4. **List each missing destination by component and purpose.** Require a `DarkRPNext.CustodyPointMarker` with `Purpose = Detention`, another with `Purpose = Release`, and a separate public `SpawnPoint`. None are serialized in the two scenes above. The [Harbor example](../Addons/CustodyPoints.md#local-harbor-fixture) calls these Hall (`harbor.hall`), Reception (`harbor.reception`) and Public square. Those names are examples. The fixture has no startup hook.
5. **Reject catalog errors.** The [catalog](../../Code/Roleplay/Extensions/CustodyPointCatalog.Server.cs) rejects active markers on the root, two on one object, repeated IDs even across purposes, `Unspecified` or unknown purposes, and invalid or nonfinite world poses. Use two dot-separated ID parts, each 1–32 characters beginning with a lowercase ASCII letter and continuing with lowercase ASCII letters, digits or underscores. An empty catalog can pass discovery but cannot admit anyone.
6. **Compare actual positions.** Flag coincident candidates and points vertically stacked above one floor. Distinct IDs, heights or headings can still yield the same grounded position. [Admission](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyPreflight.Server.cs) compares the selected release, public fallback and detention positions pairwise after grounding. A collision rejects the attempt even if a later candidate exists. Record every detention-to-exit distance and apply the clearance checks below.

### Evidence still needed on the dedicated host

Confirm one active loaded launch root in the active gameplay scene, the selected map ID and all three resolved positions. The floor trace runs from 4 units above each point to 32 below, ignores triggers, must start outside solid geometry and needs a floor normal Z of at least 0.7. Feet sit one unit above impact. The 32 × 32 × 72 player hull must clear a one-unit upward sweep and the occupancy check. Repeat with the release occupied, then both exits occupied. Verify the remote player's actual exit after ownership handoff before considering activation.

For [reconnect or forced spawn](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyLifecycle.Server.cs), an unexpired detention also needs a usable recovery destination more than 128 units from the grounded detention pose. Pending release selects a safe exit. Spawn selection alone cannot complete recovery.

## Launch map requirements

Use an active dedicated gameplay scene with exactly one active, loaded `MapInstance` that uses `UseMapFromLaunch`. A settings filename alone cannot select or validate scene objects.

1. Add a [custody marker](../Addons/CustodyPoints.md#map-setup) for each purpose on separate active descendants of the launch map root. Set world position and yaw on each child. Add **DarkRP Next → Custody Point Marker** and enable the component, object and ancestors. Set `PointId` and `Purpose` explicitly, for example `qa.cell` with `Detention` and `qa.exit` with `Release`. The [component](../../Code/Roleplay/Extensions/CustodyPointMarker.cs) defaults to an empty ID and `Unspecified` purpose. Give every active marker a unique canonical ID. Keep markers off the root. The host examines candidates in ordinal ID order.
2. Provide an independent active public `SpawnPoint` beneath the same root. The host searches public spawns by priority. A job spawn marker alone cannot provide this fallback.
3. Provide clear standing room above solid, sufficiently level ground at each location. The server [checks floor and player clearance](../../Code/Roleplay/Core/Server/GameManager.SpawnPlacement.Server.cs). Detention, release and fallback must resolve to three different positions. Changing only the facing direction cannot separate overlapping points.
4. Place both exits more than 128 units from **every active detention marker**, including cells that were not selected. Admission checks both the authored and grounded positions of the [release marker](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyLocation.Server.cs) and [public fallback](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyFallback.Server.cs) against each authored detention position. Then measure from the selected grounded detention feet to each grounded exit. Both distances must also exceed 128. Exactly 128 fails, even when the authored points passed. The two exits must have distinct grounded positions. They do not need 128 units between each other.
5. Keep the launch map and placements stable during admission. After selecting the release, then the public fallback, then detention, the server checks each step against the original scene, map instance, root, name and active map placements. Moving a marker or replacing even a same-position component at a checkpoint invalidates the attempt. Wait for the map to settle and retry the entire check.

[Recovery](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyExit.Server.cs) prefers a safe release marker, then the public fallback. If both are unavailable, recovery stays pending. A remote-owned proxy also leaves recovery pending. These internal checks do not establish successful movement on a live server. Gameplay remains disconnected pending independent confirmation of safe exit.

## Duration policy

The separate duration file has no runtime command or startup hook. The main settings preview and reload commands do not read it.

## Review the proposed duration

Keep the optional file at `darkrp/custody-policy.json` under server `FileSystem.Data`. Start with the [120-second example](custody-policy.example.json) and check it against the [schema](custody-policy.schema.json). The operator chooses a single duration for future requests. There is no player-supplied duration or per-map override in this policy.

| Field | Default | Accepted values |
| --- | ---: | --- |
| `DurationSeconds` | 120 seconds | Whole seconds from 1 through 900 inclusive |

Use an object with the exact key once, or `{}` to select the default. Zero is invalid. The loader rejects unknown keys, duplicates, quoted numbers, fractions, decimal notation and exponents. Schema validation alone can miss repeated keys or differences in number notation.

## Loading and recovery

The [server loader](../../Code/Roleplay/Configuration/CustodyPolicy.Server.cs) exposes `CustodyConfig.TryReload(out var error)` to the [internal detention preflight](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyPreflight.Server.cs). The check reads duration before evaluating admission, after approval and after placement selection. A successful settings reload during preparation also invalidates the attempt. A failed read or changed duration stops that attempt even if the loader retains a previous value.

| Input | Result when called |
| --- | --- |
| No file before any successful file load | Success with 120 seconds. No file is created. |
| Invalid or unreadable initial file | Failure. The store retains 120 seconds. The attempt is denied. |
| Valid file | Success. The complete candidate replaces `Current`. |
| Invalid edit, read error or deletion after a successful file load | Failure. The previous snapshot remains unchanged. |
| Valid `{}` | Success. The duration returns to 120 seconds. |

For example, after accepting `{"DurationSeconds":300}`, an edit to 901 leaves 300 stored but blocks the preflight. Restore the prior file or load `{}` explicitly. A new instance starts with defaults. The preflight discards the loader error, so check the file directly. If a valid duration changes between the two reads, the second value can be stored while the current attempt is denied.

**Role files behave differently.** A malformed or unreadable role file can leave previous grants active. A successful `rp_staff_reload` with a missing file or `{}` clears all roles. Confirm `Moderation assignments loaded.` and verify each capability separately. Removing a previously loaded duration file instead blocks preparation until the file is restored or reset. Manual release authority does not require a duration read.

## Isolated acceptance

Use the [enabled settings](Maps/custody-enabled.json) and [disabled settings](Maps/custody-disabled.json) as alternative inputs to the [settings schema](settings.schema.json). Both keep Characters and Moderation enabled so only the custody gate changes. Use isolated DATA and synthetic accounts. The examples intentionally grant nobody access.

1. For a simulated `qa.port` launch map, start with `{}` in `darkrp/settings.json` and use the enabled example as `darkrp/maps/qa.port.json`. The file name must match the [selected map](README.md#map-selection-and-overrides). Supply the [120-second policy](custody-policy.example.json) and [unassigned roles](moderation-roles.example.json) at their server paths.
2. Give the fixture one loaded launch root and three clear child objects. For example, use positions 50, 300 and 600 units along one horizontal axis on a clear level floor for detention, release and public spawn respectively. Keep the participants clear of these positions.
3. With two ready accounts, verify both manual checks deny until the fixture assigns the actor to `custody_intake` and reloads roles. Expect detention preparation to return a pose and 120 seconds, with no movement or profile write. Manual release remains denied. Move the actor to `custody_release`, reload roles and expect only the release authority check to pass.
4. Substitute the disabled example and reload settings. Expect both manual checks to deny even with the corresponding role. Restore the enabled example and reload. The last accepted role should work again. Repeat with the intake role and an invalid duration. Restoring settings alone cannot repair the duration file.
5. In a separate trial, move the public spawn to exactly 128 units from detention. Expect preparation to fail. Restore it and block the release marker. New preparation must fail even though recovery can still select the public fallback.

These are internal fixture expectations. The [Civic checks](../../ServerTests/Contracts/CheckCivic.ps1) exercise synthetic authority, map and recovery cases. They do not activate custody in gameplay.

## Recovery acceptance

Use an isolated host fixture. Record the timer or pending token, map instance, root, name, selected components and their owners, authored transforms, grounded feet and final physics position for each trial.

| Trial | Expected result |
| --- | --- |
| Grounded detention at 51 and exit at 179 along one axis | The distance is 128. Reject admission and active detention reconnect using that exit. Repeat at 180 with all other checks clear. |
| Release unavailable, public fallback clear | New admission fails. Before expiry a reconnect may return to detention with its original deadline. After expiry select the fallback and retain the pending token. |
| Replace a release marker or public spawn with an identical pose during selection | Reject the changed selection. Repeat with an owner swap and map unload. Retry from fresh observations after restoration. |
| Change the launch root, map instance, name or selected owner during movement | If the change persists through the next check, leave the same token pending. A partial move can already have occurred. Verify one completion on a stable retry and no second movement. |

[Immediate recovery](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyRecovery.Server.cs) checks the host-controlled actor and physics body against the chosen destination within 0.01 units and checks that movement velocities have cleared. Selection alone never retires a token. Verify authority and arrival again after physics and on the remote player before live acceptance.

**Continuity limit.** A simulated unload followed by reload of the same instance, or an owner swap reversed within one movement callback, escaped the snapshot checks. Keep activation on hold until dedicated testing establishes whether such changes can occur and how the host detects them.

## Future activation

A successful load approves only the duration. The [detain and release capabilities](ModerationRoles.md#custody-permissions) are independent and unassigned by default. Preflight checks current sessions and requires separate detention, release and fallback positions. Passing these checks starts no timer and moves nobody. [Custody point markers](../Addons/CustodyPoints.md) supply locations only. Existing ledger deadlines remain independent of later policy edits.
