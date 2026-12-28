# Built-in job policy

On a [fresh dedicated installation](FirstInstall.md#check-the-first-scene), leave `darkrp/builtin-jobs.json` absent to keep Citizen and Courier available. The small-city preset inherits enabled Characters, Jobs and Economy. The server defines both jobs. This optional file controls Courier settings and can suggest clothing tints for either job.

## Apply a change

After saving an override, run `rp_builtin_jobs_reload` on the dedicated host in the active game scene. Check the host log for `Built-in job policy loaded.` Only the host caller can apply changes. The command skips requests during job admission or job change notifications. Retry afterward if needed. Neither `rp_jobs_refresh` nor `rp_settings_reload` reads this file.

## Prepare an override

To turn off Courier, copy the [disabled example](builtin-jobs.disabled.json) to `darkrp/builtin-jobs.json` under the dedicated server `FileSystem.Data`. Validate that file against the [built-in jobs schema](builtin-jobs.schema.json). Keep it separate from [addon job approvals](README.md#optional-addon-job-approvals) and map settings. The [zero-second switch example](job-switch.disabled.json) only removes the extra admission wait.

| Canonical ID | Default | Accepted override |
| --- | --- | --- |
| `drn.citizen` | Mandatory fallback | Omit this key. Even an explicit `true` is rejected. |
| `drn.courier` | Enabled | JSON `false` disables Courier in the policy snapshot. Use `true` to enable it. |

The loader requires an object. Use exact lowercase job IDs and a JSON boolean for `drn.courier`. Unknown keys, duplicate keys, wrong types and null reject the whole file. Check the original text for duplicate keys because schema tools can silently combine them.

## Operator return to Citizen

`AllowOperatorDemotion` defaults to `false`. To opt in, merge `"AllowOperatorDemotion": true` into the existing policy and run `rp_builtin_jobs_reload`. Changing this switch alone leaves current roles in place. Keep the other fields intact, particularly `drn.courier`, which has its own automatic reconciliation rules.

Set the switch to `false` or omit it and reload successfully to disable this option. If the reload fails, check the retained value in the host warning. A rejected edit can leave a prior opt-in active. The [disabled example](builtin-jobs.disabled.json) also disables Courier.

### Same-role rejoin delay

Merge `{"AllowOperatorDemotion":true,"DemotionRejoinSeconds":300}` into the existing policy for a five-minute wait after a successful [operator return to Citizen](OperatorCommands.md#return-a-player-to-citizen). Use a plain integer from 0 to 3600. Omission or zero adds no new wait. Setting a duration alone never enables demotion.

For example, after a successful demotion from `drn.courier` at 10:00, that account must wait until 10:05 to rejoin Courier, even after reconnecting to the same scene. This delay leaves Citizen and other jobs unaffected. The [voluntary switch cooldown](JobSwitch.md) applies independently. Checking eligibility or failing to demote starts no wait.

Run `rp_settings_doctor` to check the accepted setting and its effect on future demotions. Reloading a shorter duration or disabling demotion leaves existing deadlines intact. The doctor shows policy only and does not inspect player deadlines.

## Optional uniform suggestions

Merge the [uniform example](builtin-jobs.uniforms.json) into your existing policy to suggest tint 5 for Citizen and 7 for Courier. Each field accepts a plain integer from 1–3, 5–10 or 12–14. Omit `CitizenTint` or `CourierTint` for no suggestion on that job. Zero is invalid. Players choose whether to apply a suggestion under the current appearance rules. Neither field changes clothing automatically, enables Courier or changes job eligibility.

## Reload and recovery

The first Courier availability check makes one load attempt unless the host has already tried a reload. Checking Citizen alone skips the file. Editing the file does not trigger another attempt.

- **Missing on first use** means Courier is enabled. The server creates no file.
- **Invalid or unreadable on the first attempt** blocks Courier only. Citizen remains the fallback. Fix the file and run `rp_builtin_jobs_reload` even if you already corrected it on disk.
- **Failed reload after a successful load** keeps the previous decision, including an enabled default. A rejected disable can leave routes payable. Check the log, repair the file and retry.
- **Reset** by saving `{}` or `{"drn.courier":true}` and running `rp_builtin_jobs_reload`. Deleting a previously accepted file fails the reload. A new manager starts fresh, so leave the disabled file in place to keep Courier off.

## What changes for players

A successful disable blocks `rp courier`, `rp start` and `rp deliver` immediately. The host attempts to return each active built-in Courier to Citizen during the reload. Once the account change succeeds, the server cancels the route without payment and announces the job change. If an account is busy, the periodic job check retries while Courier stays disabled. Route requests remain blocked during that wait. Addon jobs keep their own approval rules.

Re-enabling Courier restores eligibility. Players must apply again and start a new route after returning to Citizen. The forced return and reloads leave the last successful non-Citizen admission time intact. Any remaining [switch cooldown](JobSwitch.md#admission-timing) still applies.

## Verify with a test player

In a disposable session, start with a ready Citizen and no active switch cooldown. Confirm `rp courier` succeeds, then apply the disabled example from the host console. Wait for the return to Citizen and check `rp status` in the player console. Retry `rp courier` and confirm the player remains a Citizen. Restore `{}`, reload the built-in policy and verify that the player can reapply once any remaining wait expires. Space requests apart to avoid the normal request throttle.

## Menu and server availability

`Rp.Jobs.GetAll()` still lists Citizen and Courier. Their canonical IDs stay the same. A menu entry alone cannot confirm the current policy.

On the server game thread, [Rp.Jobs.IsBuiltInAvailable(scene, job)](../../Code/Roleplay/Extensions/BuiltinAvailability.Server.cs) requires the active dedicated host scene, its current manager and enabled Jobs and Characters. Unknown job IDs return false. With those prerequisites satisfied, Citizen is available and checking Courier can trigger the first policy load.

A positive result does not admit a player. The server still checks the player, job change timing and other request conditions. Starting or completing a route also requires Economy. The host can reload the policy while Jobs is off.
