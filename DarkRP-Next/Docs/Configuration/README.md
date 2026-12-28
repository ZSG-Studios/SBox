# Dedicated server settings

For a minimal city without staff assignments, start with the [dedicated first-install checklist](FirstInstall.md).

Use the [dedicated host command matrix](OperatorCommands.md) to find each server file, its defaults, the command that reads it and what happens if loading fails.

On a fresh install, choose how to prepare `darkrp/settings.json` in server `FileSystem.Data` before the [first scene check](FirstInstall.md#check-the-first-scene). Keep credentials elsewhere.

- Leave the file absent for the first load to write [built-in defaults](settings.example.json). Without a map override, expect `MaxProps = 50`, `DisconnectGraceSeconds = 180`, `DeliveryPay = 75` and Building enabled.
- For the first-install walkthrough, copy [Small city](Presets/small-city.json) as the operator file. It changes the prop limit to 20 and disconnect grace to 90 seconds. The server never loads presets by filename.

Preview cannot create the file. Once this server has loaded settings successfully, restore a missing operator file explicitly, even after a map change.

Use [the example](settings.example.json) for all defaults and [the schema](settings.schema.json) for ranges. A partial override can be as small as

```json
{
  "MaxProps": 30,
  "Modules": { "Building": false }
}
```

## Layers, storage and restarts

**Layers.** Each value comes from the first of these that sets it, read from the bottom: built-in defaults, then addons (approved addon content: addon jobs, products and vehicles join only through the operator's approval files such as `job-approvals.json` and `shop-prices.json`, and built-in IDs win over an addon with the same ID; and [addon settings](#addon-settings), each addon's own namespaced values, which never reach core settings), then the operator file `darkrp/settings.json`, then the selected map's `darkrp/maps/<map>.json`. A map file sets only the fields it names; a list it supplies replaces the operator list.

**Storage.** Configuration lives under `darkrp/` in server DATA: settings, policies, protection, administration (staff groups and maps), content approvals, map files, and placements staff edit in game (store sites, NPC posts). Player and world data lives in separate `drn_*` folders: `drn_profiles`, `drn_vehicles`, `drn_transfers`, `drn_bank_pending`, `drn_business`, `drn_city_budget`, `drn_stores`, `drn_store_shelves`, `drn_property`, `drn_parties`, `drn_comms`, `drn_services`, `drn_activities`, `drn_staff`, `drn_government`. Older files from `darkrp/` (activities state, staff audit, service posts, issued permits) are copied into their `drn_*` folder once on first start and then left alone; you can delete them afterwards. Back up both. Translations ship with the game in `Localization/` and aren't server configuration. The server log is the engine log.

**Reload or restart.** `rp_settings_reload` reads both files, validates the complete candidate and swaps it in only if all of it is valid; otherwise the active settings stay. Every field in `settings.json` applies on reload. Restart the server for structural changes: adding, removing or updating addon packages, changing the launch map list, and game updates.

**Staff.** The host console has `rp_settings_preview` (validate and diff), `rp_settings_reload`, `rp_settings_status` (active values and the module list) and `rp_settings_doctor`. The host also offers the same preview, reload, status and module list to the staff page for staff with `drn.settings.live`, beside the [live settings](#live-settings-from-the-staff-page).

## Food, water and stamina

The [Needs guide](NeedsPolicy.md) and [standalone schema](needs.schema.json) describe the optional `darkrp/needs.json` file. Food, water and stamina are on by default. The host loads it alongside food approvals on first join. Read the [backup and rollback requirements](NeedsPolicy.md#back-up-before-allowing-version-4-debits) before enabling version 4 debits. Keep these fields out of the operator and map files.

## Independent feature switches

See [where module switches apply](ModuleChecks.md) for all switches, player command checks, host maintenance and cleanup exceptions. Turning off Characters can prevent profile creation and disconnect players who issue `rp` actions.

The switches in this table default to `true` for existing installations. They grant no roles, approve no content and leave other module switches unchanged. Merge the desired key into `Modules` in `darkrp/settings.json`. The selected `darkrp/maps/<id>.json` overrides individual keys. For example, keep the shop open while pausing vehicle listings with

```json
{ "Modules": { "Vehicles": false } }
```

Run `rp_settings_preview` on the host. Review the effective changes, then run `rp_settings_reload` and confirm each switch with `rp_settings_status`. A rejected same-map reload retains the last good state. Restore the previous value and repeat to resume. Removing a map override restores the operator value. Separate [policy refreshes](OperatorCommands.md) do not change these switches.

The separate recipient switch `Modules.GarageIncomingOptIn` defaults to `false`. Set it to `true` to require an explicit choice before receiving a new or replacement driver pass in each session. [Check the effective garage policy](SettingsDoctor.md) after a reload.

| Modules key | Additional requirements | Effect when false on the dedicated server |
| --- | --- | --- |
| Communication | Characters and a ready player. [Chat](RoleplayChat.md) requires a live sender. Team delivery also requires Jobs and a current job. Noticeboards require a valid nearby target and admission. | Suppresses player proximity and /team messages before relay and blocks noticeboard reads. No fallback to global chat. System notifications are separate. |
| Law | Characters for enactment, reading and snapshots. Enactment needs [approved wording](LawTemplateApprovals.md) and valid limits. Host repeal requires Law alone among module switches. | Blocks enactment, repeal and reading. Snapshots return empty. Existing scene laws remain available after re-enabling in the same scene. |
| Moderation | [Staff capability checks](ModerationRoles.md) use local assignments and work independently of Characters. Reports and [staff messages](StaffMessages.md) require Characters and ready profiles. Staff messages require permission at both ends. | Denies staff capabilities, report requests and staff messaging. Existing reports and assignments stay intact. Host policy reloads remain available. |
| Vehicles | Characters, Commerce, Economy and [approved vehicle prices](VehiclePrices.md). Inventory is independent. | A ready caller with Characters enabled gets a disabled reply from `rp_vehicles 1`. Shop and inventory switches remain unchanged. |
| GarageGuestGrants | Vehicles, Characters, Economy, Commerce, PropProtection and [guest grant checks](ModuleChecks.md). | Block new and replacement driver passes of every duration. Existing passes keep their original duration. Locks, revocation and returns remain available under their usual checks. |
| GarageSessionPasses | GarageGuestGrants and its prerequisites. | Block new session-long driver passes. Timed grants follow their own duration rules. |
| GarageTenMinutePasses | GarageGuestGrants and its prerequisites. | Block new ten-minute passes and ten-minute replacements. Existing passes keep their duration. Disable both duration switches to allow only two-minute grants. |
| Appearance | Characters. Jobs can be off. | Block new clothing tints while retaining the current outfit and the option to restore the original tint. |
| FullStrengthTints | Characters and Appearance. | Allow only [light tints](#light-tints-only) for new clothing changes. Existing outfits and the original tint restore option are unchanged. |
| ExtendedTints | Characters and Appearance. | Restrict new tint choices to [sky blue, sage and terracotta](#original-palette). |
| InventoryDiscard | Characters and Inventory. | Block new deliberate discards only. Players can still inspect inventory and manage discard protection. Existing items and protections stay intact. No migration is required. |
| ItemDrops | Inventory. | Off refuses new drops of owned items and of the weapon in a player's hands. Items already lying in the world can still be picked up. Items on the non-discardable list can never be dropped. Despawn and merge follow the pickup rules in [Physics Safety](PhysicsSafety.md). |
| Processing | Inventory. Recipes in [`darkrp/processing-recipes.json`](ProcessingRecipes.md). | Off refuses new processing at stations. Nothing already in players' inventories changes. |
| JobSpawns | Jobs, Characters, a ready player with a current job and matching [map markers](../Addons/JobSpawns.md). | Use normal spawn selection. Job selection remains independent. No immediate player movement. |
| Custody | Characters, Moderation and the [specific staff grant](ModerationRoles.md#custody-permissions) for the manual action. | Denies manual detention and release checks. Other staff permissions and automatic expiry are independent. No custody command or movement is active. |

### Light tints only

To limit new clothing changes to light tints, keep `Characters` and `Appearance` enabled and merge this into `darkrp/settings.json` or the selected `darkrp/maps/<id>.json`.

```json
{ "Modules": { "FullStrengthTints": false } }
```

Use `rp_settings_preview`, then `rp_settings_reload` and `rp_settings_status` on the host. Check for `Modules.FullStrengthTints = disabled`. Players already wearing a full-strength tint keep it. They can choose a light tint under the usual cooldown or restore the original tint immediately. Turning off `Appearance` blocks new light tints too.

The base default is `true`. A map inherits the base value when the key is omitted. Set it to `true` on a map to allow both strengths there. Use the exact key and a JSON boolean. A rejected reload keeps the previous settings.

### Original palette

To exclude plum, amber and rose in both strengths, merge this into the base settings or the selected map override.

```json
{ "Modules": { "ExtendedTints": false } }
```

Run `rp_settings_preview`, then `rp_settings_reload` and `rp_settings_status`. Look for `Modules.ExtendedTints = disabled`. Existing outfits stay in place and players can restore their original tint. A map that omits this key inherits the base value, which defaults to `true`.

With `Characters` and `Appearance` enabled, players can still choose sky blue, sage and terracotta. Set `FullStrengthTints` to `false` as well to allow only their light variants. Either `Characters` or `Appearance` being off blocks all new tints regardless of the palette.

### Disable individual clothing hues

Set the top-level `DisabledClothingHues` array in the base settings or a map override. For example, `{"DisabledClothingHues":["sky_blue","rose"]}` blocks both light and full versions of those two hues. Use each exact key at most once. The supported keys are `sky_blue`, `sage`, `terracotta`, `plum`, `amber` and `rose`. The original outfit remains restorable.

The default is `[]`. An omitted map field inherits the base list. A supplied list replaces it, so `[]` clears all hue exclusions on that map. Module and strength restrictions still apply. Check the sorted change in `rp_settings_preview`, then use `rp_settings_reload` and `rp_settings_status`. A rejected reload retains the previous settings. Use `Compare-Settings.ps1 -All` with local base and map copies to see a reset to the default.

### Job spawn points

`Modules.JobSpawns` defaults to `true` when omitted from the operator file. An omitted map key inherits the operator value. To use normal spawns on just one map, merge the following into its `darkrp/maps/<id>.json` under server `FileSystem.Data`.

```json
{ "Modules": { "JobSpawns": false } }
```

1. Run `rp_settings_preview` on the host. With defaults active, expect `Modules.JobSpawns True -> False`. Jobs and Characters stay enabled.
2. Run `rp_settings_reload` and check `Modules.JobSpawns = disabled` with `rp_settings_status`. The switch applies at the next spawn decision. Reloading settings or changing jobs never moves a player immediately.
3. Remove the override to inherit the operator value again. Preview and reload. A rejected same-map reload keeps the previous setting.

With the switch enabled, job-specific placement still requires Jobs and Characters. If either is off or no valid marker matches the current job on the loaded launch map, normal spawn selection remains the fallback. The switch grants no job and creates no markers. Use `rp_settings_doctor` to check module prerequisites. It cannot validate the map’s marker placement.

#### Inspect job spawn markers offline

From the project root in PowerShell 7, run [Inspect-JobSpawnScene.ps1](Inspect-JobSpawnScene.ps1) with explicit local `.scene` files. Keep [SceneInventory.Private.ps1](SceneInventory.Private.ps1) and [PolicyReaders.Private.ps1](PolicyReaders.Private.ps1) alongside both scene inspectors. Use ordinary files without links. Invalid paths or malformed hierarchy data stop the batch before output.

```powershell
$files = './Assets/scenes/minimal.scene','./Assets/scenes/system.scene'
$reports = & ./Docs/Configuration/Inspect-JobSpawnScene.ps1 -Scene $files
$reports | Format-List Scene, LaunchRoots, EnabledLaunchRoots, Markers, Issues
```

The startup file `minimal.scene` has one enabled launch root and no serialized job markers. The companion `system.scene` has no launch root. Reports are independent. Missing or multiple enabled launch roots leave the marker list empty, even for two roots with identical map names.

For a custom file, inspect `$reports[0].Markers | Format-Table`. Each row shows the indexed object path, `JobId`, `PointId` and effective `Enabled` state. `DisabledAncestor` gives the first disabled parent on the path from the scene top. `ObjectEnabled` and `ComponentEnabled` identify local switches. Omitted flags are treated as enabled. Disabled entries remain visible but do not participate in conflict checks.

The [job catalog](../../Code/Roleplay/Extensions/JobSpawnCatalog.Server.cs) considers the root itself and descendants. Repeating a job with different points on separate objects is fine. Two enabled markers on one object or a repeated `PointId` across any jobs invalidates discovery before job filtering. For example, disabling a parent can hide a duplicate from conflict checks until the branch is enabled again. Use the [authoring guide](../Addons/JobSpawns.md) to check IDs.

This inventory follows serialized children only, in file order. It never loads a prefab or map, checks live job approval, resolves world poses or tests clearance. An empty issue list cannot establish where a player will spawn.

#### Compare job spawns across map versions

Run [Compare-JobSpawnScene.ps1](Compare-JobSpawnScene.ps1) with the inspector and helpers above. Use two local copies of the intended map versions. Each file needs exactly one enabled launch root.

```powershell
$diff = & ./Docs/Configuration/Compare-JobSpawnScene.ps1 -Before ./before.scene -Candidate ./candidate.scene
$diff | Format-List Before, Candidate, BeforeIssues, CandidateIssues
$diff.Changes | Format-Table -Wrap
```

The comparison matches exact `PointId` values across jobs, including disabled markers. If `qa.east` changes from `harbor.dock_clerk` to `drn.courier` and its parent becomes disabled, expect one `Reassigned, Disabled` row. Restoring the parent yields `Enabled` when compared with the disabled version. Changing the point ID itself produces `Missing` and `Added`.

Read both issue lists even when no changes appear. An invalid or repeated point ID on either side yields `Ambiguous` with no job or enabled state selected on the affected side. This includes disabled duplicates that the enabled catalog ignores. Inspect each file separately to locate those objects. Matching IDs do not prove map identity. Moving or renaming objects without changing the effective enabled state or job produces no change here. This comparison cannot verify mounted content, job eligibility or spawn safety.

## Building models

[Building model policy](BuildingModels.md) covers exact model paths, block precedence and the host command `rp_building_models_reload`. Checks cover direct props, mounted models, pastes, dedicated world prefabs, [all eight dedicated tools](BuildingModels.md#dedicated-construction-tools) and generated builder blocks.

[Building burst limits](BuildingBurst.md) define a separate per-account budget for whole operations. Direct props, mounted models, duplicator pastes, new tool placements, builder blocks and world prefabs share this budget, including [timed entity spawns](BuildingBurst.md#component-ownership-and-timers). Run `rp_building_burst_reload` separately from the model filter. Ownership quotas still apply.

[Prop safety](PhysicsSafety.md) is on by default: props can't hurt, push or trap players, and the host guards against physics spam. The host reads the optional `darkrp/physics-safety.json`. Apply edits with `rp_physics_reload` and check with `rp_physics_status [props]`.

[Parties](Parties.md) covers party size, invites and the permissions members get automatically. The host reads the optional `darkrp/parties.json`; apply edits with `rp_parties_reload`. Parties and the build permissions players give each other are saved per account and come back on every join.

## Built-in jobs

[Built-in job policy](BuiltinJobs.md) reserves Citizen as the fallback and defaults Courier to enabled. Use `rp_builtin_jobs_reload` on the dedicated host to apply `darkrp/builtin-jobs.json`. Disabling Courier returns active Couriers to Citizen and cancels their routes without payment.

## Custody duration

Use the [offline custody placement preflight](CustodyPolicy.md#offline-placement-preflight) to review the launch map and missing destinations. [Custody policy](CustodyPolicy.md) explains the independent `Modules.Custody` switch and a separate server duration of 1–900 seconds, default 120. No command or gameplay activation is connected.

## Law policy

[Law policy](LawPolicy.md) covers active law limits, plain text validation and enactment cooldown in `darkrp/law-policy.json`. The host checks it on each [city law](../Laws.md) enactment with `rp_law_enact`.

[Host template approvals](LawTemplateApprovals.md) explains exact wording review and revocation for the Reedport charter.

## Roleplay names and chat

[Name and chat policy](RoleplayChat.md) covers the separate server file `darkrp/roleplay-chat.json`, text limits, proximity range, cooldown and recovery. Use `rp_chat_reload` on the dedicated host to update [proximity chat](RoleplayChat.md#native-chat-integration) and [native team chat](../TeamChat.md). Only proximity uses the 600-unit default range. Both modes share the cooldown. This does not rename players.

## Session reports

[Report policy](ReportPolicy.md) covers submission limits, disabling new reports and preserving existing entries. The first eligible submission loads the file unless the dedicated host already ran `rp_reports_reload`. Use that command to apply edits. See [session report commands](../Moderation/README.md).

## Staff messaging

[Staff message policy](StaffMessages.md) defaults to disabled. Both sender and recipients require a current `drn.staff.message` grant. Use `rp_staff_messages_reload` for limits and `rp_staff_reload` for roles. Verify private [staff delivery](../StaffMessages.md) and client presentation before release.

## Moderation roles

See the [indexed local policy rehearsal](IndexedLocal.md) for disposable profile, staff denial and per-prop sharing checks. [Server role configuration](ModerationRoles.md) covers the private `darkrp/moderation-roles.json` file, supported capabilities, validation and revocation. Roles start empty. Report reading and resolution require separate grants. [Custody permissions](ModerationRoles.md#custody-permissions) also require separate grants and have no gameplay action yet.

## Elections

[Temporary elected office](ElectionPolicy.md) covers nomination and term timing, candidate limits and minimum electorate. Run `rp_election_open` on the dedicated host to start [city representative nominations](../Voting/Elections.md). The policy defaults to enabled and the office grants no privileges.

## Bank and ATMs

Players have two balances: **cash** they carry and **bank** money. Salary goes to the bank, the Shop takes cash first and then bank, and ATMs placed in the city let a player deposit, withdraw, transfer to another player and see recent activity. The server checks every amount; these settings only set the rules. All of them go in `darkrp/settings.json` or a map override, and `rp_settings_reload` applies them from the next ATM request.

| Setting | Default | Range | Meaning |
| --- | ---: | --- | --- |
| `Modules.Bank` | `true` | on/off | Off falls back to one balance: everything is paid from and into the bank balance, and ATM deposits and withdrawals are unavailable. No money is lost when you switch. |
| `StartingBalance` | 500 | 0–1,000,000,000 | Bank money for a new player. Older configs keep their meaning: existing balances are bank money. |
| `StartingCash` | 0 | 0–1,000,000,000 | Cash a new player carries. With the bank off it is added to `StartingBalance`. |
| `BankDepositFeePercent` | 0 | 0–50 | Fee on an ATM deposit, as a whole percent of the amount, rounded down. |
| `BankWithdrawFeePercent` | 0 | 0–50 | Fee on an ATM withdrawal, same rounding. |
| `BankTransferFeePercent` | 0 | 0–50 | Fee on a bank transfer to another player, charged to the sender on top of the amount, rounded down. The receiver gets the full amount and the fee leaves the economy. 0 is free. |
| `BankMaxPerTransaction` | 0 | 0–1,000,000,000 | Largest single deposit, withdrawal or transfer. 0 is no limit. |
| `BankDailyLimit` | 0 | 0–1,000,000,000 | Withdrawals (without their fee) plus transfers sent (with their fee), per player per UTC day. Deposits don't count. 0 is no limit. |
| `CashDropOnDeathPercent` | 100 | 0–100 | Share of carried cash a killed player drops as a pickup anyone can collect, rounded down. 100 (default) drops all of it; 0 keeps it. Bank money is never dropped. How long a drop lies before it despawns, and how close drops merge, are the pickup rules in [Physics Safety](PhysicsSafety.md) (`PickupLifetime`, default 300 seconds; `PickupMergeRadius`). |
| `GiveCashDistance` | 128 | 48–512 | How close, in world units, two players must be for one to give the other cash. |
| `AtmUseDistance` | 96 | 48–256 | How close, in world units, a player must stand to an ATM for any ATM request. |

**ATM positions are per map.** List them in the map's override file, `darkrp/maps/<map id>.json`, as `Atms`: up to 32 entries, each with `Position` `[x, y, z]` (required), `Yaw` in degrees (−360 to 360, default 0) and an optional `Label` of up to 32 characters. See [the ATM map example](Maps/atms.json). `settings.json` cannot hold `Atms`, because positions only make sense on one map. Leave `Atms` out to use the built-in positions DarkRP Next ships for that map: on `thieves.rpdowntown3t`, five street ATMs (Parker Hardware, Ammonation, Corner Shop, Jobs Office, Spawn Corner; other maps have none). The bank's own ATM comes with its teller and isn't part of this list. `"Atms": []` removes every ATM on that map. A reload moves ATMs straight away.

How the bank, ATMs, giving cash and dropped cash behave in play is on the [Banking](Banking.md) page. To check the live values, run `rp_settings_doctor bank`; it also prints how many ATMs are in use on the current map. `rp_settings_preview` lists changed bank keys and `Atms` (as a count) before you reload.

## Businesses and the city budget

Businesses (types, roles, cuts, wages, markups, city-run businesses) live in their own file, `darkrp/business.json`: see [Business](Business.md). Sales tax and public-service funding live in `darkrp/city-budget.json`: see [City budget](CityBudget.md). Both reload with `rp_business_reload`, not with the settings reload.

## Medical

The hospital, EMS, revives, the death-screen EMS call and the NPC doctor are set in their own file, `darkrp/medical.json`: see [Medical](Medical.md) and [medical.example.json](medical.example.json). It reloads with `rp_medical_reload`, not with the settings reload. An invalid file is refused whole and the last good settings stay. Medical fees are business services in `darkrp/business.json`.

## Addon settings

An addon can ship its own settings with defaults in a `.drnsettings` resource ([how](SettingsApi.md#addon-settings)). Server owners override them under `Addons` in `darkrp/settings.json`, and a map file can override them again for one map:

```json
"Addons": {
  "harbor": { "dock_fee": 25, "night_shifts": false }
}
```

Order, lowest first: the addon's default, the operator file, the selected map's file. A map sets only the keys it names. Pack ids and keys are lowercase; values are `true`/`false`, whole numbers or one line of text (up to 256 characters). A value that doesn't match the addon's declared type or range, or names an addon that isn't mounted, is ignored and the addon default applies. The names `drn`, `darkrp` and `sandbox` are refused. Addon settings sit in their own namespace and can never change a core DarkRP Next setting. `rp_settings_status` lists the values you set; `rp_settings_preview` shows changes. Apply with `rp_settings_reload`.

## What's changed notice

Returning players see a short "What's changed" notice once after joining when `darkrp/changes.json` exists ([schema](changes.schema.json), [example](changes.example.json)):

- `Id` (required): lowercase letters, digits, `.`, `-` or `_`, up to 32 characters. Change it to show the notice again to everyone.
- `Date` (optional): one plain line up to 32 characters.
- `Lines` (required): 1 to 3 plain lines of 1 to 160 characters each, without `<` or `>` (lengths count after trimming spaces).
- `Help` (optional): the city menu page the "More in Help" button opens, `help` by default.

No file means no notice. An invalid file logs a warning on the host and shows nothing. The file is read on each player's request, so edits apply without a reload or restart. New players see the intro instead, and the current notice counts as seen for them.

## Disabled vehicles

List owned-car model IDs in `DisabledVehicles` in `darkrp/settings.json` ([schema](settings.schema.json)) to stop new sales and grants of those cars, for example `"DisabledVehicles": ["drn.pickup"]`. The car dealer refuses them before taking payment and `rp_vehicle_grant` says why. Players who already own one keep it and can still take it out of the garage. Up to 128 unique `pack.name` IDs; IDs of packs that aren't mounted are accepted. This does not touch the cars parked for jobs: switch those off with an empty prefab path (`AmbulancePrefab`, `PoliceCarPrefab`, `MechanicCarPrefab`, `TaxiCarPrefab`, `CourierCarPrefab`). A map file's list replaces the operator list, and `[]` there enables every car on that map. Omit the field for none. Apply with `rp_settings_preview` and `rp_settings_reload`.

## Job loadouts

[Job loadouts](JobLoadouts.md) in `darkrp/job-loadouts.json` give each job up to 8 weapons while it is held. Apply with `rp_job_loadouts_reload`.

[Job doors](JobDoors.md) in `darkrp/job-doors.json` keep doors or whole buildings to the members of listed jobs. Apply with `rp_job_doors_reload`.

[Processing recipes](ProcessingRecipes.md) in `darkrp/processing-recipes.json` set what stations make. Apply with `rp_processing_recipes_reload`.

## Job uniforms

An approved addon job's entry in `darkrp/job-briefs.json` can set `"UniformRequired": true` beside its `SuggestedTint` ([schema](job-briefs.schema.json)). While a player holds that job, the server puts them in that tint on job change and on spawn and refuses other outfits. Default `false`: the tint stays a suggestion. `true` without a `SuggestedTint` is refused with the rest of the file. Reload as for job briefs.

## Starting loadout

`StartingLoadout` lists the weapons a player spawns with, in hotbar order, as weapon prefab paths. The default is the physics gun and tool gun only: `["weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab"]`. Sandbox's other weapons include `weapons/crowbar/crowbar.prefab`, `weapons/usp/usp.prefab` and `weapons/camera/camera.prefab`. Jobs and bought items can still give more.

- Up to 16 unique paths, each ending in `.prefab`, at most 120 characters, with no leading `/`, `..`, `\`, `:` or spaces.
- `[]` means players spawn with no weapons.
- `"StartingLoadoutEnabled": false` stops DarkRP Next changing the loadout, so players get Sandbox's own list (crowbar, pistol, physics gun, tool gun, camera).
- A map override's list replaces the operator list for that map. `rp_settings_reload` applies it from the next spawn.

## Server name

`ServerName` is an optional display name in `darkrp/settings.json` or a map override, for example `{"ServerName":"Harbor City RP"}`. It is trimmed and can be up to 48 characters; line breaks and other control characters are rejected. Leave it out, or set `""` or `null`, for no name. A map file's value replaces the operator one for that map, and a blank map value clears it there. Players see it read-only, for example as the scoreboard title; without it they see the lobby name, then "DarkRP Next". Apply it with `rp_settings_reload`; open screens pick it up within a minute. `rp_settings_status` lists it only when it is set.

## Civic voting

The server accepts these optional fields in `darkrp/settings.json` and `darkrp/maps/<id>.json`. Older files inherit the defaults. The [settings schema](settings.schema.json) lists the exact keys and bounds.

| Key | Default | Rule |
| --- | --- | --- |
| `Modules.Voting` | `true` | Controls opening, participation and continuation of civic ballots and elections. |
| `VoteDurationSeconds` | `60` | Whole seconds from 10 through 600. |
| `VoteQuorumPercent` | `50` | Whole percentage from 1 through 100 of eligible accounts required to participate. |
| `VoteResultSeconds` | `300` | Whole seconds from 0 through 3,600 for reading the latest advisory poll result. Zero disables result reads. This leaves active vote duration, quorum and election rules unchanged. |
| `ShowProposalDirectory` | `false` | Top-level switch for browsing [approved advisory proposals](#civic-proposal-approvals) with Voting and Characters enabled. It grants no approvals or voting rights and leaves active polls unchanged. |
| `ProposalSupportTarget` | `0` | Zero turns off advisory petition progress. Set 2–64 with `ShowProposalDirectory` true to show progress. Reaching the target never opens a poll. |

For example, `{"ShowProposalDirectory":true,"ProposalSupportTarget":10}` sets a ten-person target. If a map hides the directory, progress is off there. Status and preview still show the configured target so you can see what will apply when the directory returns.

The ballot fixes its eligible accounts and closing time when it opens. Each eligible account can cast one choice before the deadline. A reconnect gives no second vote. Quorum measures turnout across all choices. With seven eligible accounts, 50% requires at least four votes and 60% requires five. Meeting quorum alone does not choose a winner.

The dedicated host starts an advisory poll with `rp_poll_open <proposal-id>` or opens nominations with `rp_election_open`. Characters and Voting must both be enabled. Players use `rp_ballot` or `rp_vote`. The host fixes duration and quorum at ballot opening.

### Apply a map override

1. Merge the [civic votes preset](Presets/civic-votes.json) into the operator file. It enables Voting, gives each ballot 90 seconds and requires 60% turnout.
2. Merge the [paused map example](Maps/voting-paused.json) into the selected map file. It disables Voting on that map and sets the duration to 30 seconds. The 60% operator quorum still applies.
3. Run `rp_settings_preview` on the host. Starting from the active preset, expect only `VoteDurationSeconds 90 -> 30` and `Modules.Voting True -> False`. Preview leaves the current settings unchanged.
4. Run `rp_settings_reload` and then `rp_settings_status`. Confirm the selected map, duration 30, quorum 60 and `Modules.Voting = disabled`. Remove the two map overrides and reload to restore the preset.

Both layers must validate even when Voting is off. Use `false` to pause voting. A zero duration or quorum, a string such as `"60"`, duplicate keys or the wrong casing rejects the whole reload. On a failed same-map reload the previous values remain active.

## Civic proposal approvals

**No proposal is eligible by default.** Enabling Voting and mounting a poll do not approve a question. The optional allowlist belongs in server `FileSystem.Data` at `darkrp/proposal-approvals.json`. It applies across maps and stays outside public packs. The host checks this separate file on each eligible poll opening attempt.

1. Verify the source of each [mounted proposal](../Addons/CivicProposals.md). Review the exact question and all choices in order. An ID alone cannot establish who supplied a pack.
2. Start with the [empty allowlist](proposal-approvals.empty.json). For each approved poll, use its exact lowercase `pack.proposal` ID as a key. Copy only `Question` and `Labels` into its value. The [Willow Quay example](proposal-approvals.example.json) approves one non-binding poll with four choices.
3. Validate the file against the [allowlist schema](proposal-approvals.schema.json). Each entry must match successful SDK discovery, including punctuation, capitalization and choice order. Discovery also checks plain text, UTF-16 lengths and case-insensitive label uniqueness. Duplicate IDs or fields, unknown fields and missing definitions reject the entire update.
4. To revoke one review, remove its key. To revoke all, use `{}`. A missing file approves nothing on the next opening attempt. Existing ballots keep their choices.

### Compare proposal reviews offline

Run [Compare-ProposalApprovals.ps1](Compare-ProposalApprovals.ps1) from the project root in PowerShell 7 with the [private helper](#offline-script-dependencies). Supply complete review files and an array of local `.drnpoll` paths. Each proposal file must contain only `ProposalId`, `Question` and `Labels`. The comparison reads those copies without printing questions or choices.

```powershell
$d = './Docs/Configuration'
$compare = "$d/Compare-ProposalApprovals.ps1"
$poll = './Examples/Addons/WillowQuay/Assets/willowquay/polls/riverside.drnpoll'
$review = "$d/proposal-approvals.example.json"
$empty = "$d/proposal-approvals.empty.json"
& $compare -Before $empty -Candidate $review -Proposals $poll
& $compare -Before $review -Candidate $review -Proposals @()
& $compare -Before $review -Candidate $empty -Proposals $poll
```

Expect `ExactMatch`, `MissingProposal` and `Withdrawn` respectively. An unlisted proposal in neither review is `Unreviewed`. `ReviewChanged` compares the review files only. An unchanged review can fail against a new pack.

In a disposable copy of the poll, swap “Shaded benches” and “A drinking fountain” and rerun the first example against that copy. Expect `LabelsMismatch`. The count, order and exact spelling of the labels matter. Changing only the question gives `QuestionMismatch`. A mismatch or missing reviewed proposal makes `CandidateValid` false on **every** row, even exact matches. Restore the original wording and order or review the replacement before updating the private file.

Questions allow 1–160 UTF-16 units. Supply 2–6 ordered labels of 1–48 units each, unique ignoring case. Invalid local text, malformed files and duplicate IDs or fields stop the comparison before output. With two empty reviews and `-Proposals @()`, expect no rows. The script cannot check mounts, voter eligibility or the voting slot. It never opens or changes a ballot.

### Host integration and recovery

After mounting Willow Quay and installing its example approval, run `rp_poll_open willowquay.riverside` on the dedicated host. This starts a real poll if eligible. The voting slot must be free. The host checks fresh discovery and approvals. Missing mounts, invalid reviews and changed wording block the attempt. Correct the problem and retry.

The review covers wording only. The server determines eligible voters, freezes the choices for an open ballot and enforces its deadline. The Willow Quay result is advisory. Labels cannot execute commands or grant rewards.

## Temporary prop sharing

| Operator key | Default | Allowed integers |
| --- | ---: | ---: |
| `PropShareSeconds` | 600 seconds | 1–86400 |
| `MaxPropRecipients` | 8 per object | 0–64 |

The [short shares preset](Presets/short-shares.json) sets a five-minute duration and a limit of four recipients per object. Merge those fields into `darkrp/settings.json` to keep your other overrides.

To disable new shares on one map, put the [no sharing override](Maps/no-sharing.json) in `darkrp/maps/<id>.json` for its normalized ID. It sets `MaxPropRecipients` to zero and inherits the operator duration. A duration of zero is invalid. Preview and reload, then check status for the selected map and both values. Removing the recipient override restores the operator limit on the next successful reload.

## Live settings from the staff page

Staff with `drn.settings.live` ([moderation roles](ModerationRoles.md)) can change a few settings from the staff page without editing files: `MaxProps`, `MaxProperties`, `PropShareSeconds`, `VoteDurationSeconds`, `VoteQuorumPercent`, `DeliveryPay`, `DisconnectGraceSeconds`, `CashDropOnDeathPercent`, and the modules `Building`, `Voting`, `Communication`, `Vehicles` and `Bank`. Each change is range-checked, written into `darkrp/settings.json` (the file is rewritten as indented JSON) and reloaded at once. If the reload fails, or the selected map's file overrides that field, the previous file is restored and nothing changes. Every change is recorded in the staff audit history.

## Check active settings

Run [`rp_settings_doctor`](SettingsDoctor.md) on the host to explain missing module prerequisites and zero limits in the active settings.

Run `rp_settings_status` in the host console to see the active values and module switches in the server log. These switches show configuration, not runtime health. Status reads only active settings. A failed same-map reload leaves the previous snapshot visible. A map ID can appear alongside `No active settings.` if loading that selection failed. If there is no `Map =` line, launch-map selection has not run yet.

## Preview and apply changes

Run `rp_settings_preview` from the host console. It validates the operator file and selected map override using the reload rules. The first line includes any [candidate warnings](SettingsDoctor.md#preview-versus-active-settings). The remaining lines list only effective changes. With defaults active, setting `MaxProps` to 30 and disabling Building produces

```text
Valid settings. Pending changes (active -> file)
MaxProps 50 -> 30
Modules.Building True -> False
```

Removing an override appears in the preview if the inherited value differs. Equivalent settings report no effective changes. Before the first successful load, preview can validate a file but has no active snapshot to compare. Restrictions can appear even with no changes or no active snapshot. A missing operator file, unreadable input or invalid layer produces one rejection without a diff. Preview never creates files, changes map selection or activates settings.

Reload reads the file again. Repeat the preview if you edit it before applying.

Run `rp_settings_reload` from the host console. Check for `DarkRP settings reloaded.` and confirm the selected map and active values with `rp_settings_status`. Omitted keys inherit the underlying layer. Use `{}` in the operator file and remove or clear the selected override to restore built-in settings. Other maps still inherit the reset operator values wherever their own overrides omit a field. Separate policies stay unchanged.

## Diagnose a rejected load

Preview, startup and reload use the same validation rules. A rejection starts with `Cannot preview` or `Cannot load` and lists the configured relative paths. With a selected map, both paths appear even if the override is absent. Check the operator file first, then the override if present. The paths describe the inputs, so either file could be responsible. Warnings omit submitted field names, values, raw exceptions and absolute storage paths.

| Warning | Recovery |
| --- | --- |
| `Invalid JSON near line 2.` | Check the indicated one-based line and the preceding line for missing commas, quotes or closing delimiters. The number applies within one document. |
| `Invalid settings.` | Compare both layers to the [schema](settings.schema.json). Check exact spelling and case, duplicate keys, whole numbers within bounds and unquoted booleans. A valid override cannot repair an invalid operator file. |
| `Missing settings file.` | Restore `darkrp/settings.json`. Preview never creates it. The first load can generate defaults, but after a successful load a missing operator file must be restored. A missing map override simply inherits operator values. |
| `Read failed.` | Check the files and read access for the dedicated server account. |
| `Cannot create defaults.` | Check write access to the server data directory before retrying the initial load. |
| `Select a valid map ID.` | Correct the [launch map selection](#map-selection-and-overrides). An invalid ID blocks file access until the host selects a valid map. |

### Roll back safely

1. Run `rp_settings_status`. A rejected same-map reload keeps the entire last good snapshot. A failed initial load or change to another map leaves no active snapshot for that selection.
2. Restore the last known good operator file and the matching override for the selected map. If the backup had no override, remove the new override after saving a copy. Avoid copying another map’s settings.
3. Run `rp_settings_preview`. Resolve any rejection and review candidate warnings. A preview with no active snapshot can validate the files but cannot compare them.
4. Run `rp_settings_reload`, then `rp_settings_status` and `rp_settings_doctor`. Confirm the expected map, values and restrictions. Restoring settings does not reverse prior gameplay transactions.

## Read settings from server code

Trusted compiled server extensions can use [Rp.Settings](SettingsApi.md) to inspect the selected map without loading files. Core systems responsible for initial loading must call `RpConfig.EnsureLoaded()` and deny the action on failure. Read `RpConfig.Current` once per operation. Its `Enabled(name)` lookup ignores case and returns false for unknown modules. Each module switch is independent. Consumers enforce the switches and any feature dependencies.

## Presets and migration

Existing valid overrides need no conversion. Every key in the settings schema is optional. Older servers reject unknown keys, so upgrade before adding them and remove them before rolling back to an older version. These files are optional starting points.

| Preset | Changes from defaults |
| --- | --- |
| [Civic votes](Presets/civic-votes.json) | Enables Voting with a 90-second duration and 60% quorum. |
| [Small city](Presets/small-city.json) | Limits each owner to 20 props and sets disconnect grace to 90 seconds. |
| [Courier event](Presets/courier-event.json) | Sets new profiles to 250, pays 100 per delivery and switches off Building. |

1. Back up the working `darkrp/settings.json` outside the game folder. Record `rp_settings_status` for comparison.
2. To keep local overrides, copy only the desired fields into the existing file. Merge individual keys inside `Modules`. For example, keep an existing `"Jobs": false` when adding `"Building": false` only if you intend both switches to be off. For a courier event, leave Jobs, Characters and Economy enabled and confirm the separate [Courier policy](BuiltinJobs.md) allows admission. Replacing the operator file resets omitted fields to defaults before map overrides apply.
3. Run `rp_settings_preview`. Resolve unknown keys against the example and correct out-of-range values using the schema. Check for unexpected resets before running `rp_settings_reload`, then verify with `rp_settings_status`.
4. To roll back, restore the backup, preview, reload and verify again. Restoring settings does not undo profile changes or payments.

## Map selection and overrides

At scene initialization the [dedicated host](../../Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs) requires exactly one loaded map instance marked `UseMapFromLaunch`. It uses that instance’s `MapName`. Unloaded requests and scenery do not count. Two matching instances are ambiguous even if they have the same name.

Run `rp_settings_status` after initialization and check both `Map =` and the effective values. If Old Town was requested but Harbor loaded as a fallback, use the ID reported for Harbor. Only its override applies. Preview and reload cannot select the destination before a map change.

Use one stable identity for each map. The API accepts a package ID such as `drn.old-town` or a positive decimal Workshop ID such as `4100000001`. It does not translate between them or check that a package exists. Never supply a display name, asset path, URI, version suffix or client input.

- Package IDs contain exactly two components separated by one dot. Each contains 2–63 ASCII letters, digits, underscores or hyphens. Uppercase letters normalize to lowercase. Reserved Windows device prefixes are rejected.
- Workshop IDs must fit an unsigned 64-bit integer. Signs, leading zeros and whitespace are rejected.
- Place optional overrides under `FileSystem.Data` at `darkrp/maps/<id>.json`. For example, copy [Old town](Maps/old-town.json) to `darkrp/maps/drn.old-town.json` for that package, or [Harbor](Maps/harbor.json) to `darkrp/maps/4100000001.json` for that numeric example. These example IDs do not identify verified maps.

Each candidate starts with built-in defaults, applies `darkrp/settings.json`, then applies only the selected map override, one field and module switch at a time. Both files use the [same schema](settings.schema.json). An absent map file inherits operator settings. An empty file, invalid JSON, unreadable override or invalid operator document fails validation. Preview never activates settings. Status includes the selected ID.

Choose the recovery step that matches status.

- **`Map = invalid`.** Fix the missing, ambiguous or invalid launch map and initialize the scene with a valid selection. File reads remain blocked until the host selects a valid ID.
- **Valid ID with no active settings.** A changed ID clears the previous snapshot before loading. Repair the operator file or the selected override, then preview, reload and check status. No previous map values carry over.
- **Same normalized ID with active settings.** Failed reload or reselection retains the entire last good snapshot. `SelectMap` returns `false` on that failure. `EnsureLoaded()` returns immediately while a snapshot exists, so [reload explicitly](#preview-and-apply-changes) after correcting the files.

With [Small city](Presets/small-city.json) as the operator document, the examples produce these effective values. Follow the [Small city and Harbor walkthrough](Presets/README.md) to check the copy order, preview the changes and roll back.

| Selected map | MaxProps | DisconnectGraceSeconds | DeliveryPay | Building |
| --- | ---: | ---: | ---: | --- |
| [Old town](Maps/old-town.json) | 12 | 90 | 75 | disabled |
| [Harbor](Maps/harbor.json) | 20 | 150 | 110 | enabled |
| No override | 20 | 90 | 75 | enabled |

For isolated validation, internal `RpSettings.ForMap(operatorJson, mapJson)` builds a fresh snapshot without file access or activation. Pass C# `null` for no map override. A JSON document containing `null` is invalid.

## Salary policy

[Salary configuration](Salaries.md) provides optional whole-unit quotes for explicitly listed active jobs. The default list is empty. Use `rp_salaries_reload` on the host and `rp_salary` for a private gross, tax and net preview. The host validates salaries and the [tax rate](SalaryTax.md) together. A failed reload keeps the previous pair. No automatic payments are implemented.

## Job switch timing

[Job switch cooldown](JobSwitch.md) describes an optional delay between successful admissions. Run `rp_job_switch_reload` to update the interval for Courier and approved addon jobs. It defaults to zero. A return to Citizen leaves the prior admission time intact.

## Job agendas

[Job agenda approvals](JobAgendaApprovals.md) cover optional onboarding text for active jobs. Apply them with `rp_agendas_reload` on the dedicated host. Ready players can use `rp_agenda` to read their current approved brief.

## City event promotions

In `darkrp/city-event.json`, `NotifyPromotions` defaults to false. Turning it on requires a positive waitlist capacity, which also requires a positive attendee limit. The [full bilingual example](city-event.full.example.json) offers eight seats and four waitlist places. It enables a notice when a waiting player gains a seat. Players must explicitly join the waitlist. Promotion does not enter anyone into the volunteer draw, which requires at least two consenting attendees.

The example closes new signups and waitlist entries 120 seconds into a 600-second event. Players already waiting can still gain a seat after signup closes. Omit `SignupSeconds` or set it to zero to keep signup open throughout an RSVP event. A positive window requires `MaxAttendees` above zero. Use the preview to check that the window is strictly shorter than the event, since the schema alone cannot compare custom durations.

Preview from the project root in PowerShell 7 with the [schema](city-event.schema.json) and [private helper](#offline-script-dependencies) beside the script.

```powershell
./Docs/Configuration/Preview-CityEvent.ps1 -Path ./Docs/Configuration/city-event.full.example.json
```

The preview shows policy values and language fallbacks only. Loading a policy never starts an event. Invalid edits retain the previous policy. Use `{}` to restore [disabled defaults](city-event.example.json).

## Postcard templates

Old postcards are retired: letters replace them, and `darkrp/postcards.json` is no longer read. See [Communication](../Communication.md#old-postcards).

## Clinic sites

The [default clinic policy](clinic.example.json) is disabled. The [two-site example](clinic.two-sites.json) uses a synthetic map and coordinates for offline review. Replace the map ID and both positions with verified local values before using it as `darkrp/clinic.json`. From the project root in PowerShell 7, keep the [schema](clinic.schema.json) and [private helper](#offline-script-dependencies) beside the preview.

```powershell
./Docs/Configuration/Preview-Clinic.ps1 -Path ./Docs/Configuration/clinic.two-sites.json
```

Both sites share the same map, radius, healing and cooldown. The optional `Annex` needs its own three coordinates, `Label` and `FrenchLabel`. Each label allows 1–48 UTF-16 units. Optional directions allow 1–80 units. Omit `FrenchDirections` to reuse `Directions`. The preview and loader reject enabled sites whose coordinates become identical at single precision. Move the annex to a distinct position or remove `Annex` to restore a primary-only policy. Radii may overlap. The primary site wins a distance tie. A rejected reload retains the whole previous policy. Use `{}` to disable both. Previewing a policy cannot verify map placement or a player’s eligibility.

## Private activity reminders

The optional server file `darkrp/activity.json` defaults to [reminders off](activity.example.json). Preview the [voluntary role release example](activity.voluntary.json) from the project root in PowerShell 7 with the [private helper](#offline-script-dependencies) beside the script.

```powershell
./Docs/Configuration/Preview-Activity.ps1 -Path ./Docs/Configuration/activity.voluntary.json
```

This policy requests a private reminder after 300 seconds of inactivity and one follow-up 120 seconds after the first if inactivity continues. A player who wants to free a role can voluntarily switch to Citizen. Neither reminder releases a role or imposes a penalty.

Omit `FollowUpSeconds` or set it to zero to keep only the first reminder when enabled. A positive delay requires `Enabled: true` and 60–3,600 whole seconds. The [schema](activity.schema.json) also covers the first delay and movement tolerance. The host loads activity policy once per game manager. Apply edits on restart. An invalid initial file leaves reminders off. Use `{}` to restore disabled defaults.

## Offline script dependencies

Run the PowerShell 7 examples from the project root. Keep [PolicyReaders.Private.ps1](PolicyReaders.Private.ps1) beside each `Compare-*.ps1` script, `Test-NeedsSetup.ps1` and `Preview-Salary.ps1`. Keep the same helper and [chat schema](roleplay-chat.schema.json) beside [Preview-RoleplayChat.ps1](Preview-RoleplayChat.ps1). The scripts load this helper from their own directory. If copying a script for private use, copy the helper from the same revision and pass local paths to your input files. For `Compare-Settings.ps1`, also keep [settings.schema.json](settings.schema.json) and [settings.example.json](settings.example.json) alongside the script.

With `-Project`, `Test-NeedsSetup.ps1` also requires [Get-PackInventory.ps1](../Addons/Get-PackInventory.ps1) in the sibling `Addons` directory and PowerShell 7.4 or later on Windows. See [checking configured products](NeedsPolicy.md#check-configured-products-in-local-projects).

The helper reads strict JSON and checks duplicate keys. Vehicle and property comparisons share the same price and block rules. Each script checks its own definitions. Run the named comparison or preview directly. The helper needs no separate invocation or server installation.

## Check a complete job setup offline

Run [Test-JobSetup.ps1](Test-JobSetup.ps1) from the project root in PowerShell 7. Keep the [private helper](#offline-script-dependencies), [job comparison](Compare-JobApprovals.ps1) and [agenda comparison](Compare-JobAgendaApprovals.ps1) alongside it. Use stable private copies of all five policy files. Use `{}` for a default or empty policy and `@()` for an empty asset list. A successful run reads each policy once. Every job uses the same validated salary and tax values, calculated with the same rules as the [single-job preview](Preview-Salary.ps1). A failed check returns no job rows.

```powershell
$d = './Docs/Configuration'
$setup = @{
    BuiltinJobs = "$d/builtin-jobs.disabled.json"
    Approvals = "$d/job-approvals.example.json"
    AgendaApprovals = "$d/job-agenda-approvals.example.json"
    Salaries = "$d/salaries.harbor.json"
    Tax = "$d/salary-tax.example.json"
    Definitions = @('./Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob')
    Briefs = @('./Examples/Addons/HarborAgenda/Assets/harboragenda/briefs/dock_clerk.drnbrief')
}
& "$d/Test-JobSetup.ps1" @setup | Format-Table
```

Expect Citizen, disabled Courier and the approved Harbor clerk. The clerk shows a cap of 2, `ExactMatch` and a quote of 50 gross, 6 tax and 44 net every 600 seconds.

- `InCatalog` models the IDs available to agenda and salary validation after successful discovery with Characters and Jobs enabled. Both built-ins remain in that set even when `Policy = Disabled` prevents Courier selection. Citizen is mandatory. Only approved addon jobs join the set.
- Supply all data-only `.drnjob` definitions and `.drnbrief` files. Even a disabled addon rule needs a definition. An inactive addon cannot have a salary or a brief, including an unreviewed brief. An active job can have neither. The check cannot see compiled registrations, mounts, live module settings, available slots, admission rules or player eligibility.
- To rehearse a failure, set `$setup.Briefs = @()` with the Harbor review still present. Expect `MissingBrief` and no rows. Restore the brief or withdraw that review. To retire a job, remove its salary, agenda review and brief along with its approval. Correct any failed input and rerun the whole check.

### Apply the files separately

The offline check changes nothing. Back up the previous policies and matching assets. On the dedicated host, verify each relevant step succeeds before continuing.

1. Apply [built-in availability](BuiltinJobs.md) with `rp_builtin_jobs_reload`. Disabling Courier can return players to Citizen.
2. Refresh addon definitions and approvals together with `rp_jobs_refresh`.
3. With the intended jobs and briefs available, load [agenda reviews](JobAgendaApprovals.md) with `rp_agendas_reload`.
4. Apply [salaries and tax](Salaries.md) together with `rp_salaries_reload`. Player salary previews also require Economy.

These commands commit independently. A later failure can leave earlier changes active. Check each host result, restore the matching files and assets if necessary, then repeat the affected steps and dependent reloads. `rp_settings_reload` does not apply this bundle.

## Optional addon job approvals

Keep the optional file `darkrp/job-approvals.json` under server `FileSystem.Data`. Use the exact IDs in the [job content pack](../Addons/README.md). Keep the approval file outside public assets and separate from settings and map overrides.

The dedicated host refreshes addon job definitions and approvals together at scene initialization. Run `rp_jobs_refresh` after changing either. A failed refresh retains the previous pair. The main settings reload does not apply job approvals.

| Example | Result after a successful policy load |
| --- | --- |
| [Harbor approval](job-approvals.example.json) | `harbor.dock_clerk` passes the capacity check at a count of zero or one. At two or more, admission is denied. |
| [Harbor disabled](job-approvals.disabled.json) | The clerk is explicitly disabled. No new occupants are allowed. |
| `{}` | Every addon job becomes unlisted. Unlisted jobs deny admission. |

### Validate and recover

1. Match each key to a discovered ID. Both parts of `pack.job` must match `[a-z][a-z0-9_]{0,31}`. Built-in IDs `drn.citizen` and `drn.courier` are reserved. A display name cannot replace an ID.
2. Choose exactly one rule per job. Use `MaxOccupants` with a plain integer from 1 through 2,147,483,647 or `Enabled` with the literal `false`. Zero, `true`, duplicate fields, duplicate IDs, mixed rules and extra fields are invalid.
3. Check the file against the [approval schema](job-approvals.schema.json). For example, from the project root run the following in PowerShell 7. Substitute the operator file path to check your copy.

```powershell
Get-Content Docs/Configuration/job-approvals.example.json -Raw | Test-Json -SchemaFile Docs/Configuration/job-approvals.schema.json
```

4. Check that each configured job, including disabled jobs, exists in the validated metadata. Remove its rule when retiring a pack. Schema validation alone cannot confirm mounts, detect every duplicate key or enforce integer spelling.
5. An absent file on first load approves nothing. After a file has loaded, deletion, invalid JSON, missing jobs and discovery failures leave the last good approvals and display names intact. To clear approvals, load `{}` successfully. To roll back a valid change, restore the previous file and matching mounts, then run `rp_jobs_refresh`.

### Compare private job approvals offline

Run [Compare-JobApprovals.ps1](Compare-JobApprovals.ps1) from the project root with PowerShell 7. Use private local copies of the previous and proposed policies. Supply the complete list of candidate definition paths as an array, or `@()` to model no definitions. Use a file containing `{}` for an empty policy.

```powershell
$d='Docs/Configuration'
$j='Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob'
& "$d/Compare-JobApprovals.ps1" -Before "$d/job-approvals.example.json" -Candidate "$d/job-approvals.disabled.json" -Definitions $j | Format-List
```

For [Dock Clerk](../../Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob), expect `Defined = True`, `Before = Approved`, `BeforeMaxOccupants = 2`, `Candidate = Disabled` and a blank `MaxOccupants`. A proposed cap of 1 instead shows Approved with a change from 2 to 1. `Changed` compares policy only. Check every row, including unchanged ones.

- A supplied job without a candidate rule is `Unlisted`. Both Unlisted and Disabled deny new admission.
- `MissingDefinition = True` flags a candidate rule without a supplied job, even for Disabled. Resolve every such row before applying the policy. One unresolved rule rejects the entire refresh if the server also lacks that job. A removed rule can still appear as a before-only ID.
- Duplicate IDs and malformed rules stop the comparison. The script expects exactly the public version 1 fields `SchemaVersion`, `JobId` and `DisplayName`. Keep caps and disables in private DATA. The script cannot discover mounted or compiled jobs, check occupancy or establish live admission.

To rehearse rollback, swap `-Before` and `-Candidate` and supply the original definitions. Expect the cap of 2 again. The comparison only reads files. To undo an accepted change on the host, restore matching definitions and private approvals together and confirm `rp_jobs_refresh` succeeds. A failed rollback leaves the previously accepted pair in effect.

#### Town Archivist cap and withdrawal

After [generating the local job pack](../Addons/JobPack.md), keep `$folder` and `$workspace` from that walkthrough. In the disposable workspace alongside the pack, prepare three private files. The two-seat example adapts Harbor’s sample cap to the Archivist ID. Keep these files outside the generated addon.

| File | Contents |
| --- | --- |
| `before.json` | `{"elmbridge.archivist":{"MaxOccupants":2}}` |
| `candidate.json` | `{"elmbridge.archivist":{"MaxOccupants":1}}` |
| `empty.json` | `{}` |

Run from the game root. Each command reads the original two-seat policy independently.

```powershell
$compare = './Docs/Configuration/Compare-JobApprovals.ps1'
$definition = "$folder/Assets/elmbridge_jobs/jobs/job_archivist.drnjob"
$before = "$workspace/before.json"
& $compare -Before $before -Candidate "$workspace/candidate.json" -Definitions $definition
& $compare -Before $before -Candidate "$workspace/empty.json" -Definitions $definition
& $compare -Before $before -Candidate $before -Definitions @()
```

1. **Lower cap.** Approved stays Approved. `Changed` is true because the cap falls from 2 to 1. With one occupant the capacity check would now deny another.
2. **Withdrawn approval.** The definition remains, but the candidate omits its rule. Expect Unlisted, a blank cap and `MissingDefinition = False`. Removing the definition too leaves a before-only row with `Defined = False`. In a larger policy, remove only that job’s rule to preserve other approvals.
3. **Orphaned approval.** With no supplied definition, the unchanged rule still reads Approved and `Changed = False`. Check `MissingDefinition = True`. If no provider supplies the ID on the host, refresh fails. Restore the provider or withdraw the rule before retrying.

#### Lowering a cap with both seats occupied

`MaxOccupants` in the file is the requested limit. Only a successful `rp_jobs_refresh` applies it. With Characters and Jobs enabled, a ready player can use `rp_job 1` to browse the first page. The two numbers in `Town Archivist (2/1)` are the server’s current occupant count followed by the accepted cap. Neither offline tool reads the count or reserves a place.

| After a successful change from two seats to one | Display | Can another applicant pass the capacity check? |
| --- | --- | --- |
| Both current Archivists stay | `2/1` | No. Neither player is selected for removal. |
| One leaves | `1/1` | No. The remaining player fills the seat. |
| Both have left | `0/1` | Yes. Other admission checks still apply. |
| One new applicant joins | `1/1` | No. Another request must wait for a vacancy. |

This assumes [uninterrupted approval with the same provider](../Addons/JobAdmission.md#approval-continuity). A cap change alone produces no job transition. If the catalog refreshes during an admission check, the in-flight request fails. Check openings again before retrying. A malformed edit leaves the previous cap in force. Restoring a cap of two while both players remain produces `2/2`, still full.

**Withdrawal ends the existing approval.** Successfully removing the rule or setting `Enabled` to `false` ends the old seats and their salary eligibility. Even immediate reapproval of the same ID does not restore those seats. Wait for the server to return former occupants to Citizen before they apply again. Use a lower positive cap to let occupancy fall through departures.

#### Check the reduced cap and salary together

Continue the [Town Archivist example](#town-archivist-cap-and-withdrawal) with `candidate.json` set to one seat. Alongside it, prepare a private `salaries.json` containing `{"Amounts":{"elmbridge.archivist":33}}`. Keep the generated definition in `$definition`. This example uses no briefs and the shipped 12.5% rate. Run the [job setup preflight](#check-a-complete-job-setup-offline) from the project root.

```powershell
$d = './Docs/Configuration'
$check = @{
    BuiltinJobs = "$workspace/empty.json"
    Approvals = "$workspace/candidate.json"
    AgendaApprovals = "$workspace/empty.json"
    Salaries = "$workspace/salaries.json"
    Tax = "$d/salary-tax.example.json"
    Definitions = @($definition)
    Briefs = @()
}
& "$d/Test-JobSetup.ps1" @check | Format-Table
```

Expect `elmbridge.archivist` to remain `Approved` with `MaxOccupants = 1`. Its quote is 33 gross, 4 tax and 29 net every 300 seconds. The reduced cap keeps the ID valid for salary configuration, even if the server currently shows `2/1`.

To simulate withdrawal, set `$check.Approvals = "$workspace/empty.json"` and repeat the last command. The salary now references an inactive job. Expect `Salary job elmbridge.archivist is missing from ActiveJobIds.` and no rows. For a cap reduction, restore `candidate.json` as the approval input. For retirement, keep the empty approvals and set `$check.Salaries = "$workspace/empty.json"` in this single-job example. Rerun to confirm `Unlisted`, `InCatalog = False` and blank amounts. In a larger file remove only the retired job’s amount. Follow the [separate reload steps](#apply-the-files-separately) after review.

### Troubleshoot a rejected job refresh

After `Job refresh failed. Keeping the previous metadata and approvals.`, a rejected disable can leave the old job available. Check the reason before retrying.

| Loader warning | What to check |
| --- | --- |
| `Cannot read` or `Missing` | Verify server DATA read access and restore the file. Use `{}` to clear deliberately. Removing a loaded file, even after it contained `{}`, fails the refresh. |
| `Invalid` | Check the original JSON for repeated IDs or fields, reserved built-ins and invalid limits. |
| `Check discovered addon jobs` | Validate mounted and registered job IDs and display names. Check for duplicate IDs across sources. |
| `Check that every job` | Restore missing definitions or remove their rules. Even an explicitly disabled entry needs a matching definition. |

Run `rp_jobs_refresh` again and confirm the host reports the addon job count and refreshed approvals. If a job has a [reviewed agenda](JobAgendaApprovals.md#loading-and-recovery), revoke its review and remove the mounted brief before disabling or unlisting the job. An orphaned brief can prevent discovery for other jobs.

**QA replay.** In an isolated scene with Harbor mounted, start without the file and expect an unlisted clerk. Load the Harbor approval, then try a duplicate key or a disabled rule for an unknown ID. The previous cap of two should survive. Load the disabled example successfully, delete it and refresh. The clerk should remain disabled. Load `{}` to make the clerk unlisted, then restore the example and refresh to recover the two slots.

### Server integration contract

Keep one server-owned `JobApprovals` instance. Stage discovery after mounts and compiled registrations finish. On discovery failure, keep the previous pair. After successful discovery, pass the validated IDs and names to the loader on the game thread.

```csharp
var reserved = new[] { "drn.citizen", "drn.courier" };
if ( !AddonJobCatalog.TryDiscover( reserved, out var jobs, out var error ) ) return;
if ( !approvals.TryReload( jobs.Select( job => (job.Id, job.DisplayName) ), out error ) ) return;
```

`Resolve(id)` returns an immutable result with status `Approved`, `Disabled` or `Unlisted`. Before admitting a player, resolve again and call `HasRoom(occupied)` with the current authoritative count. Negative counts fail closed. The check does not reserve a slot. The integrating service must serialize admission, enforce the Jobs switch and other permissions, and keep player-supplied counts out of this decision.

## Dedicated server shop listings

Use [`MaxInventoryUnits`](ShopApprovals.md#total-inventory-limit-for-new-shop-purchases) to cap total held units, [`MaxInventoryStacks`](ShopApprovals.md#distinct-products-in-inventory) to limit distinct products and [`MaxUnitsPerStack`](ShopApprovals.md#units-per-product) to cap units of each product. Each defaults to `0` for unlimited. Product-specific `StockLimit` rules still apply.

To prevent deliberate discard of specific products, add `"NonDiscardableProducts": ["orchardtray.apple", "papermill.notebook"]` at the top level of `settings.json`. Use unique, exact lowercase product IDs. The default is `[]`. A map inherits the base list when omitted and replaces it when supplied. Set `[]` on a map to clear the operator list there. Module switches and player locks still apply. Changing the list leaves existing items, personal locks and item use unchanged.

`MaxDiscardUnitsPerAction` caps the units a player can discard in one new manual action. Use a whole number from 1 to 8. The default is 8. For example, set `{"MaxDiscardUnitsPerAction":2}` in `settings.json` and use `{"MaxDiscardUnitsPerAction":8}` on a map to restore the default there. Omitting the map key inherits the server limit. Changing the cap leaves holdings, purchases, item use and discard protections unchanged. Set `Modules.InventoryDiscard` to `false` to disable manual discard.

Use `rp_settings_doctor inventory` to check the current cap and whether manual discard is enabled. `rp_settings_preview` flags a reduction from active settings. For offline copies, `Compare-Settings.ps1` compares the base cap with the shipped default or, when given a map, the map cap with the base.

`MaxPersonalInventoryLocks` limits how many products a player can protect from deliberate discard. Use a whole number from 1 to 64 in `settings.json`. The default is 64. A map inherits the server limit when omitted. Set `{"MaxPersonalInventoryLocks":64}` in the map override to restore the full allowance there. Check the effective limit with `rp_settings_preview` before reloading.

For example, lowering the limit to 8 leaves a player’s 10 existing locks intact. They can still browse and remove locks. They must get below 8 before adding a new lock. A group of new locks must fit together. The operator’s `NonDiscardableProducts` list applies independently.

Follow [shop approvals and vendor pages](ShopApprovals.md) to set up both PaperMill packs and verify `rp_vendor papermillvendor.canal 1`. The stall requires every referenced product to have an active listing.

Players with a ready profile can enter `rp_shop` in the console to browse up to three approved products per page. Use `rp_shop 2` for page two. Each listing shows the product name, ID, unit price and per-account limit. **Browsing is read-only.** It never places an order or moves funds.

### Service dependencies and temporary shutdown

Both browsing and product lookup require a dedicated server, valid settings and four enabled modules. `Characters` supplies the player profile, `Economy` supports balances, `Commerce` controls shop access and `Inventory` supports persistent holdings. Turning off any one blocks shop access. The individual switch values remain independent. A successful catalog refresh does not bypass these requirements.

`Commerce` and `Inventory` default to true, including for older files that omit them. To pause the shop while keeping inventory available, merge this key into the existing `Modules` object in `darkrp/settings.json`.

```json
{
  "Modules": { "Commerce": false }
}
```

Check `darkrp/maps/<id>.json` for a higher-priority override. For a shutdown on every map, remove any map-level `"Commerce": true` overrides. For a shutdown on just one map, put the false switch in that map’s override file. Run `rp_settings_preview`, then `rp_settings_reload` and confirm `Modules.Commerce = disabled` with `rp_settings_status`. A rejected reload keeps the previous settings active.

Leave the price file and profile journals intact. Disabling either switch preserves balances and saved product counts, including IDs from unmounted packs. Restore the prior switches and reload to reopen the shop. On an older server build that predates these switches, remove both new keys from operator and map files before downgrading.

### Listing approval and holding limits

At scene startup the dedicated host attempts a refresh if the price file exists. With a price file, a fresh scene has no listings until a refresh succeeds. Shop approvals are separate from `rp_settings_reload` and `rp_settings_preview`.

With no `darkrp/shop-prices.json`, the shop sells the built-in `drn.food.*` and `drn.drink.*` products at Survival's default prices (the same as [shop-prices.survival.json](shop-prices.survival.json)). Any price file, even `{}`, replaces all of them.

Use the [PaperMill example](shop-prices.example.json) and [shop price schema](shop-prices.schema.json) to prepare `darkrp/shop-prices.json` under server `FileSystem.Data`. Keep prices out of public content packs. Each key must match a trusted product definition exactly. Use two dot-separated parts of 1–32 characters each. Start each part with a lowercase ASCII letter and use only lowercase ASCII letters, digits and underscores.

Each listing requires both fields as plain integer literals. The server rejects duplicate keys, unknown fields and missing definitions, including for disabled listings.

| Field | Range | Meaning |
| --- | --- | --- |
| `Cost` | 1–2,147,483,647 | Per-unit cost |
| `StockLimit` | 0–2,147,483,647 | Maximum units of this product held by each account. Zero hides the listing. |

Each account has its own limit. There is no shared stock pool or automatic resale. Reducing a limit leaves existing holdings intact. For example, this file disables the notebook and leaves every other product unlisted.

```json
{
  "papermill.notebook": { "Cost": 25, "StockLimit": 0 }
}
```

### Apply or roll back a change

1. Back up the working price file and record the mounted pack versions. Mount the matching products and save the complete replacement price file.
2. Run `rp_shop_refresh` from the dedicated host console with an active gameplay scene. The command requires host privileges.
3. Check the server log for `Shop definitions and price approvals refreshed.` This means both the definitions and prices were replaced. A removed key becomes unavailable even if its product is still mounted.
4. If the log says `Shop refresh rejected. Listings unchanged.`, the current scene keeps both prior definitions and prior prices. Vendor pages close until the next successful refresh. See [recovery and unload](ShopApprovals.md#diagnose-a-missing-vendor). Fix the reported error and retry. To undo a successful change, restore the saved file and matching packs, refresh again and confirm success.

To disable **all** listings, save exactly `{}` and run `rp_shop_refresh`. Confirm success before relying on the change. Discovery still validates every mounted product, including unlisted ones. Invalid or duplicate products can prevent the clear. Correct the mounts and retry. Deleting the file or leaving it blank causes refresh to fail and can leave old listings active in the current scene.

## Property access and ownership limits

| Setting | Default | Effect |
| --- | --- | --- |
| `Modules.Property` | `true` | Controls server resolution of property doors and groups. Set it to `false` to pause property access through this service. |
| `MaxProperties` | `3` | Integer ownership cap from 0 through 100. This is independent of the prop spawning limit `MaxProps`. |
| `PropertyRefundPercent` | `0` | Whole percentage from 0 through 100 of the price recorded at purchase that an owner gets back when releasing a property, rounded down. `0` means no refund. Values outside 0–100 are rejected. |

The ownership cap applies to new acquisitions. An account already at or above the cap keeps its existing titles. A zero cap leaves the Property switch independent and allows no new acquisitions under the policy. The settings loader supplies the limit. The service that grants titles must check the current limit before granting another one. This update adds no buying or transfer command.

Merge the [paused operator example](Presets/property-paused.json) into `darkrp/settings.json` to switch Property off and set the cap to five. To enable property resolution on one map with a zero cap, use the [map example](Maps/no-new-properties.json) in `darkrp/maps/<id>.json`. The map overrides both keys. Remove its keys to inherit the operator settings again.

Run `rp_settings_preview`, then `rp_settings_reload` and `rp_settings_status` from the host console. Check the selected map, `MaxProperties` and `Modules.Property`. To pause the service everywhere, check for map overrides that turn it back on. Leave `drn_property/titles` intact. Neither reducing the limit nor turning the service off rewrites the title journal.

For [isolated ClockLane contention and rollback](PropertyPrices.md#isolated-clocklane-acceptance), use the paired map examples with the existing loft and studio prices.

### Verification cases for QA

1. Start with `{}` and no map override. Expect `MaxProperties = 3` and `Modules.Property = enabled`. Repeat with an older file missing both keys.
2. Preview the paused example. Expect `MaxProperties 3 -> 5` and `Modules.Property True -> False`. Status must still show 3 and enabled until successful reload. After reload, expect 5 and disabled, and property door resolution must fail.
3. Select a map with the zero-cap example. Expect 0 and enabled. Remove the override and reload to recover 5 and disabled. Switch maps and confirm no prior map rule leaks.
4. Accept 100. On the same map, try −1, 101, 1.5, `"3"`, a non-boolean Property switch and duplicate keys separately. Each must fail without replacing the current snapshot.
5. With three owned groups and a saved grant, record the journal bytes, owners, revisions and grant. Lower the cap to one, then zero. Disable and restore Property, reconnect and restart. Expect identical saved records and recovered rights. Once acquisition is wired, deny an additional acquisition until the count falls below the cap. Never remove existing titles to satisfy the limit.

## Vehicle prices

[Vehicle price approvals](VehiclePrices.md) explains the server-only catalog checks for `darkrp/vehicle-prices.json`. The default approves no vehicles. Use `rp_vehicles_refresh` on the host to update [vehicle listings](../VehicleListings.md).

## Property prices by map

Follow [Property prices by map](PropertyPrices.md) to match the [ClockLane example](property-prices.example.json) to your launch map, validate the [price schema](property-prices.schema.json) and check both door groups with `rp_property`. The dedicated host uses `rp_property_refresh` for bindings and prices. A displayed amount is informational. Property sales are inactive.

The [holding limit](PropertyPrices.md#holding-limit) applies to new acquisitions. Lowering it preserves existing titles. For a storage problem, follow [title recovery](PropertyPrices.md#recover-title-history) separately.

### Integration and recovery

Keep a scene-owned `PropertyPrices` instance. On the server game thread, supply the authoritative map ID and pairs from a validated, trusted candidate catalog. Never derive trusted IDs from the price file or client input.

```csharp
var groups = catalog.Groups.Select( group => (group.MapId, group.GroupId) );
if ( !prices.TryReload( mapId, groups, out var error ) ) return;
if ( !prices.TryGetPrice( mapId, groupId, out var amount ) ) return;
```

Keep the previous catalog and prices together until validation succeeds. On a same-map read or validation failure, correct the file or mounts and retry. The previous prices remain available for that map. On a changed or invalid map ID, the loader clears old prices before validation. A missing file leaves the new map without prices. A false lookup always returns zero and must deny the offer. A price alone grants no authority to buy.

## Player settings and controls

Player preferences (HUD, appearance, notifications, shortcuts) are client-side and per account. There is nothing for operators to set. See [player settings and controls](PlayerSettings.md) for every setting, its default, when it takes effect and what happens when it is off or conflicts.

## Verification

From the project root with .NET 11, run the isolated checks in PowerShell.

```powershell
./ServerTests/Configuration/Check.ps1
```

The script checks the settings schema and first-load example against the server rules. It checks the shop schema and example against fixtures, then exercises the server catalog, pricing and product discovery together using simulated storage and PaperMill mounts. The isolated shop and profile checks use simulated scene and file access. They do not run the dedicated console command. It exits with an error on drift and leaves the documents untouched. Pass `-DotNet` with the SDK executable path if needed. After an intentional rules change, use `-Generate` to rewrite the four generated documents, review the changes and rerun without that switch.
