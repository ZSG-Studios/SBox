# Job loadouts

`darkrp/job-loadouts.json` in server DATA lists the weapons each job gives. A player gets them on spawn and right after joining the job, and loses them on leaving it. Job weapons can't be dropped. Without the file, no job except Police gives weapons beyond the [starting loadout](README.md#starting-loadout).

```json
{
  "drn.police": [ "weapons/colt1911/colt1911.prefab" ],
  "harbor.dock_clerk": []
}
```

- Keys are job IDs (`pack.name`, lowercase): built-in jobs such as `drn.police` and `drn.courier`, or approved addon jobs. Citizen never gets a job loadout.
- Each job lists up to 8 unique weapon prefab paths: relative, ending in `.prefab`, no `..`, backslashes or spaces. `[]` means none.
- Up to 256 jobs. A job ID that isn't active on this server is accepted and ignored.
- Police has a built-in default (handcuffs and baton) while this file doesn't list `drn.police`. Listing it replaces the default, and `"drn.police": []` gives police no weapons.

Apply edits with `rp_job_loadouts_reload` on the host. Changes reach each player at their next spawn or job change. An invalid file is refused whole and the last good loadouts stay (none on first load); the host log says why.
