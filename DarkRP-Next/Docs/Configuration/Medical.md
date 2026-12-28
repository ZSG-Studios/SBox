# Medical: hospital, EMS, revives and the NPC doctor

Medical role. Code in [Modules/Medical](../../Code/Roleplay/Modules/Medical). Settings live in `darkrp/medical.json` and reload with `rp_medical_reload` (server console). Every field is optional; a missing file uses the defaults below. An invalid file is refused as a whole and the last good settings stay in use; the server log says which field is wrong.

The fees themselves are business services, set in `darkrp/business.json` (see [Business](Business.md)): the CEO of the hospital or the EMS Chief (any role with the Prices permission) sets each fee within its `MinFee`..`MaxFee` on the Business page, Services tab.

| Business type | Service id | Used for | Default fee (min–max) |
|---|---|---|---|
| `medical.hospital` | `heal` | Heal: +`HealPoints` health | 50 (10–250); a server `business.json` that lists its own hospital services must add it |
| `medical.hospital` | `treat` | Treatment: back to full health | 100 (25–500) |
| `medical.hospital` | `revive` | A doctor or nurse revives a downed player at their body | 250 (50–1000) |
| `medical.ems` | `callout` | An EMS call answered, by a paramedic or the NPC crew | 150 (25–750) |
| `medical.ems` | `revive` | A paramedic revives a downed player who didn't call | 250 (50–1000) |

A service a business type doesn't list is simply not offered there.

## How it plays

### Being downed
- When a player dies they become a **patient** at the spot where they fell. If EMS can be called (fees known, money journal ready, EMS not closed, and a paramedic on duty or the NPC crew on), their normal respawn **waits `HoldSeconds`** so the death screen can offer **Call EMS** and **Respawn now**.
- **Call EMS** (`rp_ems_call`, or the death card) keeps them waiting, up to `ReviveWindowSeconds` after death. **Respawn now** (`rp_medical_respawn`) cancels any call and respawns at once. `rp_ems_cancel` withdraws the call.
- Without a call, the hold ends after `HoldSeconds` and the player respawns as usual.
- **A witness can call.** A living player within `WitnessCallRange` of a downed player who hasn't called yet can call EMS for them (`rp_ems_call` while alive, or Call EMS in the menu). The downed player is told who called, and pays the call-out fee on revive as if they had called.
- A revive brings the player back **where their body lies**, with `ReviveHealth`, through Sandbox's own spawn (`OnPlayerRespawning`), never a teleport. Cash dropped at death stays on the ground.

### EMS
- On-duty paramedics (EMS staff with the Serve permission) get every call pushed to their menu: patient, directions as "240 m north-east", state and fee. There is **no world marker**.
- A paramedic **accepts** a call (`rp_ems_accept`), goes to the body and **revives** it (`rp_ems_revive`) within `ReviveRange`. The patient pays the EMS `callout` fee: the paramedic's role cut to their bank, the rest to the EMS account (Business's payout).
- If no paramedic accepts within `AcceptSeconds`, or none is on duty, the **NPC ambulance crew** takes the call (`NpcCrew`) and arrives after `NpcResponseSeconds`: a paramedic NPC appears at the body for `CrewLingerSeconds`, the patient is revived and the whole fee goes to the EMS account. A player paramedic can still take a call the crew is on its way to.
- A paramedic who goes off duty or leaves hands their calls back to the queue.
- **Going on duty** needs a service vehicle or the station: EMS staff go on duty at the EMS station (`Stations`, Business's duty radius), while driving a service vehicle, or within `EmsVehicleRange` of a station ambulance or a service vehicle they own. On a map whose stations have an ambulance `Bay`, only ambulances count (the station's, or an owned `drn.ambulance`); on a map without bays any vehicle counts. `EmsDutyAnywhere` lifts the rule.
- **Station ambulances:** each station `Bay` has a drivable ambulance parked in it. It follows the [job car rules](VehiclePrices.md#job-cars); one left away from its bay with nobody driving returns after `AmbulanceReturnSeconds`.

### Hospital
- **NPC doctor.** While no hospital staff are on duty (Business staffing is NPC), an NPC doctor stands at each post in `Doctors` for the current map. Players press **Use** on it to open the treatment screen: Heal and Treatment with their fees. The patient pays the hospital; the whole fee goes to the hospital account. When a member of staff goes on duty the doctor leaves; after the last one goes off duty it returns after Business's grace period.
- **No `Doctors` for this map:** the NPC doctor stands at the clinic from `darkrp/clinic.json` (the old free clinic site, [clinic.example.json](clinic.example.json)), when that is enabled for the map. With neither, there is no NPC doctor on this map.
- The first doctor post is also the hospital's site (where staff go on duty and where the City directory shows it), unless the business already has one.
- **Staff care.** A doctor or nurse on duty offers care to a patient: Heal or Treatment to a living player they face within `TreatRange`, or Revive to a downed player whose body is within `ReviveRange` (`rp_medical_offer heal|treat|revive`). The patient sees the offer on a HUD card and accepts or declines within `OfferSeconds`, with the Medical accept and decline keys (Y and J by default, Settings · Controls) or `rp_medical_accept` / `rp_medical_decline`. On accept the server checks everything again (both alive or downed as needed, range, duty, money), charges the fee, pays the staff member's cut and credits the rest to the hospital.

### Checks
Every request is checked on the server, from the caller's own connection: alive or downed as needed, range, the business role and duty, the fee, and the patient's money (cash first, then bank, as the shop). A refused request changes nothing and answers with a short reason, such as "Go on duty first." or "The patient can't pay the fee.". Each fee is charged exactly once per call, offer or request, even when a request is retried.

## Settings

| Field | Default | Range | Meaning |
|---|---:|---|---|
| `Enabled` | `true` | on/off | Off: no holds, calls, offers or NPC doctor. Deaths respawn as usual. |
| `HospitalBusiness` | `drn.hospital` | business id | The hospital business (a `business.json` seed). |
| `EmsBusiness` | `drn.ems` | business id | The EMS business. Must differ from the hospital. |
| `HealPoints` | 50 | 1–100 | Health Heal restores. Treatment restores full health. |
| `ReviveHealth` | 50 | 1–100 | Health a revived player comes back with (at most their maximum). |
| `HoldSeconds` | 20 | 0–120 | How long a downed player's respawn waits for them to call EMS. 0: respawn as usual. |
| `ReviveWindowSeconds` | 300 | 10–1800 | Longest a downed player can wait for a revive. At least `HoldSeconds`. |
| `AcceptSeconds` | 45 | 5–600 | Time on-duty paramedics have to accept a call before the NPC crew takes it. |
| `NpcResponseSeconds` | 90 | 0–1800 | How long the NPC ambulance crew takes to arrive. Keep it slower than a player. |
| `OfferSeconds` | 30 | 5–300 | Time a patient has to accept care offered by staff. |
| `NpcDoctor` | `true` | on/off | An NPC doctor treats patients while no hospital staff are on duty. |
| `NpcCrew` | `true` | on/off | An NPC ambulance crew answers calls no paramedic takes. Off: with no paramedic on duty EMS can't be called. |
| `EmsDutyAnywhere` | `false` | on/off | EMS staff may go on duty anywhere. Off: at an EMS station or with a service vehicle. |
| `EmsVehicleRange` | 400 | 0–2048 | World units from a vehicle an EMS member owns within which they may go on duty (driving one always counts). 0: stations only. |
| `WitnessCallRange` | 1000 | 0–4096 | World units within which a living player can call EMS for a downed player. 0: only the downed player can call. |
| `TreatRange` | 150 | 32–1024 | World units between staff and a living patient for Heal or Treatment. |
| `ReviveRange` | 150 | 32–1024 | World units between the reviver and the body. |
| `UseRange` | 140 | 32–512 | World units between a player and the NPC doctor. |
| `RequestIntervalMs` | 250 | 0–5000 | Least time between two medical requests from one player. |
| `CrewLingerSeconds` | 8 | 1–120 | How long the NPC crew stays at the body after a revive. |
| `DoctorPrefab` | `prefabs/drn/npc/outfit_doctor.prefab` | prefab path | The NPC doctor (a `DrnBusinessNpc` prefab). |
| `ParamedicPrefab` | `prefabs/drn/npc/outfit_paramedic.prefab` | prefab path | The NPC ambulance crew. |
| `Doctors` | the downtown clinic post | up to 32 | NPC doctor posts (leaving the field out keeps the built-in post on `thieves.rpdowntown3t`, `[-5968, 1100, 8]`, yaw 90; `[]` means none): `MapId`, `Position` `[x, y, z]`, optional `Yaw` (degrees, the way it faces) and optional `Business` (default `HospitalBusiness`). |
| `Stations` | the downtown clinic station | up to 32 | EMS stations (leaving the field out keeps the built-in station on `thieves.rpdowntown3t`, `[-5944, 1560, 0]`, radius 300, ambulance bay `[-6250, 1500, 0]` facing 90, not yet seen in game; `[]` means none): `MapId`, `Position`, optional `Radius` (0 = Business's `DutyRadius`), optional `Bay` `[x, y, z]` and `BayYaw` (degrees; the way the ambulance's front faces) where a parked ambulance stands. The first one on the map is EMS's site. |
| `AmbulancePrefab` | `prefabs/drn/vehicles/ambulance.prefab` | prefab path or `""` | The drivable ambulance parked at each station's `Bay` (the `drn.ambulance` car). `""`: no ambulances, and EMS may then go on duty in any vehicle. |
| `AmbulanceModel` | | model path | No longer used. Files that still name it load as before. |
| `AmbulanceReturnSeconds` | 180 | 10–3600 | A bay's ambulance left more than 200 units from its bay with nobody driving goes back after this long. A destroyed one comes back too. |

`MapId` is the map's package id in lower case (for example `thieves.rpdowntown3t`) or a decimal Workshop id. To find a spot, stand there in game and read your position with `getpos`; the NPC stands on its origin.

Example: [medical.example.json](medical.example.json).

```json
{
  "HoldSeconds": 30,
  "NpcResponseSeconds": 120,
  "Doctors": [ { "MapId": "thieves.rpdowntown3t", "Position": [ -2400, 900, 0 ], "Yaw": 90 } ],
  "Stations": [ { "MapId": "thieves.rpdowntown3t", "Position": [ -2600, 1200, 0 ] } ]
}
```

The positions above are placeholders, not surveyed spots.

## Commands

| Command | Who | Does |
|---|---|---|
| `rp_ems_call` | downed player, or a witness | Call EMS for yourself, or (alive) for the nearest downed player within `WitnessCallRange`. |
| `rp_ems_cancel` | downed player | Withdraw the call. |
| `rp_medical_respawn` | downed player | Stop waiting and respawn now. |
| `rp_ems_calls` | on-duty paramedic | List open calls with directions. |
| `rp_ems_accept [n]` | on-duty paramedic | Take call n (default: the oldest open one). |
| `rp_ems_revive [n]` | on-duty paramedic at the body | Revive the caller (default: your accepted call). |
| `rp_medical_offer <heal\|treat\|revive> [SteamID64]` | hospital or EMS staff on duty | Offer care to the player you face (or the nearest body for revive). |
| `rp_medical_accept`, `rp_medical_decline` | patient | Answer the offer. |
| `rp_medical_reload` | server console | Reload `darkrp/medical.json`. |

## Editor dev session

With `rp_dev_session 1` in editor play mode, `rp_dev_medical` runs the same flow on an in-memory backend with short timings (hold 20 s, accept 20 s, NPC crew 15 s). See the comment at the top of `GameManager.Medical.Dev.cs` or run `rp_dev_medical help`:

- `role none|doctor|nurse|paramedic`, `duty 0|1`: the local player's medical role and duty;
- `staffed 0|1`: other hospital staff on duty (the NPC doctor leaves); `ems 0|1`: a stand-in paramedic on duty (calls wait for a paramedic); `broke 0|1`: every patient fails to pay;
- `doctor`: place an NPC doctor post in front of you; `use`: press Use on the nearest NPC doctor (opens the treatment screen without the Use key); `ambulance`: an ambulance bay 300 units in front of you, with the drivable ambulance parked in it; `patient [0]`: a downed Test Patient with an EMS call in front of you (0: not called yet, so you can call for it with `rp_ems_call`);
- `hurt [n]`, `die`: take damage or die; `answer`, `arrive`: the Test Paramedic accepts your call and revives you;
- `offer heal|treat|revive`: the Test Doctor offers you care.
