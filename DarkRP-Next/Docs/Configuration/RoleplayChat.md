# Roleplay names and chat

Place the optional `darkrp/roleplay-chat.json` file in server `FileSystem.Data`. It applies across maps. Use the [default example](roleplay-chat.example.json) or [short-range example](roleplay-chat.local.json) and check it against the [schema](roleplay-chat.schema.json). The dedicated host loads the policy on first use, which can include a temporary pause before the first message. Only the dedicated host can apply edits with `rp_chat_reload`. The command can load the policy while chat is disabled. Check the effective map switches separately with `rp_settings_status`.

| Key | Default | Inclusive bounds | Meaning |
| --- | ---: | ---: | --- |
| `MinNameLength` | 3 | 1–64 | Shortest roleplay name |
| `MaxNameLength` | 32 | 1–64 | Longest roleplay name |
| `MaxMessageLength` | 256 | 1–512 | Longest nonempty message |
| `MaxChatPauseMinutes` | 60 | 1–60 | Maximum duration requested by `rp_chat_pause` for a new pause or extension |
| `ProximityRange` | 600 | 1–5,000 | Maximum distance in world units |
| `TeamRange` | 0 | 0–5,000 | Zero keeps same-job chat scene-wide. Positive values set an independent radius in world units. |
| `AllowAsides` | false | true or false | Permit one-to-one `/aside` text at ordinary proximity only when the recipient opts in for this session |
| `AsideReceptionSeconds` | 0 | 0 or 30–3,600 | After opt-in, zero lasts for the session. A positive window requires `AllowAsides` set to true. |
| `AllowSceneDescriptions` | false | true or false | Allow nearby `/do` scene descriptions within ordinary proximity, independently of `/me` |
| `AllowLocalActions` | false | true or false | Allow explicit local `/me` text within ordinary proximity |
| `WhisperRange` | 0 | 0–`ProximityRange` | Zero disables whispers (the sender is told whispers are off). Positive values include the boundary in world units. |
| `YellRange` | 0 | 0 or `ProximityRange` + 1 through 5,000 | Maximum distance in world units for explicit `/yell` text only |
| `YellCooldownSeconds` | 10 | 1–120 | Separate minimum interval between yells in seconds |
| `MessageCooldownMilliseconds` | 1,000 | 100–60,000 | Minimum interval between accepted messages |

Use exact field names, plain integers for numeric fields and unquoted booleans for `AllowSceneDescriptions`, `AllowLocalActions` and `AllowAsides`. Each field is optional. Omitted fields inherit the built-in defaults on every load. The minimum name length cannot exceed the effective maximum. For example, setting only `MaxNameLength` to 2 conflicts with the default minimum of 3. The loader also rejects repeated keys and decimal notation, which schema checks alone may miss.

The short-range example inherits the 3–32 name limits. It sets the message limit to 128 UTF-16 units, the proximity radius to 250 world units and the shared cooldown to 1,500 ms (1.5 seconds). It leaves team chat scene-wide.

## Preview an opt-in whisper range

From the project root in PowerShell 7, preview the [whisper example](roleplay-chat.whisper.json) with the [local reader](Preview-RoleplayChat.ps1).

```powershell
./Docs/Configuration/Preview-RoleplayChat.ps1 -Path ./Docs/Configuration/roleplay-chat.whisper.json
```

Expect a whisper radius of 120 and ordinary proximity of 600, with the default cooldown and message limits. Team chat remains scene-wide. The preview reads a complete candidate without querying the host. It checks the two distances together, which the schema alone cannot do for a custom proximity range. A radius of 250 accepts whispers up to 250 and rejects 251 in either field order. Omit `WhisperRange` or set it to zero to disable whispers.

To preview local actions alone, use [roleplay-chat.actions.json](roleplay-chat.actions.json) with the same `-Path` parameter. It enables `/me` text while leaving whispers off, proximity at 600, the message limit at 256 and the cooldown at 1,000 ms. To allow both features, add `"AllowLocalActions": true` to the whisper example. Actions still use ordinary proximity. To enable only scene descriptions, preview `{"AllowSceneDescriptions":true}`. Expect `AllowLocalActions` to remain false. Willow Quay enables both at 250 world units.

For the [default example](roleplay-chat.example.json), the preview shows `AllowAsides` as false. Setting it to true lets each recipient opt in separately. The [Willow Quay example](Presets/willow-quay/roleplay-chat.json) gives each recipient five minutes from explicit opt-in. Loading a policy never opts anyone in. The preview shows only server policy. Neither the whisper nor the yell radius changes the ordinary proximity limit for `/aside`.

## Preview an opt-in yell range

Run the same preview with `-Path ./Docs/Configuration/roleplay-chat.yell.json`. The [yell example](roleplay-chat.yell.json) allows `/yell` up to 1,200 world units with a 15-second cooldown. Ordinary chat still reaches 600 units with a shared cooldown of 1,000 ms. Setting only the cooldown leaves yelling off.

Use zero or omit `YellRange` to disable yelling. The preview and server reject a positive range at or below ordinary proximity, even if the schema accepts the custom pair. At 5,000 units of ordinary proximity, yelling must stay off.

## Text rules

Length counts UTF-16 code units. A supplementary character uses two units. Both names and messages must be nonempty, NFC-normalized, single-line plain text. Use ordinary spaces inside text. Leading or trailing spaces, other whitespace, control or format characters, malformed surrogate pairs and angle brackets fail validation.

Names need at least one Unicode letter and cannot contain consecutive spaces. Messages can contain consecutive interior spaces and can consist of digits. The validator never rewrites or truncates the submitted text. The name limits belong to a separate validator. The native chat handler checks message text and keeps the platform identity. Reloading the policy does not rename players or change who can speak based on display name.

## Loading and recovery

Run `rp_chat_reload` from the dedicated host console and look for `Roleplay chat policy loaded.` An absent initial file uses defaults. An invalid first load logs a warning and leaves defaults active. Further messages do not retry the read. After a successful file load, deletion, read errors and invalid edits preserve the previous policy. Correct the file and run the command again. Save `{}` and run `rp_chat_reload` to restore defaults. Use `rp_settings_reload` for module switches. It does not read the chat file.

## Public chat timeouts

Keep the optional `darkrp/chat-timeouts.json` in private dedicated server DATA. Start with the [empty example](chat-timeouts.example.json) and [schema](chat-timeouts.schema.json). Each key is a canonical individual SteamID64 string. Each value is a UTC deadline such as `2027-01-15T18:30:00Z`. Use whole seconds, uppercase T and Z, and a valid calendar date. The host accepts up to 1,024 unique entries and 65,536 UTF-16 units of JSON. Expired entries still count toward the file limit.

Use `rp_chat_reload` and check for `Chat timeouts loaded.` separately from the ordinary policy result. Both files load on first chat use and reload independently. A missing or invalid first list leaves file timeouts off. A failed replacement or deletion keeps the previous list for this host session. Correct the file and reload, or load `{}` to clear all file timeouts. Remove one key and reload to lift just that file restriction. A restart reads the files afresh.

### Preview file timeouts

Run `rp_chat_timeout_preview` in the dedicated host console before reloading. It compares the proposed file with the last accepted list at one UTC instant. It reports anonymous counts only. The preview leaves both policies and temporary pauses unchanged and sends no player notices.

An active deadline replacing an expired entry counts as added. A different deadline counts as changed when both are active. Removing an active key or replacing its deadline with one at or before the sampled time counts as removed. The expired count includes every expired entry in the proposed file. A longer temporary pause can still determine a player's effective restriction.

A missing file after an accepted load retains the list on reload. Preview `{}` to see how many active file restrictions would be cleared. Correct invalid or unreadable files before applying them.

### Temporary host pauses

From the dedicated host console, use `rp_chat_pause <SteamID64> <minutes>` with one exact active player account and a whole number from 1 through `MaxChatPauseMinutes`. The player must have a current profile. Repeating a pause can extend its deadline. Use `rp_chat_resume <SteamID64>` to remove the temporary pause, even after the player disconnects.

For example, set `"MaxChatPauseMinutes": 10` and run `rp_chat_reload`. A request for 11 minutes is rejected and the console shows the accepted range. An existing 30-minute pause keeps its deadline. You can still shorten it to 15 minutes with `rp_chat_shorten_number` if more than 15 minutes remain. The cap leaves file timeouts unchanged.

Run `rp_chat_pause_list [page]` to see the active maximum and temporary pauses by number. **Retained above current maximum** means the time left exceeds the current cap. The marker disappears once the remaining time reaches the cap. The list rounds remaining minutes up and omits account IDs.

The later of the file and temporary deadlines controls public sending and private status. Removing one leaves the other in effect. Temporary pauses follow the account across reconnects and survive `rp_chat_reload`. They end when the host scene manager is replaced and never write to DATA. The host prunes expired entries on edits and accepts up to 1,024 simultaneous temporary pauses. Players can check the effective deadline through `rp_help` → Communication → Check my chat timeout.

Until the dedicated host clock reaches the deadline, the account cannot send proximity or team broadcasts, including whispers, yells, actions, emotes and scene descriptions. At equality the timeout ends without a reload. Reports, staff help, private commands and consent-based one-to-one asides remain available under their own rules. Existing platform filtering and blocking still apply.

### Numbered pauses

Use `rp_chat_pause_expiring [page]` in the dedicated host console to review up to eight active temporary pauses per page, starting at page 1. The earliest exact temporary deadline comes first. Equal deadlines use ascending pause numbers. Rounded minutes and overlapping file timeouts do not affect the order. Use `rp_chat_pause_list [page]` for numeric order.

Run `rp_chat_pause_list` in the dedicated host console. For a row marked `#27`, enter `rp_chat_status_number 27` without the hash or leading zeros. This private lookup works while the pause is active, even if the player is offline. It shows the same [UTC deadlines and edit options](#review-one-account) as the account lookup without printing the account ID, changing the pause, reloading files or notifying the player.

| Command | Effect on the temporary pause |
| --- | --- |
| `rp_chat_check_duration <number> <minutes>` | Preview a deadline 1–60 whole minutes from now. Shows whether it would shorten, extend or leave the pause unchanged, and whether a file timeout lasts longer. Leaves the pause number intact and sends no notice. |
| `rp_chat_extend_number <number> <minutes>` | Set a strictly later deadline measured from now. Requires an active player with a current profile and 1 through `MaxChatPauseMinutes` whole minutes. |
| `rp_chat_shorten_number <number> <minutes>` | Set a strictly earlier deadline measured from now, using 1–60 whole minutes. Works offline. |
| `rp_chat_check_resume <number>` | Preview removal even while the player is offline. An active file timeout shows its UTC deadline and remaining seconds rounded up. The number stays valid and no notice is sent. |
| `rp_chat_resume_number <number>` | Remove the temporary pause, including while offline. Any active file timeout remains. |

For example, with two minutes left and a ten-minute maximum, use `rp_chat_check_duration 27 5` to preview an extension. To apply it, run `rp_chat_extend_number 27 5`. The edit rechecks the current pause and measures five minutes from execution. Use the replacement number printed after an extension or shortening. Expired, removed and replaced numbers cannot be reused.

### Review one account

Run `rp_chat_timeout_status <SteamID64>` in the dedicated host console, including for an offline account. The reply shows temporary, file and effective UTC deadlines. A deadline at or before the current instant is inactive. The command reads only the host's current snapshot. It never reloads, prunes, resumes or lists accounts.

For an active temporary pause, the status also shows whether you can shorten or extend it at that instant. Shortening by pause number requires more than one minute remaining and works offline. Extending requires one active player with a current profile and less time remaining than the maximum. These checks use exact deadlines. A longer file timeout can still determine when public chat resumes.

**File unavailable** means the host has yet to load the file or the initial load failed. **Inactive** can mean the optional file was absent at load, the loaded list has no matching entry or its deadline has passed. A failed replacement is marked **last valid list retained** and its unexpired deadlines still apply. Use `rp_chat_reload` to apply a corrected file, then check again.

## Native chat integration

Use the native **game** text channel. Party chat follows separate platform routing. Characters and Communication must both be enabled for proximity and team delivery. Jobs is also required for team chat. All three default to enabled. Disabling Communication suppresses both modes without redirecting messages to global chat. The [host handler](../../Code/Roleplay/Modules/Communication/Server/GameManager.Chat.Server.cs) limits delivery to living players with current profiles and preserves earlier recipient restrictions. System notifications without a sender are unaffected.

- **Proximity** uses the sender’s world position. At the default range, a recipient 600 units away qualifies and one 601 units away does not. The allowed range is 1–5,000 units. Jobs can be disabled for this mode.
- **[Team chat](../TeamChat.md)** requires Jobs and the same current job in the active scene. Use lowercase `/team` followed by one ordinary space and the message. The [English and French guide](FirstInstall.md#check-the-city-guide-and-language) uses the same prefix in both languages. For example, type `/team Meet at the north entrance` or `/team Rendez-vous à l’entrée nord`. Recipients see the prefix.
- **Team recipients** must share the same current job ID regardless of display name. With `TeamRange` omitted or zero, distant teammates can qualify. In the [Willow Quay preset](Presets/willow-quay/roleplay-chat.json), teammates at 500 units meet the distance check and those at 501 do not. Ordinary chat still reaches 250 units. A nearby player in a different job cannot receive team chat. Citizens share a job. A malformed reserved prefix such as `/TEAM hello` is suppressed. A typo such as `/tem hello` can reach nearby players.
- **Shared limits** apply to both modes. The host measures the current cooldown from the last accepted message on the connection. The default is 1,000 ms. Changing modes does not reset it. A policy reload applies the new interval to the same last accepted send.
- **Message length.** The host checks the full team line and its body separately. The default roleplay maximum is 256 UTF-16 units. The [platform configuration](../../ProjectSettings/Platform.config) caps the line at 255, leaving at most 249 for the body after `/team `. The six-unit prefix leaves at most 122 units for the body with the short-range example. A configured maximum below seven leaves no room for a valid team message.

Native rate limits, blocking and filtering still apply. If no other eligible teammate is online, the sender may see only their own message. Accepted game chat can appear in the dedicated console. Keep private reports out of both modes.

## Validation cases for QA

1. Start with an unknown field. Expect false and the defaults above. Load the short-range example. Expect names of 3–32 units, messages up to 128 units, a range of 250 and a cooldown of 1,500 ms.
2. Check distances 250 and 251. Only 250 is in range. Check elapsed times 1,499 and 1,500 ms. Only 1,500 meets the interval. Negative values, infinity and NaN must fail.
3. With defaults, accept `Zoë` and reject `Jo`, a digits-only name, two adjacent spaces in a name, a line break, an unmatched surrogate or decomposed text. Check exact length boundaries with supplementary characters.
4. Try an inverted name range, duplicate key, wrong capitalization, string, fraction, zero `ProximityRange` and cooldown of 99 separately. After each rejection, verify the last good snapshot remains usable. Remove the file, restore it with `{}` and confirm defaults return only on successful reload.
