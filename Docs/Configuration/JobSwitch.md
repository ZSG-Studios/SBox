# Job switch cooldown

The dedicated host applies one cooldown per account across voluntary switches to Courier and approved addon jobs. The default of zero adds no delay to existing request throttles or admission checks.

## First install

After [checking the first scene](FirstInstall.md#check-the-first-scene), leave `darkrp/job-switch.json` absent for the default interval. The small-city preset keeps `Modules.Characters` and `Modules.Jobs` enabled. A zero interval removes only the extra wait. To turn off Courier, use the separate [built-in job policy](BuiltinJobs.md#prepare-an-override).

To set a wait, save the policy as `darkrp/job-switch.json` under dedicated server `FileSystem.Data`. Use the [30-second example](job-switch.example.json), [zero-second example](job-switch.disabled.json) or [schema](job-switch.schema.json). `CooldownSeconds`, `WatchSeconds` and `MaxWatchSeconds` are optional plain integers from 0 through 3,600. Unknown keys, duplicate fields, decimal notation and quoted numbers fail validation.

`WatchSeconds` sets the duration of an explicitly requested vacancy alert for an optional role. It defaults to 300 seconds. Zero disables new alerts. The zero-second cooldown example omits this field, so it keeps the 300-second watch duration. A watch does not reserve a seat or change admission timing.

The [custom duration example](job-switch.custom.example.json) keeps ordinary alerts at 300 seconds. A player can request a shorter alert of 60 seconds or a longer one of up to 900 seconds. Omit `MaxWatchSeconds` to inherit `WatchSeconds`. Set the limit to 60 to cap custom alerts at one minute while ordinary alerts still last five minutes. Set it to zero to disable custom durations only. Setting `WatchSeconds` to zero blocks all new alerts even if the custom limit is positive.

The [selective example](job-switch.selective.example.json) disables ordinary and custom vacancy alerts for `harbor.dock_clerk` only. To keep your current timings, copy just `DisabledWatchJobs` into your policy. Use up to 64 unique, exact addon job IDs. Built-in Citizen and Courier IDs are invalid. Omit the list or use `[]` to remove per-job restrictions. IDs are checked for format independently of the mounted catalog. This setting leaves job approval, seat limits and admission unchanged.

## Apply a change

Run `rp_job_switch_reload` on the dedicated host and check for `Job switch interval loaded.` If the host has never attempted a load in this scene, the first non-Citizen request that reaches the timing check attempts it once. After an initial failure, repair the file and reload explicitly. Neither `rp_jobs_refresh` nor `rp_settings_reload` reads this file.

A missing or invalid initial file leaves the interval at zero. Invalid input logs a warning. After a successful file load, deletion, bad edits and read errors retain the entire previous policy. Correct the file and rerun the command. Load `{}` to restore a zero cooldown and a 300-second watch duration with the same custom limit.

## Admission timing

- The first eligible non-Citizen admission has no prior wait. A successful change starts the interval when membership commits. Further admissions pass timing at exactly the configured interval. Request throttles, eligibility, capacity and approval checks still apply.
- `rp citizen` bypasses the interval. If an optional job loses approval, reconciliation can remove the player from that job immediately upon detecting the change. Neither event starts a new interval or clears the previous timestamp. Browsing, failed requests and selecting the same job also leave it unchanged.
- The account timestamp survives reconnect in the same scene. A new scene starts fresh. Reloading applies the new interval to the previous successful admission, even if the previous interval was zero. A shorter interval may let the next request through immediately. A longer one may restore a wait.

## Verification

**Built-in jobs only.** Load the 30-second example and confirm host success. Start with a fresh, ready Citizen and Courier enabled. In the player console, run `rp courier` and confirm the change in private replies (P). Return with `rp citizen`. Retry `rp courier` well before 30 seconds have passed since joining Courier. Expect to remain a Citizen. Retry after the full interval and confirm Courier admission with `rp status`. Allow the normal request throttle to clear between commands.

**Exact boundary with an addon.** With the same policy, join an approved addon job at second 0, then leave with `rp citizen`. At second 29.999 the timing check for `rp courier` should fail. At second 30 it should pass. Use separate trials or simulated time so the request throttle cannot mask the boundary. Repeat after reconnect and with approval revoked instead of a voluntary return. Confirm the forced return actually occurred.

Reload with `{"CooldownSeconds":3601}` and confirm the previous 30-second policy remains. Load `{}` and verify no additional wait. Restore the 30-second policy before 30 seconds have elapsed since the last successful non-Citizen admission and confirm the remaining delay applies.
