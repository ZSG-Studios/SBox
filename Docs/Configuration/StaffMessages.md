# Staff message policy

**Disabled by default.** Run [`rp_settings_doctor staff-messages`](SettingsDoctor.md#check-staff-messages-before-reload) in the active dedicated host console to preview the replacement policy. Apply it with `rp_staff_messages_reload` and check for `Staff messaging policy loaded.` The host otherwise attempts its first load when a permitted sender submits. Reload applies the delivery switch and limits. It grants no roles. Check the file as well as the success log because loading disabled defaults also succeeds.

## Operator settings

Prepare `darkrp/staff-messages.json` in dedicated server `FileSystem.Data`. Start with the [defaults](staff-messages.example.json) or the [enabled example](staff-messages.enabled.json) and validate against the [schema](staff-messages.schema.json).

| Key | Default | Accepted values |
| --- | --- | --- |
| Enabled | false | true or false |
| AllowReviewRequests | true | true or false, effective only when Enabled is true |
| MaxMessageLength | 240 | 1–512 UTF-16 code units |
| MessageCooldownMilliseconds | 3,000 | 500–60,000 ms per sender between accepted messages |

Use exact keys, JSON booleans and plain integers. Duplicate fields, unknown keys, decimal and exponent forms fail validation. Each successful load replaces the policy. Omitted fields take defaults. Messages must be nonempty NFC text on one line. Only ordinary interior spaces are permitted as whitespace. Angle brackets, controls, format characters and malformed UTF-16 fail. The policy never trims or truncates.

## Enable delivery

1. Confirm Characters and Moderation are enabled in `rp_settings_status`. Both are [on by default](settings.example.json).
2. Assign `drn.staff.message` to each intended sender and recipient in [moderation roles](ModerationRoles.md). The [role example](moderation-roles.example.json) gives the dispatcher this capability but leaves every member list empty. Host status and report permissions confer no messaging access. Run `rp_staff_reload` on the dedicated host and confirm `Moderation assignments loaded.` A rejected change can leave previous grants active.
3. Install the enabled example and run `rp_settings_doctor staff-messages`. Confirm a 160-unit limit and 5,000 ms (5 seconds) between accepted sends before running `rp_staff_messages_reload`. Neither `rp_settings_reload` nor `rp_staff_reload` reads this file.

[Report admission](ReportPolicy.md) is independent. Closing submissions with `rp_reports_reload` leaves staff messaging available if otherwise enabled. Turning off Moderation or Characters blocks both services.

For ordinary staff chat without report assistance broadcasts, set `"AllowReviewRequests": false` in the enabled example. Keep the other three fields and preview before reload. A replacement containing only `{"AllowReviewRequests":false}` disables messaging and resets both limits to defaults. Omitting the switch permits review requests again when messaging is enabled. Staff still need the relevant permissions.

## Integration and recovery

An absent or invalid initial file leaves messaging disabled. After an error, fix the file and run `rp_staff_messages_reload`. Further submissions do not retry the load. After a successful file load, deletion, read errors and invalid edits retain the prior policy, **including an enabled state**. Load `{}` or `{"Enabled":false}` and confirm success to disable.

## Recipients and cooldowns

The host checks each participant’s current connection, ready profile and `drn.staff.message` grant. It rechecks the sender before each delivery and stops if the sender loses eligibility. Each eligible recipient, including the sender, sees the sender’s account ID and message. Seeing your own copy does not confirm that anyone else received it. Revoking a role cannot recall an update already delivered.

Staff sends share a 0.25-second request throttle with report actions. The separate message cooldown runs from the last accepted send on that account. Reconnecting in the same scene preserves that timestamp. Reloading applies the new interval to it. The server keeps no message history for replay.

## Compose and read

On a connected client, run [`rp_staff`](../StaffMessages.md) without arguments. Type in the composer and select **Send to staff**. Keep message text out of chat and console history. The composer checks plain text up to 512 UTF-16 units. The host enforces the configured limit, which can be lower.

- With the composer closed, a private notification hides the text. Reopen `rp_staff` to read **Private updates**, including any denial or cooldown response.
- The focused client keeps the latest three updates, newest first, for up to 60 seconds each. The draft expires after five minutes. Sending a locally valid draft or closing with **Esc** clears the draft and current updates, even if the host later rejects the send.
- Losing application focus or changing sessions can discard the draft and updates. Reconnecting starts with an empty inbox.

## QA reproduction

1. Use two eligible authorized accounts and an observer without the grant. With defaults, deny even a valid first message. Load the enabled example. Use separate simulated trials for 160 versus 161 units and 4,999 versus 5,000 ms since acceptance so the request throttle cannot mask the boundary. Only the shorter text and the full interval pass. A different sender has an independent first send.
2. Try a malformed disable, a read error and deletion. Expect the enabled snapshot to survive. Reload `{}` and expect denial.
3. Restore the enabled example, reload it and confirm a baseline delivery. Remove the recipient grant and reload roles. Wait for the sender cooldown before sending again. Confirm no delivery to that account or an uninvolved observer. Revoke the sender before submission and verify denial, including after reconnect. Check that a previously delivered copy can remain visible until cleared or expired.
