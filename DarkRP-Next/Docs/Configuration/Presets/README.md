# Small city with the Harbor map override

For a fresh city, use [Small city](small-city.json) as `darkrp/settings.json` under the dedicated host’s `FileSystem.Data`. For an existing city, [back up and merge](../README.md#presets-and-migration) the two fields to retain other custom settings. Replacing the whole file resets omitted fields to built-in defaults before the map override applies.

| Effective settings | MaxProps | DisconnectGraceSeconds | DeliveryPay |
| --- | ---: | ---: | ---: |
| [Built-in defaults](../settings.example.json) | 50 | 180 | 75 |
| Small city alone | 20 | 90 | 75 |
| Small city with [Harbor](../Maps/harbor.json) | 20 | 150 | 110 |

Harbor changes only disconnect grace and delivery pay. The prop limit stays at 20. Neither example sets module switches. On a fresh install, Characters, Jobs, Communication and Moderation therefore remain enabled. Existing custom switch values can differ.

## Compare private copies offline

From the project root in PowerShell 7, run [Compare-Settings.ps1](../Compare-Settings.ps1) with local file paths. It reads the [shipped defaults](../settings.example.json), [schema](../settings.schema.json) and supplied files without writing or querying a host.

```powershell
$d = './Docs/Configuration'
& "$d/Compare-Settings.ps1" -Base "$d/Presets/small-city.json" -Map "$d/Maps/harbor.json" | Format-Table
```

Omit `-Map` to model an absent override. An explicitly supplied path must exist. `Base` shows the value after applying the operator file. `Effective` includes the map. `Origin` identifies the last layer that supplied the key, even when that layer repeated an earlier value. The default output shows only effective differences from shipped defaults. Add `-All` before the pipe to include unchanged keys. No rows on a successful comparison means no effective differences.

Expect three rows. `MaxProps` comes from Base (20), while `DisconnectGraceSeconds` (150) and `DeliveryPay` (110) come from Map. The comparison covers the settings and all individual module switches in the shipped schema. It rejects duplicate or unknown keys, incorrect types and out-of-range values. Use the schema and defaults shipped with the same version. Map discovery and separate policy files are outside this comparison.

Both files must validate before any rows appear. To check this offline, use a disposable copy containing `{"MaxProps":20,"Modules":{"Jobs":"false"}}` in either position with a valid file in the other. Expect a terminating error identifying the layer and no rows, even with `-All`. Use the JSON boolean `false` without quotes and rerun. A failed comparison tells you nothing about the active server snapshot.

### Map-only changes and resets

Use the shipped defaults as the base to isolate Harbor. Then reverse the exercise by applying the complete defaults as a **comparison-only** override over Small city. Keep that full override out of the host map directory because it replaces every base setting.

```powershell
$d = './Docs/Configuration'
& "$d/Compare-Settings.ps1" -Base "$d/settings.example.json" -Map "$d/Maps/harbor.json" | Format-Table
& "$d/Compare-Settings.ps1" -Base "$d/Presets/small-city.json" -Map "$d/settings.example.json" -All |
    Where-Object { $_.Key -in 'MaxProps','DeliveryPay','Modules.Jobs' } | Format-Table
```

The first command shows only the two Harbor changes. In the second, Map restores `MaxProps` from 20 to 50 and repeats `DeliveryPay` (75) and `Modules.Jobs` (`true`). All three show `Origin = Map` and `Changed = False`. Without `-All`, the second comparison returns no rows. A sparse map with only `{"Modules":{"Jobs":true}}` restores Jobs if the base disabled it and leaves every other base switch alone.

## Verify the selected map

1. Check `rp_settings_status` in the dedicated host console. Use the [actual loaded map ID](../README.md#map-selection-and-overrides), including after fallback. For example, if status reports `Map = 4100000001`, copy Harbor to `darkrp/maps/4100000001.json`. The filename `harbor.json` is an example label.
2. For that selected map, run `rp_settings_preview`. Starting from Small city alone, expect delivery pay to rise from 75 to 110 and grace from 90 to 150 seconds. Check the effective switches separately in status.
3. Run `rp_settings_reload` and confirm the values with `rp_settings_status`. To roll back, restore the map override from backup. If there was no override before, remove the example or replace it with `{}`. Preview and reload again.

## Check chat and staff policies separately

These files live under `darkrp/` alongside `settings.json`. Keep their fields out of presets and map overrides. Main settings preview and reload cover only the operator settings and selected map. Use the dedicated host command for each separate file.

| Policy | Fresh behavior with no file | Apply edits |
| --- | --- | --- |
| [roleplay-chat.json](../RoleplayChat.md) | Proximity reaches 600 world units. Same-job `/team` chat spans the scene. They share a 1,000 ms cooldown and a line limit of 256 UTF-16 units, further capped at 255 by the platform. | `rp_chat_reload` |
| [moderation-roles.json](../ModerationRoles.md) | Nobody has staff grants. The [unassigned example](../moderation-roles.example.json) also leaves every member list empty. | `rp_staff_reload` |
| [staff-messages.json](../StaffMessages.md) | Delivery is disabled. Defaults are 240 UTF-16 units and 3,000 ms. Enabling delivery also requires `drn.staff.message` for each sender and recipient. | `rp_staff_messages_reload` |
| [report-policy.json](../ReportPolicy.md) | Submissions are enabled, with 30 seconds between accepted reports, three open per reporter and 128 total. | `rp_reports_reload` |

For an [unstaffed first install](../FirstInstall.md#prepare-the-server-files), explicitly install the [disabled report policy](../report-policy.disabled.json) and confirm a successful reload. Empty staff assignments leave submissions open. Restoring `{}` in the report policy enables submissions again.

## Willow Quay advisory poll rehearsal

Use the three civic files below together in a fresh disposable copy of `darkrp/`. Keep them separate. The [Willow Quay proposal](../../../Examples/Addons/WillowQuay/Assets/willowquay/polls/riverside.drnpoll) must also be available through trusted discovery for an actual poll.

- [settings.json](willow-quay/settings.json) enables Characters, Voting and the proposal directory. Two supporters meet the display target. Only the host opens the poll with `rp_poll_open willowquay.riverside`. The [Civic votes](civic-votes.json) timing and quorum apply here too, with 90 seconds and 60% turnout.
- [proposal-approvals.json](willow-quay/proposal-approvals.json) approves the exact question and four ordered choices. [Compare the wording offline](../README.md#compare-proposal-reviews-offline) using this file as the candidate. Expect `ExactMatch`.
- [ballot-reminder.json](willow-quay/ballot-reminder.json) allows a player to request one private reminder 15 seconds before close, 75 seconds into this poll. Turnout shows aggregate participation only. Nobody is subscribed automatically. This preset keeps up to three advisory results in memory. Elections are excluded and each result still expires under `VoteResultSeconds` (300 seconds by default). If testing with a map override, check that the effective poll duration still exceeds 15 seconds.

The target grants no voting rights and meeting it never opens a ballot.

### Optional Willow Quay chat and emotes

For the combined rehearsal, add these two files alongside the three civic files in the same disposable copy. Keep Characters and Communication enabled. The civic preset inherits Communication from the defaults.

- [roleplay-chat.json](willow-quay/roleplay-chat.json) gives ordinary chat, `/me` actions and `/do` scene descriptions a range of 250 world units, `/whisper` 120, same-job `/team` 500 and `/yell` 1,200. The preview shows `TeamRange = 500` alongside `ProximityRange = 250`. The shared cooldown is 1,000 ms and the separate yell cooldown is 15 seconds. Each recipient must explicitly opt in to receive one-to-one `/aside` text within 250 units. The five-minute window (300 seconds) starts at opt-in. Installing this policy opts nobody in.
- [emote-menu.json](willow-quay/emote-menu.json) uses the [bilingual menu example](../emote-menu.example.json) unchanged. Its two text choices are `city.greet` (Say hello / Saluer) and `city.thanks` (Give thanks / Remercier). Loading the menu sends no messages.

Preview the [chat settings](../RoleplayChat.md) offline from the project root in PowerShell 7.

```powershell
./Docs/Configuration/Preview-RoleplayChat.ps1 -Path ./Docs/Configuration/Presets/willow-quay/roleplay-chat.json
```

Discard the disposable copy after rehearsal.
