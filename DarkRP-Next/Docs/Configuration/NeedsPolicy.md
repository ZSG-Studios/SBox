# Survival policy: food, water and stamina

**On by default.** Food, water and stamina are core systems ([design](../Architecture.md#survival-food-water-and-stamina)). On the first eligible join in a dedicated scene, the [host](../../Code/Roleplay/Core/Server/GameManager.Needs.Server.cs) reads `darkrp/needs.json` and `darkrp/food-approvals.json` together under `FileSystem.Data`. The [paired loader](../../Code/Roleplay/Configuration/NeedsSetup.Server.cs) publishes both or keeps the previous pair. A missing file means the defaults below. To apply an edit without a restart, run `rp_needs_reload` on the host (see [Apply changes](#apply-changes)).

## Turning survival off

- Everything: `{ "Enabled": false }`. Older files with `"Enabled": false` keep working this way.
- One need: `{ "WaterEnabled": false }` (or `FoodEnabled`, `StaminaEnabled`). The HUD hides that meter and nothing drains or restores it.

## Survival fields

| Optional field | Default | Accepted value |
| --- | --- | --- |
| `Enabled` | `true` | Master switch |
| `FoodEnabled`, `WaterEnabled`, `StaminaEnabled` | `true` | Per-need switch |
| `SecondsPerPoint` | `120` | Seconds of active play per Food point, 1–3,600 |
| `WaterSecondsPerPoint` | `90` | Seconds of active play per Water point, 1–3,600 |
| `LowLevel` | `25` | At or below this, Food or Water is low, 0–99 |
| `LowStaminaRegenPercent` | `50` | Stamina regen while Food or Water is low, 0–100 % |
| `LowMoveSpeedPercent` | `85` | Walk, run and crouch speed while Food or Water is low, 25–100 % (100 = no slowdown) |
| `EmptyMoveSpeedPercent` | `70` | The same while Food or Water is 0, 25–100 %. Must not be above `LowMoveSpeedPercent` |
| `StarveDamage` | `1` | Health lost per interval while Food or Water is 0, 0–100 (0 = none) |
| `StarveIntervalSeconds` | `5` | 1–600 |
| `StarveMinHealth` | `0` | Starvation never takes health below this, 0–99. 0 means it can kill |
| `SprintDrainPerSecond` | `6` | Stamina per second of sprinting, 0–100 |
| `JumpCost` | `5` | Stamina per jump, 0–100. A jump needs this much |
| `ExertionFoodPercent` | `150` | Food drain at empty stamina, percent of the full-stamina rate, 100–500; 100 = no effect |
| `ExertionWaterPercent` | `200` | The same for Water. Between full and empty stamina the rate rises in a straight line; with stamina off it stays at the base rate |
| `StaminaRegenPerSecond` | `15` | 0–100 |
| `StaminaRegenDelayMs` | `1000` | Rest time before regen starts, 0–30,000 ms |
| `StaminaRecoverAt` | `25` | After running out, no sprint or jump until stamina is back to this, 0–100 |
| `RespawnLevel` | `50` | On respawn, Food and Water are raised to at least this, 0–100 |
| `RememberMinutes` | `30` | Keep Food and Water for a reconnect within this many minutes, 0–1,440 (host memory only) |

Each read starts from defaults, so a file only needs the fields you change. Field names are case-sensitive. Unknown or repeated keys, quoted values, nulls, fractions and exponent notation fail validation; the host then keeps the previous policy. Validate against the [schema](needs.schema.json).

## What players feel

| State | Effect | Keys |
| --- | --- | --- |
| Food or Water at or below `LowLevel` | Moves at `LowMoveSpeedPercent`; stamina regenerates at `LowStaminaRegenPercent` | `LowLevel`, `LowMoveSpeedPercent`, `LowStaminaRegenPercent` |
| Food or Water at 0 | Moves at `EmptyMoveSpeedPercent`; loses `StarveDamage` health every `StarveIntervalSeconds`, never below `StarveMinHealth` (0 lets it kill) | `EmptyMoveSpeedPercent`, `Starve*` |
| Sprinting or jumping | Spends stamina; at 0 the player cannot sprint or jump until stamina is back to `StaminaRecoverAt` | `SprintDrainPerSecond`, `JumpCost`, `StaminaRecoverAt` |
| Resting | Stamina regenerates after `StaminaRegenDelayMs` | `StaminaRegen*` |
| Respawn | Food and Water raised to at least `RespawnLevel`; stamina full | `RespawnLevel` |
| Reconnect | Food and Water continue where they were, within `RememberMinutes` (host memory, cleared by a host restart); a player who left while dead comes back at least at `RespawnLevel` | `RememberMinutes` |

A need that is switched off has none of its effects and its meter is hidden. Food, water and the stamina total are decided by the host. Movement is simulated by the player's own game, as in Sandbox, so the slowdown and the sprint and jump limits are applied there by DarkRP Next's own component on top of Sandbox's player; the host charges stamina for the larger of what it observed and what the player reported, and logs implausible reports with the tag `[drn.survival.stamina]`.

## Apply changes

Run `rp_needs_reload` on the dedicated host (server console, host or admin). It reads `darkrp/needs.json`, `darkrp/food-approvals.json` and `darkrp/consumables.json`, and applies them to every player at once. If any file is invalid the command prints why and nothing changes. Changing a drain rate or switching a need restarts that need's interval from the next sample, so no time is charged twice. A restart of the scene also reads the files.

## Editor dev session

In the editor with `rp_dev_session 1`, survival runs the built-in defaults for your own pawn. `rp_dev_needs` sets it up for screen checks:

| Command | Effect |
| --- | --- |
| `rp_dev_needs` | Print food, water, stamina and the movement percentage |
| `rp_dev_needs food 10` (`water`, `stamina`, `all`) | Set a value, 0–100. `stamina 0` is exhausted |
| `rp_dev_needs off water` (`on`, `food`, `stamina`) | Switch one need off or on, as a server owner can |
| `rp_dev_needs freeze` / `thaw` | Stop or resume draining, so a value holds for a screenshot |
| `rp_dev_needs reset` | Everything full, on and draining |

Starvation in the dev session stops at 10 health, so it never kills.

## Food and drink values

What one unit restores comes from `darkrp/consumables.json` ([schema](consumables.schema.json), [example](consumables.example.json)), then the built-in table, then an older [food approval](FoodApprovals.md) (Food only). Built-in products are registered by the host and still need a price to be sold: merge [shop-prices.survival.json](shop-prices.survival.json) into `darkrp/shop-prices.json` and run `rp_shop_refresh` ([shop approvals](ShopApprovals.md)).

| Product | Kind | Food | Water | Stamina |
| --- | --- | ---: | ---: | ---: |
| `drn.apple` | food | 15 | 5 | |
| `drn.bread` | food | 25 | | |
| `drn.sandwich` | food | 40 | | |
| `drn.burger` | food | 60 | | |
| `drn.water` | drink | | 40 | |
| `drn.soda` | drink | | 25 | 15 |
| `drn.coffee` | drink | | 15 | 40 |

Eating or drinking takes one held unit through the same profile debit as discard. It does not need `AllowV4FoodDebits`; that flag still only gates the older preview-and-confirm meal offer.

## Older hunger fields

These still parse and keep their meaning.

| Optional field | Default | Accepted value |
| --- | --- | --- |
| `AllowV4FoodDebits` | `false` | JSON boolean for the separate version 4 inventory debit opt-in |
| `ShowFoodPicker` | `true` | JSON boolean for filtered food discovery while Needs is enabled. Does not authorize consumption. |
| `ShowFoodSuggestion` | `false` | JSON boolean for a requested suggestion from held food. Requires the picker, which defaults to on. |
| `ShowFoodInfo` | `true` | JSON boolean for information about approved food before purchase while Needs is enabled. Grants no purchase or debit permission. |
| `LowFullnessHint` | Off | Integer from 1 through 99 for a hint on an explicit private Needs read |
| `AllowLowFullnessReminder` | `false` | JSON boolean. Setting it to `true` requires `LowFullnessHint` in the same file. |

The [held food suggestion example](needs.suggestion.example.json) enables Needs and suggestions while keeping inventory debits off. A suggestion does not consume food. To disable the picker, also omit `ShowFoodSuggestion` or set it to `false`. A conflicting pair fails validation even when Needs is disabled.

The [reminder example](needs.reminder.example.json) opts into reminders at 20 points while leaving Needs and food debits disabled. For an existing city, copy only the reminder flag and set or keep your preferred threshold. Keep the threshold and omit the flag for private status hints alone. To remove the threshold, also omit the flag or set it to `false`.

Each read starts from defaults. For example, `{"SecondsPerPoint":120}` sets a two-minute interval and leaves the policy disabled. Field names are case-sensitive. Unknown or repeated keys, quoted values, nulls, fractions and exponent notation fail validation even while disabled. Schema tools may miss duplicate keys or numeric spelling.

## Back up before allowing version 4 debits

**Before enabling food debits, stop all writers and take a full, consistent backup of server DATA.** Include profiles, inventory and all associated journals, receipts and configuration. Verify that you can restore the complete backup in isolation. Leave the opt-in absent until you have a compatible recovery plan.

`DebitsEnabled` is true only when the accepted policy has both `Enabled` and `AllowV4FoodDebits` set to `true`. Existing files without the new key keep debits off even when tracking is enabled. The gate alone grants no items or permission to consume them. A rejected edit can leave an earlier opt-in in effect. To turn it off, omit the key or set it to `false` in a valid pair and verify a successful load.

**Older readers reject version 4 debit records.** Turning the flag off does not undo existing rows. After the first such write, keep a version 4 capable reader or stop writers and restore the complete matching pre-upgrade backup. Restoration loses later changes. Never truncate a journal or combine restored profiles with newer receipts. Older strict policy readers also reject the new key even when false. Use the matching legacy configuration when rolling back.

## Check Needs and food together

From the project root in PowerShell 7, run [Test-NeedsSetup.ps1](Test-NeedsSetup.ps1) with [PolicyReaders.Private.ps1](PolicyReaders.Private.ps1) beside it. Supply two existing local copies. The script validates both files before returning a single report. An invalid file stops that invocation without a partial report.

```powershell
$d = './Docs/Configuration'
& "$d/Test-NeedsSetup.ps1" -Needs "$d/needs.example.json" -FoodApprovals "$d/food-approvals.empty.json"
& "$d/Test-NeedsSetup.ps1" -Needs "$d/needs.example.json" -FoodApprovals "$d/food-approvals.example.json"
```

Both examples show `Enabled=True` (the default) and `SecondsPerPoint=120`. The sample sets both `ShowFoodPicker` and `ShowFoodInfo` to true, so the report shows `FoodPickerEnabled=True`, `FoodInfoEnabled=True` and `DebitsEnabled=False`. The [empty approvals](food-approvals.empty.json) give `ApprovalsEmpty=True` and `ConfiguredProducts=0`. The [apple example](food-approvals.example.json) gives `False` and `1` for those last two fields. Switching Needs off leaves the configured approvals intact. Food IDs and points still have to validate.

When `AllowV4FoodDebits` is present, the report also shows its value and the derived `DebitsEnabled` gate. Both default to false when omitted and the original output shape is preserved. These are file values only. The check never reads live settings, discovers products or enables gameplay. To check definitions separately, use the [food comparison](FoodApprovals.md#compare-two-approval-files-offline).

### Check configured products in local projects

On Windows with PowerShell 7.4 or later, add `-Project` to compare configured IDs with explicit local addon manifests. Keep [Get-PackInventory.ps1](../Addons/Get-PackInventory.ps1) in the sibling `Addons` folder. Use distinct `.sbproj` paths on a fixed local drive without links. For multiple projects, pass a comma-separated array.

```powershell
$d = './Docs/Configuration'
$setup = & "$d/Test-NeedsSetup.ps1" -Needs "$d/needs.example.json" -FoodApprovals "$d/food-approvals.example.json" -Project './Docs/Addons/OrchardTray/orchardtray_goods.sbproj'
$setup.ProductInventory | Format-Table
```

Expect `orchardtray.apple` with `Definitions=1` and `Presence=Available` even though Needs is disabled. The pear is present in the pack but absent from the approvals, so it has no row. Inventory checks leave the policy fields unchanged. Empty approvals give an empty inventory. Omitting `-Project` skips inventory checks.

- `Unmatched` means no listed product has that exact ID. Check for a renamed product or omitted project. A missing resource file referenced by a manifest instead stops the entire report.
- `Available` means exactly one serialized product definition matched. This does not verify mounts, dependency ordering, path conflicts, complete product metadata, shop approval or item use.
- `Ambiguous` means multiple definitions matched. Resolve the duplicate before relying on the mapping.

The check counts only listed product definitions. It never follows package dependencies or changes approvals. Invalid inventory input, even in the last project, stops the command before it emits a report.

## Private offline preflight

From the project root in PowerShell 7, run [Compare-NeedsPolicy.ps1](Compare-NeedsPolicy.ps1) with [PolicyReaders.Private.ps1](PolicyReaders.Private.ps1) alongside it. Supply existing private local copies without reformatting the JSON. For a fresh install, use the shipped disabled example as the baseline. This first command checks the example against itself.

```powershell
$d = './Docs/Configuration'
& "$d/Compare-NeedsPolicy.ps1" -Before "$d/needs.example.json" -Candidate "$d/needs.example.json"
```

Replace `-Before` with your current file path and `-Candidate` with the proposed file path. The comparison includes optional switches when either copy names them. Both `ShowFoodPicker` and `ShowFoodInfo` default to true. `AllowV4FoodDebits` defaults to false. All rows show `Default`, `Before`, `Candidate` and `Changed`. The shipped example matches all five listed defaults. A candidate of `{"SecondsPerPoint":120}` changes only the interval from that baseline, even while disabled. Against a current file with `Enabled` set to `true`, the same candidate switches it off because omitted fields revert to defaults.

The command reads both policies independently and writes nothing. A missing or invalid input stops the comparison before any rows appear. Check the indicated side, including exact key case and duplicates after JSON escape decoding. The server reader accepts initial absence and rejects deletion after accepting a file. This comparison checks existing files only and cannot verify the active snapshot, engine DATA path, decoding, permissions or gameplay. Use UTF-8 for the local copies.

## Worked interval, pause and reset

For an offline calculation, use `{"Enabled":true,"SecondsPerPoint":120}`. The example supplies the interval directly to a disposable [hunger session](../../Code/Roleplay/Modules/Needs/Server/HungerSession.Server.cs). This calculation uses no live player data. Use finite, nonnegative timestamps in seconds that never move backward. Keep the interval fixed throughout the example.

| Time in seconds | Action | Fullness | Active seconds carried forward |
| ---: | --- | ---: | ---: |
| 0 | First active sample sets the starting time | 100 | 0 |
| 150.5 | Count one full 120-second interval, then pause | 99 | 30.5 |
| 750.5 | Resume after 600 inactive seconds | 99 | 30.5 |
| 840 | Add 89.5 active seconds to complete the next interval | 98 | 0 |
| 855 | Add 15 active seconds | 98 | 15 |
| 900 | Reset the session before taking the next sample | 100 | 0 |

Pause at the last active sample to exclude disabled or disconnected time. The first sample after a pause establishes a new time origin. The [fullness calculation](../../Code/Roleplay/Modules/Needs/Server/HungerState.Server.cs) keeps fractional seconds across updates and bounds fullness from 0 to 100. A session reset clears both the elapsed remainder and the time origin. Reading `{}` resets the policy only and leaves any separate session untouched.

## Offline verification and recovery

The [server reader](../../Code/Roleplay/Configuration/NeedsPolicy.Server.cs) exposes `NeedsConfig.TryReload(out string error)` and `Current` for isolated checks. Use the same reader instance to verify retention.

1. Start with no file. The read succeeds with `false` and 60 without creating a file.
2. Supply `{"Enabled":true,"SecondsPerPoint":120}` in disposable storage. Expect the stored values to change together.
3. Try `{"Enabled":false,"SecondsPerPoint":0}`. Expect failure with both prior values intact. An unreadable file or deletion after an accepted file also fails. A failed first read leaves the disabled defaults in place.
4. Restore a valid file or supply `{}` and read again. An empty object restores all policy defaults. A blank file fails validation.

A failed read can preserve an earlier `true` value. Check the result before relying on a change. The reader keeps the last valid values in memory only.
