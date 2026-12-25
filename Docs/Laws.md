# City laws

A successful `rp_laws` request opens a private, scrollable reader. If another panel or text field needs focus, the answer appears in local chat instead. The local console retains the complete reply. Invalid pages and empty lists still use the ordinary command reply.

Mount Reedport and review the [exact template approvals](Configuration/LawTemplateApprovals.md) and [law limits](Configuration/LawPolicy.md). The dedicated host can run `rp_law_enact reedport.arcade` with the example approval. Ready players can read one law at a time with `rp_laws 1`. Pages follow enactment order and shift after a repeal. The dedicated host can remove an entry by stable ID with `rp_law_repeal reedport.arcade`.

Each enactment reads the current policy, templates and approval file. Empty approvals disable new enactments. An invalid file blocks new enactments. The cooldown applies across all successful enactments in this scene. A repeal never resets it. Active laws retain their approved wording until repealed or the scene ends, including after a pack unload or policy change. Repeal stays available even when the source asset or approval file is unavailable.

These are displayed city rules. They impose no automatic sanctions; police may cite an active law id as the reason for a fine. Polls have no power to enact them. The elected Mayor can also enact approved templates and repeal active laws (see City government below). Test unauthorized commands, missing approvals, changed punctuation, duplicate text, reduced capacity, cooldown, private reads, unload, repeal and scene reset before live acceptance.

## Compiled server modules

Use `DarkRPNext.Api.Rp.Laws.GetAll(scene)` on the game thread to render a city directory. It returns an immutable snapshot in page order. Use `DarkRPNext.Api.Rp.Laws.TryGet(scene, "reedport.arcade", out var law)` to check the current entry and display `law.Text`. Query again after a delay or scene change. A missing or inactive scene yields no entries. No approval files or write operations are exposed by this API.

## City government

The elected Mayor, City Hall staff and the police act through server-checked requests (`Modules/Law/Server/GameManager.Government.Server.cs`). The client sends only ids, whole numbers and a short text; the host resolves the actor and checks office, duty, range, money and policy every time.

| Action | Who | Console | Effect |
|---|---|---|---|
| Announcement | Mayor | `rp_announce "text"` | Public chat line plus the City page's announcement list (last 8). Cooldown `AnnounceCooldownSeconds`. |
| Emergency | Mayor | `rp_emergency <lockdown\|curfew\|disaster> <minutes> "reason"`, `rp_emergency_end <emergency-id>` | Public; at most `EmergencyMaxMinutes`; ends on expiry, early by the Mayor, or with the Mayor's term (`EmergencyEndsWithMayor`). Other modules read `Rp.Government.Emergency(scene)`. |
| Enact or repeal a law | Mayor | `rp_mayor_law <id>`, `rp_mayor_repeal <id>` | Same approved templates and limits as `rp_law_enact`; extra cooldown `MayorLawCooldownSeconds`. |
| Advisory poll | Mayor | `rp_mayor_poll <proposal id>` | Same approved proposals as `rp_poll_open`. |
| Issue or revoke a permit | Mayor; City Hall staff on duty (`cityhall` permits); police on duty (`police` permits) | `rp_permit "<player>" <id> <fee> <minutes>`, `rp_permit_revoke "<player>" <id>` | When you issue a permit to another player, their bank pays the fee to the city treasury. |
| Buy a permit at the desk | Anyone, only while no issuer for that permit is on duty and the permit is `SelfService` | `rp_permit_apply <id> <fee> <minutes>` | Fee to the treasury. |
| Fine | Police on duty, within `ActionRange` | `rp_fine <player> <amount> "reason or law id"` | `FineMin`..`FineMax`, from the target's bank to the treasury (Business journals it). `FineNeedsLaw` makes the reason an active law id. |
| Arrest, release | Police on duty (within range), or staff with `drn.custody.detain` / `drn.custody.release` | `rp_arrest <player> "reason"`, `rp_release <player>` | Custody for `CustodyPolicy.DurationSeconds`; needs Detention and Release markers on the map (see [Custody placement](Custody/Placement.md)). Detained players are put back in their cell if they leave it, respawn or reconnect. |
| Warrant | Police on duty or the Mayor | `rp_warrant <player> "reason" [minutes]`, `rp_warrant_revoke <player>` | Puts the player on the public wanted list for `WarrantDefaultMinutes` (at most `WarrantMaxMinutes`). Cleared by an arrest, a revoke or expiry. Every change is written to `drn_government/audit.log` (with arrests and curfew fines) and pushed to everyone. Revoke from the wanted list sends the SteamID64 as text with no target. |
| Baton stun | Police on duty, within range | (the police baton) | No damage; the target cannot move, jump or attack for `BatonStunSeconds`. Not on detained players. |
| Demotion vote | Any player (not in custody); target holds a job other than Citizen and is not staff or the Mayor | `rp_demote <player> "reason"`, `rp_demote_vote yes|no` | One vote at a time, open `DemoteSeconds`. Everyone online but the target votes once (the starter counts as yes). It counts only with at least `DemoteQuorumPercent` of eligible voters (minimum 2), and passes when yes beats no: the target returns to Citizen (Server's `ReturnToCitizen`). Audited and posted as a city event. See [Demotion votes](Voting/Demotion.md). |
| Status | Anyone | `rp_gov` | Mayor, active emergency ID, your custody time, held permits and current permit terms. |

When connected to a server, run `rp_gov` in your console before issuing or buying a permit or ending an emergency. Enter the listed fee in whole dollars without the dollar sign, then the duration in minutes. Use `0` for a free permit in the fee field or for permanent validity in the minutes field. To end an emergency, copy the GUID of the declaration you reviewed. Leave at least 0.25 seconds between commands. If the terms or declaration change, run `rp_gov` again and review the new values before retrying.

### Emergency rules (off by default)

- **Curfew**: with `CurfewFine` above 0, a player found outdoors (nothing solid above their head) during a curfew is warned once, then fined `CurfewFine` from the bank to the treasury every `CurfewIntervalSeconds` while they stay outside. Police on duty, City Hall staff on duty, the Mayor and detained players are exempt.
- **Lockdown**: `LockdownLocksCityDoors` and `LockdownBlocksSpawning` are read by other modules through `Rp.Government.LockdownLocksCityDoors(scene)` and `Rp.Government.LockdownBlocksSpawning(scene)`; Downtown and Property lock city doors, Protection refuses spawning.
- Elections, emergencies, laws, announcements and budget changes are also posted as city events (`DrnCommsHost.PostEvent`).

### Police equipment

- **Handcuffs** (`DrnHandcuffsWeapon`): aim at a player within reach and attack to send the ordinary Arrest request; no damage.
- **Police baton** (`DrnBatonWeapon`): non-lethal. A strike on a player sends `Stun`; on anything else it is a light swing with no damage.
- Both are Sandbox melee weapons subclassed from our side; prefabs use Assets' `models/drn/police/handcuffs.vmdl` and `baton.vmdl`. Results print in the officer's chat. Giving them to police is the job loadout's choice (Server, Settings).
- Custody moves go to the detained player's own client (`ReceiveCustodyMove`), because Sandbox simulates player movement on the owner. On release (sentence served, release by police or staff) the host asks the player's client to move to the Release point every second, and completes the exit once it sees them within 48 units; the leash ends and Server's custody hold gives weapons back. A player offline at release goes to the exit on their next spawn.

### Jail capacity

Up to `CellCapacity` players share one Detention point. When every cell's own spot is taken, the next arrest stands beside a detained player in the emptiest cell with room; when all cells are full the arrest is refused with "no jail".

Police are on-duty members of any business of type `PoliceType` (default `gov.police`, seeded as `drn.police`); City Hall staff of `CityHallType` (default `gov.cityhall`, `drn.cityhall`). Department heads are appointed by the Mayor through `Rp.CityOffice` (Business). Fines and permit fees go to the city treasury, which funds the departments through the Mayor's budget.

### Settings: `darkrp/government.json`

Every key is optional; unknown keys are refused and the old settings stay. Reload with `rp_government_reload`.

| Key | Default | Range |
|---|---|---|
| `Enabled` | true | |
| `PoliceType`, `CityHallType` | `gov.police`, `gov.cityhall` | business type ids, different |
| `FineMin`, `FineMax` | 10, 2000 | 1..1,000,000, min ≤ max |
| `FineNeedsLaw` | false | |
| `FineCooldownSeconds`, `ArrestCooldownSeconds` | 10, 10 | 0..3600 per officer |
| `ActionRange` | 200 | 32..2000 world units |
| `EmergencyMaxMinutes` | 30 | 1..240 |
| `EmergencyCooldownSeconds` | 300 | 0..86400 |
| `EmergencyEndsWithMayor` | true | |
| `AnnounceCooldownSeconds`, `AnnounceMaxLength` | 30, 200 | 0..3600, 16..240 |
| `MayorLawCooldownSeconds` | 60 | 0..3600 |
| `AutoElection`, `AutoElectionDelaySeconds` | true, 180 | 30..86400 |
| `CurfewFine`, `CurfewIntervalSeconds` | 0 (off), 120 | 0..1,000,000, 30..3600 |
| `LockdownLocksCityDoors`, `LockdownBlocksSpawning` | false, false | |
| `WarrantDefaultMinutes`, `WarrantMaxMinutes` | 30, 60 | 1..1440, default ≤ max |
| `CellCapacity` | 2 | 1..4 players per Detention point |
| `BatonStunSeconds` | 3 | 0 (off)..10 |
| `DemoteEnabled` | true | |
| `DemoteMinPlayers` | 4 | 2..256 players online |
| `DemoteSeconds` | 60 | 20..600 |
| `DemoteQuorumPercent` | 40 | 1..100 |
| `DemoteCooldownSeconds`, `DemoteTargetCooldownSeconds` | 300, 600 | 0..86400 (per starter, per target) |
| `PoliceCarPrefab` | `prefabs/drn/vehicles/police.prefab` | prefab path, or `""` for no police cars |
| `PoliceCarReturnSeconds` | 180 | 10..3600; a police car left with nobody driving away from its bay goes back after this |
| `PoliceCarBays` | two downtown bays north of the courthouse | up to 16 of `{ "MapId", "Position": [x, y, z], "Yaw" }`; `[]` for none. Police cars follow the [job car rules](Configuration/VehiclePrices.md#job-cars) |
| `Permits` | gun (police, $500), business ($250), event ($100, 60 min), construction ($150, 120 min) | up to 16 of `{ "Id", "Name", "Issuer": "cityhall"\|"police", "Fee", "Minutes" (0 = no expiry), "SelfService" }` |

Permits are saved per account in `drn_government/permits.json` (runtime data, with the audit log; ruling R-55) and survive restarts; expired ones are pruned each minute. A server that saved permits before this change in `darkrp/government/permits.json` has them read once from there while the new file does not exist yet; the first save writes the new file and the old one is left in place (delete it by hand once the new file exists).

### For other modules (host only)

- `Rp.Government.HasPermit(connection, "gun")`: the gun store's licence check. Stores calls it at quote and confirm when the store file sets `"GunPermit": true` (off by default; 9a8822f).
- `Rp.Government.Emergency(scene)`, `Rp.Government.CustodySecondsLeft(scene, account)`, `Rp.Government.IsPoliceOnDuty(connection)`, `Rp.Government.IsWanted(scene, account)`, `Rp.Government.LockdownLocksCityDoors(scene)`, `Rp.Government.LockdownBlocksSpawning(scene)`.

### For UI

- `GameManager.RequestGovernmentStatus(request)` → `GovernmentStatusReply(request, DrnGovernmentStatus)`: Mayor and term, emergency, the reader's custody time and reason, Can flags, fine bounds, every permit with held/expiry/self-service, and announcements.
- `GameManager.RequestGovernmentAction(action, targetConnectionId, text, number, amount, request)` → `GovernmentResultReply(request, action, refusal, message)`. Show the request as waiting until the reply arrives; only `DrnGovernmentRefusal.None` means it took effect. Text for each refusal: `DrnGovernmentText.Reason`.
- `DrnWanted` (client): `IsWanted(account)`, `IsWanted(connectionId)`, `Find(account)`, `SecondsLeft(account)`, `All`, `Revision`; filled from every status the host sends. `DrnStun.SecondsLeft`: the local player's stun.
- Editor dev session: `rp_dev_gov <mayor|police|custody|emergency> <0|1>`.
