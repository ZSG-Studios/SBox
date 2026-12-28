# Job spawn candidates

The dedicated host can look up map poses for a player's current job through [GameManager.JobSpawnCandidates](../Code/Roleplay/Modules/Jobs/Server/GameManager.JobSpawns.Server.cs). This private service returns a read-only list of world positions and rotations with canonical job and point IDs. It makes no placement decision, moves no player and writes no profile data.

## Map and job setup

On the reviewed launch map, follow the [job marker guide](Addons/JobSpawns.md). The service supplies the loaded launch map's GameObject as the trusted root. Keep player-created objects outside its hierarchy. Use different objects and unique point IDs even across jobs. For example, mark two Citizen poses with job ID `drn.citizen` and point IDs `city.west` and `city.east`. The result lists east before west by ordinal point ID. Disabled markers are omitted. An invalid active pose or duplicate point ID anywhere in the scanned hierarchy invalidates the batch.

Characters and Jobs default to enabled. Both must be active on the host and are checked again after discovery. Disabling either in the effective settings with a successful reload yields no job candidates. Re-enabling allows a fresh query for a ready session. For optional roles, [mount and approve the job](Addons/JobAdmission.md#host-refresh). Confirm a successful approval refresh when withdrawing a role. A rejected refresh may retain the last approved policy.

## Lifecycle and fallback

1. In the host spawn lifecycle, validate the owner and player data using the normal spawn guards. Call `JobSpawnCandidates(owner)` on the game thread only after the profile session is ready. A live player entity is unnecessary. The server derives the canonical job through `Rp.Jobs.TryGetCurrent`.
2. Treat an empty list as no job-specific preference. Preserve the ordinary spawn selection for an otherwise eligible player. A disconnected owner, stale player data or unready profile must still stop the spawn. Empty results never grant admission or substitute a Citizen job.
3. Keep the normal fallback available if all poses are obstructed or unsuitable. Point order provides deterministic enumeration only. Occupancy, collision checks, point selection, respawn events and movement remain the lifecycle owner's responsibility.
4. Consume results immediately. Discard them across callbacks, reconnects, map changes, job switches or policy refreshes. Revalidate the owner and request fresh candidates before using a job pose after any intervening change. The service has no cache or reservation.

## QA scenarios

- With one active loaded launch map, query the two Citizen points above and an unrelated Courier point. Expect only the two Citizen poses. Move a marker and verify the old snapshot stays unchanged while a new query sees the move.
- Invalid positions or rotations, a second launch map, disabled root, changed map name or replaced scene must yield no candidates. A secondary scenery map with launch selection disabled must have no effect.
- Replace a session during discovery, including a reconnect reusing the connection ID and account. The old request must return empty. The newly ready owner can query independently.
- For an approved Harbor clerk, withdraw approval during discovery and verify the old clerk pose is withheld. Check the next query against the actual current job after reconciliation. Restore approval and select the job again before expecting clerk points.
- Verify ordinary fallback, blocked points and respawn event handling in the integrated dedicated host. Isolated discovery checks do not establish collision safety or live placement.
