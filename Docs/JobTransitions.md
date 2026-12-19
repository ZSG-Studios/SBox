# Job changes

Use the [job switch policy](Configuration/JobSwitch.md) to set a minimum time between successful non-Citizen admissions. The first voluntary admission loads the policy. The dedicated host can run `rp_job_switch_reload` to refresh it. A bad initial file leaves the zero-second default. Invalid later edits retain the prior interval. The current interval applies to the last successful admission, including across reconnects in the same scene.

Returning to Citizen remains available during a cooldown. Leaving a job does not reset the timestamp. The host also removes a withdrawn optional job on reconciliation. Opening a profile, refused applications and selecting the same job do not publish a change.

Compiled observers can subscribe through [the job event API](Addons/Events.md). The host commits the session and cancels the old route before publishing the previous and next canonical IDs. An observer cannot reverse a change by throwing. Nested job changes are rejected during publication. Recheck the current session and permissions before displaying any private data.
