# Job doors

`darkrp/job-doors.json` in server DATA ([example](job-doors.example.json)) restricts doors to the members of listed jobs, for example a police station's back rooms or City Hall offices. Without the file every door works as before.

```json
{
  "downtown.police_station": [ "drn.police" ],
  "downtown-police_chief": [ "drn.police", "drn.mayor" ]
}
```

- Keys are property group ids (every door of that building, such as `downtown.bldg_013`) or single door keys (such as `downtown-door013`). Downtown's group ids and door keys are in `Modules/Downtown/DowntownBuildings.cs`. The police station isn't surveyed yet, so both keys above are example names: replace them with the station's real group id and door key once Downtown publishes them.
- Each key lists up to 16 unique job IDs (`pack.name`, lowercase), built-in or approved addon jobs. Up to 512 keys.
- A door key's own list wins over its group's list. A door key listed with `[]` opens that door to everyone, even inside a restricted group. A door key that isn't listed follows its group, and a group listed with `[]` is unrestricted.
- At a restricted door, a player whose job isn't listed (or who has no job yet) is refused with "Only staff of this department may use this door." Ownership, keys and lockdowns still apply on top.

Apply edits with `rp_job_doors_reload` on the host; they apply on the next use of each door. An invalid file is refused whole and the last good list stays (none on first load), so a broken file never locks anyone out; the host log says why.
