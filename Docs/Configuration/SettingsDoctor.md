# Diagnose active module restrictions

Start in the dedicated host console. Run these [settings commands](../../Code/Roleplay/Configuration/RpConfig.Server.cs) without arguments to inspect active settings. Non-host callers receive no diagnostic output.

```text
rp_settings_status
rp_settings_doctor
```

**Read status first.** Neither command reads files. Check the map line separately from the active values.

| Status output | Next step |
| --- | --- |
| No `Map =` line | Map selection has not run. Any active values can already include operator overrides. Check again after host initialization. |
| `Map = invalid` | Correct the [launch map selection](README.md#map-selection-and-overrides). Preview and reload cannot choose a map. |
| Valid map ID and `No active settings.` | Check the files with `rp_settings_preview`. Correct any rejection and run `rp_settings_reload`. |
| Valid map ID and `Active DarkRP settings` | Confirm the expected map, then use doctor to inspect active restrictions. |

**Doctor** checks enabled features and limits in the current snapshot. It never changes switches or prints player data, map IDs or file contents. Without a snapshot it reports `No active settings. Check host initialization and rp_settings_status.`

## Check active inventory limits

Run `rp_settings_preview` before reloading. One advisory lists all tighter inventory caps after map overrides. A change from zero to a positive limit is marked **previously unlimited**. Raising a cap or resetting it to zero produces no warning for that cap. Existing stock stays in place even above the proposed limits.

Run `rp_settings_doctor inventory` to see the active caps for total units, distinct product stacks and units per stack. Zero means unlimited for that cap alone. The personal lock limit applies to new locks. Lower limits retain existing locks and items. Turning off `Modules.InventoryDiscard` leaves reads and protection available while Characters and Inventory are enabled. The command reads no player profiles.

When a proposed `NonDiscardableProducts` list changes server protection, `rp_settings_preview` shows up to three exact IDs losing protection and three gaining it. Each group uses ordinal order and reports how many additional IDs were omitted. The change row gives both totals. For example, a map override of `{"NonDiscardableProducts":[]}` removes all inherited server protections on that map. Personal locks remain in place. Disabled inventory or discard modules still block manual discard.

Use `rp_settings_doctor inventory pack.product` with an exact lowercase product ID to check the active server discard rule after map overrides. The result shows whether `NonDiscardableProducts` protects the ID and whether Characters, Inventory and InventoryDiscard permit manual discard. An unrestricted ID may still have a personal session lock. The doctor checks neither catalog availability nor player holdings.

## Check active clothing choices

Run `rp_settings_doctor appearance` to list the permitted light and full hues after map overrides. The command reads only active settings. It shows disabled module switches separately from `DisabledClothingHues`. The cooldown is the configured interval for new changes. Existing player deadlines stay in effect. Restoring Original remains available during cooldown and when clothing changes are disabled.

Use `rp_settings_doctor appearance 8` to inspect full-strength plum or `rp_settings_doctor appearance 12` for light plum. Personal choices do not require Jobs. The result checks active settings only. It does not inspect an outfit or a player's cooldown. Preset `0` restores Original. Reserved IDs such as `4` are unsupported. Enter a decimal ID without spaces, signs or leading zeros.

Before reloading, run `rp_settings_preview` to see which light and full choices would become unavailable. For example, with all six hues and both strengths active, use this map override.

```json
{"Modules":{"FullStrengthTints":false},"DisabledClothingHues":["sage"]}
```

The preview lists **sage** under Light and all six hues under Full. It identifies the strength switch and the explicit sage restriction separately. A map hue list replaces the base list. Restoring choices or changing only the cooldown produces no tint advisory. Original remains available.

## Check built-in job policy

Run `rp_settings_doctor` without arguments to inspect the [accepted built-in job policy](BuiltinJobs.md#operator-return-to-citizen) in this scene. The doctor leaves an unloaded policy alone. If a reload failed, it shows the last accepted values. It also checks Citizen and Courier tint suggestions against active clothing restrictions.

`AllowOperatorDemotion` shows the accepted opt-in alongside any module restriction. For example, `True (blocked by Modules.Jobs)` means that the operator opted in but Jobs is disabled. An enabled policy still requires a separate check for the exact player and role.

## Check character name rules

The plain preview compares Identify with the last accepted policy for this scene, or first-load defaults. It reports disabled, hidden by default or visible by default. A change to `HideFromIdentifyByDefault` can leave Identify disabled when naming is off or the range is zero. On policy reload, explicit session choices to hide or show survive. Players following the default use the new setting whenever Identify is enabled.

To try a fictional label, run `rp_settings_doctor names "Robin March"`. The result distinguishes invalid spelling, disabled naming, a reserved name or first word, a missing second word and permission under the file alone. The reply omits the example and reservation lists. It does not check whether another player uses the name, check cooldowns or reserve anything. If a previously loaded file is missing, the doctor reports the retained policy instead of approving the example.

Run `rp_settings_doctor names` on the dedicated host to validate `darkrp/character-names.json` without loading it into the running policy. The output shows whether naming is enabled, whether new names require multiple words, the identification range and whether the policy allows clearing a name. It reads no player records.

With `{"Enabled":true,"RequireMultipleWords":true,"IdentifyRange":0}`, new names require at least two words and clearing is allowed. Zero range disables nearby identification. Disabling naming also disables clearing, the word requirement and identification even if a positive range is configured.

The doctor reports the effective `AllowOperatorReset` value. It defaults to false. Both `Enabled` and `AllowOperatorReset` must be true for [operator resets](OperatorCommands.md#reset-a-session-name). `AllowClear` controls the player's own clearing action separately. A duplicate switch or a quoted Boolean rejects the candidate and leaves the previous policy intact.

The doctor shows the number of configured `ReservedNames` without printing any labels. For example, `{"Enabled":false,"ReservedNames":["City Clerk","Équipe Municipale"]}` reports two reservations and keeps naming disabled. Omit the array or use `[]` for none.

Use up to 128 distinct names of 3–32 characters. Use normalized Latin letters with single spaces, hyphens or straight apostrophes between letters. The host rejects case-only duplicates and invalid labels even when naming is disabled. A rejected reload keeps the whole previous policy.

Use `ReservedTitles` for up to 128 unique single words of 1–32 characters each. The default is `[]`. For example, `{"ReservedTitles":["Mayor","Dr"]}` reserves `Mayor`, `MAYOR Lee` and `Dr Lee`. It leaves `Mayoral Lee`, `Lee Mayor` and `Mayor-Lee` unaffected. Only a space ends the first word. Hyphens and straight apostrophes can occur between letters within a word. The doctor reports the title count separately and omits the text. `ReservedNames` still matches complete labels.

The [default example](character-names.example.json) leaves naming disabled. A missing first file uses defaults. Removing an accepted file would leave the previous rules in place on reload. Use `{}` to request a reset.

## Check active moderation switches

Run `rp_settings_doctor moderation` in the dedicated host console to inspect the active settings after map overrides. It lists missing switches even when a feature was deliberately disabled. It reads no policy files or staff assignments.

| Feature | Required modules | Separate checks |
| --- | --- | --- |
| Report submissions | Characters and Moderation | The report policy controls submissions. |
| Staff chat | Characters and Moderation | Staff messaging must be enabled and the sender must have staff messaging permission. |
| Manual custody | Characters, Moderation and Custody | Staff need permission for the specific action. Enabling these switches grants no permissions and starts no custody action. |

Use `rp_settings_preview` to compare effective settings after map overrides. If Characters and Moderation are both on and the candidate turns either or both off, one warning covers reports, staff messages and staff assistance requests. If either switch was already off, the preview skips that warning. Leaving Custody on with a missing prerequisite still produces its own warning.

After reload, check `rp_settings_doctor moderation` for active switches. When both prerequisites are on, run `rp_staff_coverage` separately for anonymous counts of online staff with [applied capabilities](ModerationRoles.md#supported-capabilities). Report reviewers need both read and resolve. The [report preview](#check-a-report-policy-before-reload) validates the report file separately.

## Check staff messages before reload

Run `rp_settings_doctor staff-messages` without extra arguments on the dedicated host. It validates `darkrp/staff-messages.json` and shows the proposed messaging switch, effective review requests, maximum message length and cooldown in milliseconds. Review requests require messaging to be enabled. The preview reads no messages or role assignments and grants no permissions.

When the proposed maximum is lower, the warning shows both lengths in UTF-16 code units and both cooldowns in milliseconds, even when the cooldown stays the same. Disabled messaging leaves its limits inactive. With messaging enabled, the host rejects submissions over the limit without truncating them.

The comparison uses the loaded policy, including one retained after a failed reload. Without a loaded policy the comparison is pending. A missing file uses disabled defaults on first load. After a file has been accepted, removing it causes reload to fail even if its contents were `{}`. Use `{}` to explicitly restore defaults. Correct invalid or unreadable files before running `rp_staff_messages_reload` separately.

## Check a report policy before reload

Run `rp_settings_doctor reports` to read `darkrp/report-policy.json` with the [report policy](ReportPolicy.md) reload parser. A valid preview shows personal status, help updates and withdrawal for the candidate. It leaves the active policy and `rp_settings_status` unchanged.

The admission line shows `Enabled`, the cooldown in seconds, the open case limit per reporter and total queue capacity. Defaults are 30 seconds, 3 cases per reporter and 128 total. These are policy limits. Current queue occupancy and [module availability](#check-active-moderation-switches) are separate. Disabling admission stops new reports while leaving existing cases open. Hiding personal lookup alone still permits submissions. Either restriction blocks help updates, withdrawal, clarifications and staff guidance.

Once the scene has a reload result, a valid preview compares the candidate with the accepted or retained policy. One line lists tighter rules, such as `PerReporter 3 -> 2` or `Capacity 128 -> 64`. While admission remains enabled, a longer cooldown also counts as a restriction. The comparison flags disabled admission and loss of personal lookup or withdrawal, including withdrawal lost through a prerequisite. It reads no cases and changes no deadlines.

If either staff claim setting is positive, the preview shows both. For example, `{"ClaimLifetimeSeconds":300,"MaxClaimsPerStaff":2}` gives each reviewer up to two simultaneous claims with a five-minute initial deadline on each new claim. Zero means no expiry for the lifetime and no simultaneous cap for the reviewer limit. The preview flags newly timed claims, shorter deadlines and tighter caps even when submissions are disabled. Existing assignments and deadlines survive reload. See [staff claim lifetime](ReportPolicy.md#staff-claim-lifetime).

An absent file uses defaults on first load. After a file has loaded successfully, removing it would cause reload to fail. Use `{}` to reset instead. Correct invalid JSON or policy values before retrying. If the file cannot be read, check access on the dedicated host.

Run `rp_reports_reload` to read the file again and apply it. Check `rp_settings_status` for the accepted values or the policy retained after rejection.

## Check shop prices before refresh

Run `rp_settings_doctor prices` on the dedicated host to validate `darkrp/shop-prices.json`. It checks exact product IDs, duplicate keys, integer costs and stock limits with the refresh parser. The summary counts all entries and those blocked by a zero stock limit. It leaves listings, vendor approvals and existing quotes untouched.

Run `rp_settings_doctor prices papermill.notebook` for one exact product. The empty-inventory illustration uses the proposed stock limit and the active inventory caps after map overrides. For example, stock of 8, `MaxUnitsPerStack` of 5 and `MaxInventoryUnits` of 3 give a ceiling of 3 units. Zero means unlimited for either inventory cap. Zero stock blocks the product. An omitted override or missing active settings leaves no calculated ceiling. This illustration checks neither player holdings nor purchase eligibility.

When the scene has loaded prices, the preview counts added, changed and removed product IDs against the last accepted overrides. A change to cost, stock limit or both counts once. A zero limit keeps the key in the comparison. For example, changing one product's limit to zero and deleting another gives one changed key and one removed key.

After a rejected refresh, the comparison uses retained prices. If no snapshot is available, the comparison stays pending. Startup defaults approve nothing. A successfully loaded `{}` is an empty baseline, so every proposed key counts as added.

A missing file skips shop setup on startup. A manual refresh requires a readable file. Use `{}` to request an empty catalog. Correct malformed or unreadable input before refreshing.

The dry run does not check mounted or registered product definitions. Run [`rp_shop_refresh`](ShopApprovals.md) when ready to validate them and apply the prices. A rejected refresh can block purchases even when old listings remain visible.

## Check vehicle prices

Run `rp_settings_doctor vehicles` on the dedicated host to check [vehicle price overrides](VehiclePrices.md) in `darkrp/vehicle-prices.json`. The dry run counts positive prices and explicit `{"Purchasable":false}` blocks separately. The Millhaven example has one of each. An empty object gives zero of each.

For one proposed rule, add the exact lowercase model ID. With the Millhaven example, `rp_settings_doctor vehicles millhaven.market_cart` shows a proposed price of 12500 and `rp_settings_doctor vehicles millhaven.survey_pod` shows an explicit block. A valid ID omitted from the file appears as unlisted. The command validates the entire file before displaying a result.

A missing file leaves a first load without prices. Use `{}` to clear previously loaded approvals. The command reports read failures separately from invalid rules. It skips vehicle discovery, so check all IDs against the installed models, including blocked IDs. The preview leaves listings and garage assignments unchanged.

For a valid file, the doctor counts overrides added, changed and removed since this scene last accepted prices. The single-model form shows the old and proposed rule. Replacing a price with an explicit block counts as a change. Omitting a previously blocked ID counts as a removal. If a refresh failed, the doctor labels the retained prices and paused listings. Comparison stays pending until the scene accepts a price file, including an empty `{}`.

Both forms print a separate result for `darkrp/vehicle-listings.json`. The [affordable-first example](vehicle-listings.example.json) sorts budget results by lowest price, then by model ID for ties. Ordinary browsing keeps catalog order. Use `{}` or `{"AffordableFirst":false}` to restore default catalog order for budget results.

The same line shows the last budget order accepted for this scene, even if a later refresh rejected the file. Before the first accepted order, comparison is pending. A missing file on first load uses catalog order without recording a preference. An accepted `{}` records catalog order explicitly.

A missing order file defaults to catalog order on first load. Removing a previously loaded file leaves the accepted order in place. An invalid order file gets its own warning even when the prices are valid. The preview applies neither file. After reviewing both results, use `rp_vehicles_refresh` to refresh the catalog.

## Example

With default settings and only `Modules.Inventory` disabled, expect

```text
Active settings restrictions (may be intentional)
Shop browsing and purchases unavailable. Enable Modules.Inventory to use this feature.
```

Vehicle listings have no inventory prerequisite. If the restriction is intentional, leave it in place. To restore the shop, enable Inventory in the applicable settings layer. Preview the change and review it before applying.

```text
rp_settings_preview
```

Once satisfied, run

```text
rp_settings_reload
rp_settings_doctor
```

A rejected reload on the same map leaves the earlier warning in place. A successful restoration with all other settings at defaults reports `No conflicts found in the checked module prerequisites and limits.`

## Preview versus active settings

Start a separate exercise with defaults active and no map override. For example, if status reports `Map = city.alpha`, save the following [settings document](settings.schema.json) as `darkrp/maps/city.alpha.json` under server `FileSystem.Data`. Substitute the reported ID for your map. Back up any existing file before making changes.

```json
{"Modules":{"Inventory":false}}
```

Run `rp_settings_preview` before reloading. Expect one log entry with a warning in the header and one change below it.

```text
Valid settings. Pending changes (active -> file) | Candidate — Deliberate discard, inventory reads and protection controls unavailable. Enable Modules.Inventory for inventory access. | Candidate warnings — Shop browsing and purchases unavailable. Enable Modules.Inventory to use this feature.
Modules.Inventory True -> False
```

Now run `rp_settings_doctor`. It still reports no conflicts because the active shop has Inventory. Preview reads the proposed operator and map values together. Doctor reads only the active snapshot. Both use the checks below.

- A candidate warning is advisory. If the restriction is intentional, run `rp_settings_reload` to read the files again and apply them. Doctor now reports the shop restriction. Previewing the same files reports no effective changes and still shows that restriction once.
- Remove the map override and preview again. With defaults inherited, the warning disappears and the diff shows `Modules.Inventory False -> True`. Doctor keeps reporting the active restriction until a successful reload. Finish by running `rp_settings_reload`, `rp_settings_status` and `rp_settings_doctor` to confirm restoration.
- Before the first successful load, preview can warn about a valid candidate without a comparison. Invalid input produces only a rejection. The rejection identifies the configured relative source paths and omits raw exception text and submitted field names. Use the [diagnosis and rollback guide](README.md#diagnose-a-rejected-load) to correct the files before retrying.

## Check deliberate discard after a map override

With Characters and Inventory on, setting `Modules.InventoryDiscard` to `false` blocks deliberate discards alone. Players can still read their inventory and manage protection. Turning off either parent makes these controls unavailable regardless of the discard switch. Stored items and protections stay intact.

Check the candidate explanation in `rp_settings_preview` before reload and the active restriction in `rp_settings_status` afterward. [Compare-Settings.ps1](Compare-Settings.ps1) prints the resolved restriction on its information stream. A map that restores all three switches can show an enabled message with no changed rows. Use `-All` to see each switch and its origin.

## Restore timed garage passes on one map

Run `rp_settings_doctor garage` to check active grant rules, permitted durations, the shared grant allowance and the configured parking ceiling. This settings-only view leaves player balances, live vehicle counts and remaining allowances private. Garage ownership comes from scene assignments. The policy does not enable vehicle purchases.

For example, set `GarageGuestGrants` and `GarageSessionPasses` to `false` in the base `Modules` object. Keep Vehicles, Characters, Economy, Commerce, PropProtection and GarageTenMinutePasses enabled. In the selected map override, restore only the grant switch.

```json
{"Modules":{"GarageGuestGrants":true}}
```

`rp_settings_preview` reports that the candidate permits only two-minute and ten-minute passes. The map inherits the base restriction on session passes. After a successful reload, `rp_settings_status` shows the same restriction. If Vehicles or another prerequisite is off, the explanation lists the missing switches instead. These settings leave existing pass durations unchanged. Guests can return passes and owners can revoke them while their sessions remain current.

The top-level `MaxGarageGrantsPerAdmission` setting allows 1–1,024 successful grants per owner admission and defaults to 1,024. Timed and session passes share this allowance. If an owner has issued three passes and you lower the cap to two, their private terms show `0/2`. Existing passes remain valid. Returns and revocations do not refund grants. Raising the cap to four leaves one grant available in that admission.

To limit that map to two-minute grants, also set `Modules.GarageTenMinutePasses` to `false` in its override. This switch defaults to `true`. Enabling `GarageSessionPasses` while keeping ten-minute grants off allows session and two-minute passes. A refused ten-minute request leaves the previous pass and grant allowance intact.

`rp_settings_doctor garage` also shows the recipient default. With `Modules.GarageIncomingOptIn` set to `true`, new and replacement passes require the recipient to choose `rp_garage_incoming short`, `timed` or `all` this session. The default setting of `false` allows incoming passes subject to the grant rules. Explicit choices, including `all` and `none`, survive policy reloads until disconnect. A temporary break suspends reception and preserves the choice. If the player never chose a mode, reception follows the current default when the break ends. Existing passes, returns and revocations are unaffected.

### Compare garage settings offline

For a local example, use `{"Modules":{"GarageGuestGrants":false,"GarageSessionPasses":false}}` in a private copy named `base.json`. In `map.json`, restore grants, disable ten-minute passes and require recipient opt-in.

```json
{"Modules":{"GarageGuestGrants":true,"GarageTenMinutePasses":false,"GarageIncomingOptIn":true}}
```

```powershell
& ./Docs/Configuration/Compare-Settings.ps1 -Base ./base.json -Map ./map.json -All
```

The information stream reports two-minute grants only. Players following the server default decline new passes until they opt in. A player who chose All still accepts eligible two-minute passes. A player on a break stays paused. If the base requires opt-in and the map sets `GarageIncomingOptIn` to `false`, the default changes back to allow while a personal choice of None still declines. Use `-All` to see restored defaults in the comparison rows. The script reads local settings only and cannot tell which players follow the default.

## Limit new parking

`rp_settings_preview` compares parking limits after map overrides using the current `sandbox.limit.vehicles` cap. If that separate host setting fell from unlimited to 4 since the last successful settings reload, a file limit of 32 already permits only 4 parked vehicles. A proposed map limit of 6 leaves parking at 4. A proposed limit of 2 reduces it to 2. The live cap is reported separately because reloading the settings file does not change it.

Set the top-level `MaxParkedVehicles` to an integer from 0 to 32 per owner. The default is 32. A lower active vehicle limit also caps parking. With unlimited active vehicles, the configured parking cap still applies. A value of 0 blocks new parking. Lowering the cap preserves stored vehicles and leaves retrieval subject to its usual active capacity and placement checks. Fleet pages still hold up to 32 rows.

## Offline checks for a project checkout

From the project root in PowerShell, run the [configuration checks](../../ServerTests/Configuration/Check.ps1) and [map startup checks](../../ServerTests/Contracts/CheckMaps.ps1) without arguments.

```powershell
& ./ServerTests/Configuration/Check.ps1
& ./ServerTests/Contracts/CheckMaps.ps1
```

These scripts use simulated storage and scenes. They cannot confirm which map or files a running host selected. Use the [operator command matrix](OperatorCommands.md) to find the separate policy commands.

## What doctor checks

Each row applies when its first switch is enabled. Switch names below belong to `Modules`. A warning concerns the listed feature only.

| Switch | Feature | Other required switches |
| --- | --- | --- |
| Appearance | Clothing tints | Characters |
| Jobs | Job selection and agendas | Characters |
| JobSpawns | [Job spawn points](README.md#job-spawn-points) | Jobs, Characters |
| Jobs | Courier deliveries and salary previews | Characters, Economy |
| Economy | Player transfers | Characters |
| Commerce | Shop browsing and purchases | Characters, Economy, Inventory |
| Vehicles | Vehicle listings | Characters, Commerce, Economy |
| Communication | Proximity chat and noticeboard reads | Characters |
| Communication | [Team chat](../TeamChat.md) (`/team`) | Characters, Jobs |
| Law | Law enactment, reads and snapshots | Characters |
| Moderation | Reports and staff messages | Characters |
| Custody | [Manual custody actions](CustodyPolicy.md#manual-custody-checks) | Characters, Moderation |
| Inventory | Inventory browsing | Characters |
| Voting | Polls and elections | Characters |
| Property | Property inspection | Characters |
| Building | New trusted builder grants | Characters, PropProtection |

- With Property enabled, zero `MaxProperties` blocks new reservations. Existing titles remain intact.
- With Building enabled and PropProtection off, `MaxProps` has no effect. Sandbox limits still apply. With both switches on, zero blocks new counted props and a positive cap cannot override a stricter sandbox limit.
- With PropProtection enabled, zero `MaxPropRecipients` blocks new shares and trusted builder grants. Raising this limit alone cannot restore grants when required switches are off.

## Reading the warnings

- With only Jobs off, expect warnings for job spawn points and team chat. Turning JobSpawns off as well removes the spawn warning. Proximity chat and noticeboard reads still pass their module checks.
- With Characters off and Law on, enactment, reads and snapshots are unavailable. The dedicated host can still repeal an active law. Turning Law off blocks repeal too and suppresses the law warning.
- With Characters off and Moderation on, reports and staff messages are unavailable. The host can still check [assigned staff capabilities](ModerationRoles.md). A warning says nothing about an individual account’s permissions.
- With only Moderation off, expect a manual custody warning. Disabling Custody as well removes that warning. Doctor does not check individual grants or activate custody.
- With only Commerce off, expect `Vehicle listings unavailable. Enable Modules.Commerce to use this feature.` Turning Vehicles off as well removes that warning. With Commerce on and Inventory off, the shop warning remains independent of Vehicles.

Use [the feature table](README.md#independent-feature-switches) to check the effects of deliberately disabled switches. A clean result covers only these checks. It cannot confirm map initialization, approval files, available listings, player eligibility, remaining quota or service health. See the [operator commands](OperatorCommands.md) for separate refreshes and the [settings guide](README.md) for map overrides.
