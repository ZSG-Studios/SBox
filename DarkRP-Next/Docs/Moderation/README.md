# Private session reports

## Player and staff commands

Run these commands in the connected client console, then close the console to use the panel.

| Command | Access | Result |
| --- | --- | --- |
| `rp_report` | Active player | Enter another active player's SteamID64 and a short reason in the form. Select **Send private report**. A receipt with an opaque ID confirms acceptance. |
| `rp_reports` or `rp_reports 2` | `drn.reports.read` | Show one open report, oldest first. Pages start at 1. The private panel shows the page, count, ID, reporter and target account IDs and reason. |
| `rp_resolve <id>` | `drn.reports.resolve` | Remove one open report using its 32 hexadecimal digits without dashes. Only the caller receives the outcome. |

Keep reasons out of chat and console commands. Console input can remain in history, including any ID entered for resolution. The ID grants no access by itself. Report handling sends no public notice or target alert and writes no report text to application logs. A staff member with read access can see reports about their own account.

Escape closes the panel. The form expires in five minutes and replies expire in 30 seconds. Losing application focus, leaving the session or opening another report panel also closes the view. A missed receipt leaves submission status uncertain. Repeating a report after cooldown can create another entry.

## Server rules

The dedicated host uses the RPC caller and current active scene. Both players need distinct connected accounts with ready character profiles when submitting. Staff also need an active profile. The target must be a positive decimal SteamID64 without spaces, signs or leading zeroes. Self, missing and offline targets fail. Character shutdown blocks operations.

The host checks the reason before trimming. Enter 1–240 UTF-16 code units including surrounding spaces. Blank text, angle brackets, control and format characters, line or paragraph separators and unpaired surrogates fail. Some emoji take two units. The receipt never echoes the reason.

Requests share the session's quarter-second gameplay throttle. Rapid or inactive calls may get no response. By default, submissions are enabled with 30 seconds between successful reports, three open reports per reporter and 128 open reports overall. The same capacity separately limits unexpired account cooldowns.

Each acceptance sets a real-time deadline for the account. A cooldown reply gives the full interval that applied when the previous report was accepted. For example, if a 45-second interval changes to one second after 40 seconds, the account still waits five more seconds. Only the next acceptance starts a one-second interval. Disconnect, resolution and policy reload leave the original deadline intact. Expired deadlines are pruned before counting available slots.

Open entries survive player departure and staff changes within the same scene. Resolution removes the entry and shifts later pages. Stale IDs cannot close the next entry. Resolution has no gameplay penalty. Replacing the scene manager or restarting the host drops all reports and cooldowns. There is no disk archive.

## Dedicated host admission policy

Place the optional [report policy example](../Configuration/report-policy.example.json) at `darkrp/report-policy.json` under the dedicated host’s `FileSystem.Data`. Run `rp_reports_reload` from the active dedicated host console and check for `Report admission policy loaded.` before relying on a change. The host can load the policy before the first player request. Neither `rp_settings_reload` nor `rp_staff_reload` reloads this file.

Otherwise, the first submission that passes the session and throttle checks triggers one load per scene manager. Opening a form, reading reports and resolving them do not trigger loading.

| File state | Admission after the attempt |
| --- | --- |
| No file on first load | Enabled defaults apply. The host writes no file. |
| Malformed or unreadable initial file | **Submissions remain enabled with default limits.** The host logs a warning. Correct the file and run `rp_reports_reload`. Subsequent requests do not retry the load. |
| Valid file | Replace the entire policy. Omitted fields take defaults. Use `{}` to reset. |
| Invalid edit, read failure or deletion after a file loaded | The preceding policy stays active, including any disable. Verify the warning and reload a corrected file. |

Use `{"Enabled":false}` to stop new submissions, including forms opened before the reload. Staff with the appropriate grant can still review and resolve open reports. Keep the disabled file in place across restarts. Each new scene manager starts with defaults until its first load.

For a small queue, use `{"CooldownSeconds":45,"PerReporter":1,"Capacity":2}`. Allowed ranges are 1–3,600 seconds, 1–128 per account and 1–1,024 capacity. The per-account limit cannot exceed capacity. Reducing limits never evicts open reports. Admission resumes for a reporter once their deadline passes and their open count, the total open count and the active cooldown count are each below their respective limits. Resolving an entry frees an open slot immediately while its cooldown can still occupy a slot.

## Access and revocation

Follow [server moderation roles](../Configuration/ModerationRoles.md). Read and resolution are independent grants. Each request checks its own grant on the host. Denial reveals no report details or count. A resolver without read access needs the ID from an authorized source.

Remove the assignment, run `rp_staff_reload` on the dedicated host, verify successful reload and test the next request. A failed reload can retain the last valid grants. Reloading an absent file or `{}` clears grants. Revocation cannot retract a reply already delivered or a copy retained by the recipient.

## QA scenarios

Use synthetic accounts and a unique harmless reason. Allow at least a quarter-second of game time between calls except when testing throttling.

1. Have A submit against B while C observes. Verify only A gets a receipt. Check chat, console history, server logs and unrelated clients for the reason. Check that a reader can select the ID and a long unbroken reason wraps. Verify focus loss, Escape, expiry and reconnect.
2. Attempt submission against A, an offline account and a target leaving while the form is open. Try blank, multiline, markup, malformed Unicode and 241 units through the server boundary. Expect no new record. Try exactly 240 valid units and verify one receipt.
3. Give C read only and D resolve only. C can read but cannot close. D cannot list but can close using the supplied ID. Retry the ID after page order shifts. Expect no further removal. Check malformed IDs, page zero, missing pages and unauthorized requests against both empty and populated queues.
4. Revoke each grant while connected and retry after reload and reconnect. Test invalid reload separately. Check a stale connection and a disabled character module cannot act. Re-enable and verify the original open entries remain until resolved or the scene ends.
5. With the default policy, resolve immediately, reconnect A and retry before and at 30 seconds. Check the fourth open entry from A fails. Fill 128 entries from distinct accounts within 30 seconds in simulation. Resolve one and verify a new reporter waits for cooldown capacity. Restart and expect an empty queue.
6. Start with malformed JSON. Verify the first submission warns once and uses defaults. Save the disabled example and try a player reload. Expect no change. Reload from the host and submit an already open form. Expect a private denial. Confirm C can still read and D can still resolve. Delete or corrupt the file and reload. Expect admission to remain disabled until a successful reset.
7. With two earlier reports still open and their cooldowns expired, accept a third from A under a 45-second interval. Reload with `{"CooldownSeconds":1,"PerReporter":1,"Capacity":2}`. Verify all prior IDs remain readable. Resolve enough entries to free space, reconnect and retry just before and at the original deadline. Verify the old interval in the denial and the new one after the next acceptance.
