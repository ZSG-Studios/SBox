# Session report policy

On the active dedicated host console, run `rp_reports_reload` and look for `Report admission policy loaded.` This applies the file to the current scene, including before any player submits a report. Neither `rp_settings_reload` nor `rp_staff_reload` reads this file. See [private session reports](../Moderation/README.md) for the player form and staff commands.

Prepare the optional server file `darkrp/report-policy.json` under `FileSystem.Data`. Start with the [default example](report-policy.example.json) or the [disabled example](report-policy.disabled.json). Validate it against the [schema](report-policy.schema.json).

| Key | Default | Allowed values | Meaning |
| --- | --- | --- | --- |
| Enabled | true | true or false | Allow new submissions subject to all server checks |
| ShowMyReports | true | true or false | Show the reporter their own open count and limit |
| ShowReportWait | true | true or false | Include the remaining wait only when personal status is visible |
| AllowHelpUpdates | true | true or false | Let reporters update whether they still need help when Enabled and ShowMyReports are both true |
| AllowWithdrawal | true | true or false | Let reporters withdraw their own eligible open reports when Enabled and ShowMyReports are both true |
| AllowClarifications | true | true or false | Allow new staff requests for details and reporter clarifications when Enabled and ShowMyReports are both true |
| AllowStaffQueueAlerts | true | true or false | Permit a reviewer to opt in to private alerts for new unclaimed reports during this session |
| AllowStaffGuidance | true | true or false | Permit manual help topics on claimed cases when Enabled and ShowMyReports are both true |
| ClaimLifetimeSeconds | 0 | 0 or 60–86,400 | [Time limit for new staff claims](#staff-claim-lifetime) in seconds. Zero disables expiry. |
| AllowClaimRenewal | false | true or false | Permit one manual renewal of the reviewer's own active timed claim when Enabled is true and ClaimLifetimeSeconds is positive. |
| MaxClaimsPerStaff | 0 | 0–1,024 | [Simultaneous claims per reviewer](#simultaneous-claims-per-reviewer). Zero means unlimited. |
| CooldownSeconds | 30 | 1–3,600 | Seconds after an accepted report before that account can submit again |
| PerReporter | 3 | 1–128 | Maximum open reports submitted by one account |
| OneOpenPerTarget | false | true or false | Limit each reporter to one open case about each reported account |
| Capacity | 128 | 1–1,024 | Maximum open reports and, separately, maximum unexpired account cooldowns |

Use `{"ShowReportWait":false}` to keep the personal count visible while hiding the wait, or `{"ShowMyReports":false}` to hide both. Keep any custom submission settings alongside these fields. Neither option changes staff access, report admissions or cooldown deadlines.

For manual review only, set `"AllowStaffQueueAlerts": false` alongside your existing settings and run `rp_reports_reload`. This blocks staff queue alerts while leaving submissions, personal status and staff permissions unchanged. Reviewers with `drn.reports.read` can still check `rp_reports`. Resolution still requires its separate grant. The disabled example also turns off new submissions.

On builds with staff queue alerts, setting the flag to `true` or omitting it permits opt-in only. It grants no permissions and subscribes nobody automatically. Reviewers must opt in for each session. A queue alert is a private prompt to check for work. It contains no report ID, account or reason and does not claim a report.

Set `"OneOpenPerTarget": true` to block a new report while the same reporter has an open case about the same account. Other reporters can still report that account. Existing cases stay open. Once all cases for the pair close, the usual cooldown and capacity limits still apply. For an explicit setting, `rp_settings_doctor reports` shows its proposed effective value and `rp_settings_status` shows the value after reload. It is ineffective when reporting is disabled. Omission leaves the limit off and omits the field from diagnostics.

With reporting enabled and `{"OneOpenPerTarget":true,"ShowMyReports":false}`, a repeat submission tells the reporter that a case is already open. They receive no new receipt and cannot look up the original case themselves. An authorized reviewer can use `rp_reports` to find the existing case. Expiry of a staff claim leaves that case open, so the same pair still triggers the refusal.

Each load replaces the whole policy. Omitted fields take defaults. Use exact keys, JSON booleans and plain integers. The loader rejects duplicate keys, decimal and exponent spelling, and an effective `PerReporter` greater than `Capacity`, even when disabled. Schema validation alone cannot enforce all of these rules. For a capacity of two, set `{"PerReporter":1,"Capacity":2}` because the default per-account limit is three.

## Who can submit and review

Keep Characters and Moderation enabled for submission, reading and resolution. Both are [enabled by default](settings.example.json). Use a connected client with a ready profile for these commands. Allow at least 0.25 seconds between requests, independently of the longer submission cooldown.

| Client command | Access and result |
| --- | --- |
| `rp_report` | Opens the form. Enter another online player’s SteamID64 and a nonblank, single-line reason of at most 240 UTF-16 units. Both profiles must be ready when sending. No staff grant is required. |
| `rp_reports` or `rp_reports 2` | Requires `drn.reports.read`. Shows one open report, oldest first, starting at page 1. The reviewer sees both account IDs and the reason. |
| `rp_resolve <id>` | Requires `drn.reports.resolve`. Use the 32 hexadecimal digits from the report ID without dashes. Resolution removes that entry and shifts later page numbers. |

The [role example](moderation-roles.example.json) assigns nobody. Its reviewer role grants only read access. Staff messaging and host status grant neither report capability. Apply [role changes](ModerationRoles.md) separately with `rp_staff_reload` on the dedicated host. The server checks grants on each staff request.

## Staff claim lifetime

To give reviewers 15 minutes per new claim, merge `"ClaimLifetimeSeconds": 900` into `darkrp/report-policy.json`. Run `rp_reports_reload` on the dedicated host and check for `Report admission policy loaded.` A rejected reload keeps the previous lifetime and all other accepted settings.

The server captures the lifetime when staff claim a specific report or take the oldest available case. Reading the case or repeating the claim does not extend its deadline. Expiry releases the claim for another reviewer. The report stays open with its history and reporter progress intact.

Set the value to `0` or omit it and reload to remove the time limit for future claims. Existing timed claims keep their deadlines. Existing untimed claims stay untimed when you enable a limit. The submission cooldown is independent.

### Optional claim renewal

On builds with renewal support, merge these fields into your existing policy and run `rp_reports_reload`. Keep any other custom values in the file.

```json
{
  "Enabled": true,
  "ClaimLifetimeSeconds": 900,
  "AllowClaimRenewal": true
}
```

An authorized reviewer who claims a report at 10:00 has until 10:15. Renewing at 10:12 moves the deadline to 10:27. Renewal uses the original claim duration once, starting at the time of renewal. It grants no permissions and cannot revive an expired claim or add a deadline to an untimed claim.

To stop future renewals while keeping timed claims, set `"AllowClaimRenewal": false` or omit that key and reload successfully. Existing deadlines, including the 10:27 deadline above, stay in place. Setting `Enabled` to false or `ClaimLifetimeSeconds` to zero also blocks renewal. A failed reload leaves the previous policy in effect.

If a reviewer sees “Claim renewal unavailable,” check `rp_settings_status` for the accepted policy. Use `rp_settings_doctor reports` to check a proposed edit. Both show missing prerequisites when renewal is requested. Personal lookup can stay hidden. These checks inspect policy only and cannot determine whether a specific claim expired.

If renewal is enabled, the reviewer needs read and resolve permissions and must still hold the timed claim in the same session. At the deadline the claim expires. Check the open case and claim it again if unassigned and eligible. A claim originally made without a deadline stays untimed after a policy change. “Renewal already used” means the current claim has used its one extension.

## Simultaneous claims per reviewer

Use a server build that enforces the limit on both claim paths. A successful policy reload confirms only that the server accepted the settings.

Merge `"MaxClaimsPerStaff": 2` into `darkrp/report-policy.json` and keep your other settings. Run `rp_reports_reload` on the dedicated host and check for `Report admission policy loaded.` The limit applies to new claims of a specific report and to taking the oldest available report. Each reviewer has a separate count of current claims. The queue-wide `Capacity` and submission limits stay independent.

For example, a reviewer with three claims keeps all three after you lower the limit to two. They can still read, release or resolve those cases with the usual permissions. Using **Release claim** once leaves two claims, so the reviewer is still at the limit. Releasing another leaves one and makes room for one new claim. Released reports remain open for review. Expired claims also free a slot.

Set the value to `0` or omit it on the next successful reload to remove the per-reviewer limit. A rejected reload retains the previous policy.

## Reporter help status

On builds with help updates, a reporter can mark their own open report as no longer needing help and change it back while it remains open. This voluntary status lasts for the session. Staff still need to review and resolve the case. An update leaves the claim and submission cooldown intact.

To disable only these updates, add `"AllowHelpUpdates": false` to your existing policy and run `rp_reports_reload`. Reports stay open, existing claims remain assigned and staff responsibilities stay the same. Either `"Enabled": false` or `"ShowMyReports": false` also prevents updates. Staff queue alerts and manual guidance have separate switches.

## Report clarifications

Set `"AllowClarifications": false` to stop new requests for details and new answers, including voluntary clarifications. Existing answers remain available to authorized reviewers. Claims, resolution, help updates and manual guidance keep their own rules.

Use `rp_settings_doctor reports` before `rp_reports_reload`, then check `rp_settings_status`. When the key is present, both diagnostics show its effective value. A rejected reload keeps the last accepted policy. Omitting the key restores the default on a successful reload and removes the field from diagnostics. Both reporting and personal lookup must still be enabled.

## Personal report withdrawal

On builds that enforce this setting, merge the following fields into `darkrp/report-policy.json` to keep help updates available while blocking withdrawal. Preserve your other policy values.

```json
{ "Enabled": true, "ShowMyReports": true, "AllowHelpUpdates": true, "AllowWithdrawal": false }
```

Run `rp_reports_reload` on the dedicated host and check for `Report admission policy loaded.` Existing reports and staff claims stay in place. To restore withdrawal, set `AllowWithdrawal` to `true` or omit it and reload. Disabling either `Enabled` or `ShowMyReports` blocks withdrawal regardless of the configured value. Turning off help updates alone leaves withdrawal available subject to ownership and claim checks.

Use a JSON boolean. A quoted value, duplicate key or unknown field rejects the entire replacement and retains the last accepted policy. An invalid first load leaves the defaults in effect.

## Manual help topics on claimed cases

On builds with staff guidance, the reviewer who currently holds the claim can send one private help topic per open case to the online reporter. The reviewer needs both `drn.reports.read` and `drn.reports.resolve`. The example reviewer role alone is insufficient. Choose `inventory`, `garage`, `appearance` or `jobs` for the claimed case. The reporter receives a guide direction without case IDs or free text. Sending guidance leaves the case open and lets the reporter decide whether to open the guide.

To disable only this action, set `"AllowStaffGuidance": false` alongside your other values and run `rp_reports_reload`. Manual review and resolution retain their usual permissions. Queue alerts have their own switch. Either `"Enabled": false` or `"ShowMyReports": false` also blocks guidance, even with `"AllowStaffGuidance": true`. Hiding only the cooldown with `"ShowReportWait": false` leaves guidance available.

Omitting the key restores its default on a successful load. An invalid replacement retains the entire previous policy. If the first load fails, defaults permit guidance subject to the same staff, claim and reporter checks. Check the reload result before relying on a restriction.

## Private replies and retention

Enter reasons only in the form. A private report panel shows the receipt or staff response. The target receives no alert. The form expires after five minutes and a reply after 30 seconds. Losing focus or leaving the session can close the panel sooner. A missed receipt leaves acceptance uncertain, so resubmitting later can create a duplicate.

The open queue holds the trimmed reason, reporter and target account IDs and report ID in scene memory. Resolution or successful withdrawal removes the case from that queue. Panel expiry, disconnects and policy reloads leave open reports in place. Replacing the scene manager or restarting the server loses the queue. The report service keeps reasons out of ordinary replies, broadcasts and application logs. Console history can still contain the ID used for resolution.

## Disable and recovery

Set `Enabled` to false to stop new admissions in the policy. Keep any custom limits in the same file. A later file omitting `Enabled` re-enables admissions, as does `{}`. For an [unstaffed installation](FirstInstall.md#prepare-the-server-files), verify `"Enabled": false` on disk as well as the success log. Loading defaults produces the same success message.

Each scene manager loads the policy once on the first eligible personal status request or submission, unless the host already attempted a reload. Opening the form, reading the staff queue and resolving reports do not trigger this load. An absent first file uses defaults. **An invalid first file leaves submissions and personal status enabled at default settings.** The host logs a warning and player requests do not retry. Fix the file and run `rp_reports_reload`.

After a successful file load, deletion, read failure or invalid edits retain the entire last accepted policy, including the staff alert switch. Keep the disabled file in place across restarts. With `Enabled` set to `false`, submitting even an already open form returns `New reports are disabled.` Authorized review and resolution continue. Turning off Moderation or Characters instead also blocks staff requests. Re-enabling the modules in the same scene restores access subject to current grants. Reducing limits never evicts entries.

Resolution, reconnect and reload leave existing cooldown deadlines intact. A cooldown reply states the full interval in force at acceptance. The new interval applies to future accepted reports. For example, with `PerReporter` set to 1 and `Capacity` to 2, two different reporters can fill both cooldown slots. Even if staff immediately resolve both reports, a third reporter must wait until at least one cooldown expires.

## QA reproduction

1. Start without a file. Expect enabled, 30 seconds, three per account and 128 total. Counts of 2 reporter, 127 total and 127 cooldowns fit. Raising any one count to its limit must deny admission.
2. Load the disabled example. Even zero counts must fail admission. Try `{"Enabled":true,"Capacity":2}`, a duplicate key, a read failure and deletion. Each must retain the disabled snapshot.
3. Load `{}` to restore defaults. Run `rp_reports_reload`, then repeat disable with an open form and an unresolved report. Expect submission denial, continued authorized review and no cooldown reset.
