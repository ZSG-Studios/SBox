# Places and NPCs

Owner: Places & NPCs (`Code/Roleplay/Modules/Npcs`). User decision (2026-12-18): every job, store and point of
interest is a real NPC, player or object. No floating or hidden world marker is left. Finding places is the City page
(UI City), which is the directory and map.

## Downtown buildings (thieves.rpdowntown3t)

Which building is which, mirrored from Downtown's survey ([Docs/Downtown/Sites.md](Downtown/Sites.md), R1, ad3b2a95),
which stays the source: entrances, room sizes and every site value are there. This list says which real NPC or object
serves each one.

| Building | Entrance (door id, floor midpoint) | Served by |
|---|---|---|
| Bank | pair450 (168, -1264, 0) | Teller post `downtown.bank` behind the left teller window, with its desk ATM; Banking's street ATMs elsewhere; Services' courier recipients stand outside this and the other surveyed doors |
| Gun shop ("Ammonation") | door086 (-3520, 2564, 0) | Stores' site downtown.gun_1 (clerk NPC when no staff are on duty; a38529c5) |
| Hardware store ("Parker") | pair008 (-2032, 436, 0) | Stores' site downtown.hardware_1 (a38529c5) |
| Corner shop (general) | pair015 (-984, 444, 0) | Stores' site downtown.general_1 (a38529c5) |
| City Hall | pair016 (684, -2360, 0) | Permits desk post `downtown.cityhall_desk` in the lobby; a lockdown city door |
| Clinic (hospital) | pair001 (-5944, 1340, 0) | Medical's doctor NPC and station |
| Jobs office | pair029 (472, 1908, 0) | Job center clerk post `downtown.jobcenter` |
| Police / courthouse | pair028 (-864, -1220, 0) and pair027 | Police front desk post: not placed until the lobby is looked at; custody cells and release points are Government's |
| Spawn corner | (-1620, 1180) | City greeter post `downtown.greeter`; garage attendant `downtown.garage` nearby at (-1450, 900, 0), with Services' courier dispatcher (-1330, 900, 0) and mechanic (-1570, 900, 0) beside it (fc8693cf) |

Not on the map's street entrances: the theatre, a restaurant, a police-department sign and any car lot (Sites.md).

## 1. Marker inventory

Every floating label, arrow, distance indicator and hidden map marker in `Code/` as of 2026-12-18, who owns it, and
what real thing replaces it. "Keep" rows are attached to a real object and aren't wayfinding markers.

| # | What | Where | Owner | Kind | Replaced by | Status |
|---|---|---|---|---|---|---|
| 1 | "City guide · N m" point (arrow, distance, Use opens Home) | `Client/DowntownServices.cs` (first point) | Client UI | floating HUD prompt + arrow | City greeter NPC at spawn (post `downtown.greeter`) | DONE: point removed (Client UI 53f2657); Addons' legacy greeter deleted (79e92c4); the `downtown.greeter` post is the only greeter |
| 2 | "Shop · N m" point | `Client/DowntownServices.cs` | Client UI | floating HUD prompt + arrow | Stores' city store clerks (`DrnStoreSite` + clerk NPC) | DONE: Stores' gun_1, hardware_1 and general_1 clerks (a38529c5); point deleted with the file (Client UI e50fe48) |
| 3 | "Jobs · N m" point | `Client/DowntownServices.cs` | Client UI | floating HUD prompt + arrow | Job center clerk NPC (post `downtown.jobcenter`), Use opens Jobs | DONE: point removed (Client UI 487d0fd) |
| 4 | "Garage · N m" point | `Client/DowntownServices.cs` | Client UI | floating HUD prompt + arrow | Garage attendant NPC (post `downtown.garage`), Use opens Garage | DONE: point removed (Client UI 487d0fd) |
| 5 | `DowntownServices` itself | `Client/DowntownServices.cs` + `.scss` | Client UI | system | Deleted once rows 2–4 are gone; QA drops its part of `ServerTests/Client` ServiceEntryChecks | DONE: file and sheet deleted (Client UI e50fe48) |
| 6 | Courier indicator (distance and bearing to the drop) | `Modules/Jobs/Client/CourierIndicator.cs`, mounted by `Client/Interface/HUD/DrnHudMount.World.cs` | HUD (mount), Client UI (file) | floating HUD distance/bearing | Services' depot dispatcher and door recipients (`DrnServicePost`), plus the route on the City map | DONE: Services' built-in downtown courier NPCs (fc8693cf); HUD unmounted it (aec6c8c3); file and sheet deleted (Client UI f596fc60) |
| 7 | `VendorMarker` (hidden vendor point, read by Commerce's NearbyVendor) | `Extensions/VendorMarker.cs`, `VendorBinding.Server.cs`; `Modules/Commerce/Server/*NearbyVendor*` | Addons (marker), Server (Commerce) | hidden map marker | Stores' visible counters and clerks (`DrnStoreSite`) | DONE: read removed (Server c47eb55), `VendorMarker` and `VendorBinding` deleted (Addons f48167b); QA drops `Contracts/Commerce/Nearby.cs` and its `CheckCommerce.ps1` entries |
| 8 | `JobSpawnMarker` (hidden per-job spawn candidates) | `Extensions/JobSpawnMarker.cs`, `JobSpawnCatalog.Server.cs` | Addons | hidden map data | Not a place players look for: a spawn point. Keep as spawn data; the job's premises are a business on the City page | Audited: keep (no world display) |
| 9 | `CustodyPointMarker` (detention and release points) | `Extensions/CustodyPointMarker.cs`, `CustodyPointCatalog.Server.cs` | Addons / Government | hidden map data | Not a place players look for; the cells and police station are real map objects | Audited: keep (no world display) |
| 10 | `DowntownOverlay` | `Modules/Downtown/DowntownOverlay.cs` | Downtown | system | Not a marker: it spawns real door, window and opening objects on the map | Audited: keep |
| 11 | `NoticeboardMarker`, `PropertyDoorMarker`, `GarageVehicleMarker` | `Extensions/`, `Modules/Vehicles/Shared` | Addons, Settings | identity on a real object | Already on a real board, door or vehicle | Keep |
| 12 | Door and owner labels, use prompt, nameplates | `Client/Interface/World/DrnDoorLabel`, `DrnOwnerLabel`, `DrnUsePrompt`; `Client/Interface/RosterWorld/DrnNameplate*` | HUD, Scoreboard | look-at labels | Already on a real door, object or player, shown up close only | Keep |
| 13 | `Api/CityGuide.cs` | `Code/Roleplay/Api` | Addons | API | No marker: it only opens M-menu pages | Keep |
| 14 | Bank (no place yet) | — | Banking | missing place | Bank teller NPC (post `downtown.bank`) + Banking's ATMs | DONE: the teller stands behind the bank's teller window at the surveyed spot (Sites.md) |
| 15 | Wiring endpoint chips and link preview | `Client/Interface/Spawn/DrnObjectCard.Markers.cs` (`DrnWireMarkers`) | UI Tools | build overlay on real props, only while C's inspector is open | Not a marker for a place: tool feedback on the objects being wired, like row 12 | Audited: keep (QA Modules 1af81bd1) |

Contract test (QA Modules, `ServerTests/Places`): `DowntownServices`, `CourierIndicator`, `VendorMarker` and the legacy
greeter are absent from `Code/` (all done 2026-12-19), no scene or prefab places a `VendorMarker`, and world-drawn
labels stay in the audited Kept files (rows 8–13 and 15).

### Still mounted (D-29, listed 2026-12-19 at 434f6cb, updated after f596fc60)

Everything else in the table above is gone or is identity on a real object. None is left (D-29 done, f596fc60); the rows stay as a record:

| Marker | File | Points at | Real NPC or object on main | Action |
|---|---|---|---|---|
| Jobs point | `Client/DowntownServices.cs` (was at -2070,900,0) | Jobs page | Job center clerk, post `downtown.jobcenter` (moved into the jobs office by the survey) | DONE: removed (Client UI 487d0fd) |
| Garage point | `Client/DowntownServices.cs` (was at -1450,900,0) | Garage page | Garage attendant, post `downtown.garage`, same spot | DONE: removed (Client UI 487d0fd) |
| Shop point | `Client/DowntownServices.cs` (was at -2270,900,0) | Shop page | Stores' gun_1, hardware_1 and general_1 clerks (a38529c5) | DONE: deleted with `DowntownServices` (Client UI e50fe48) |
| Courier indicator | was `Modules/Jobs/Client/CourierIndicator.cs`, mounted in `Client/Interface/HUD/DrnHudMount.World.cs` | the courier drop (distance and compass bearing) | Services' built-in dispatcher `downtown.svc_dispatcher` and recipients outside the surveyed doors (fc8693cf; table in [Configuration/Services.md](Configuration/Services.md), "Built-in posts") | DONE: HUD unmounted it (aec6c8c3); file and sheet deleted (Client UI f596fc60) |
| Legacy greeter (not a marker) | was `Extensions/CityGreeter.Server.cs`, `Extensions/DrnCityGreeter.cs` | a second greeter NPC | Places' `downtown.greeter` post | DONE: deleted (Addons 79e92c4); the post no longer stands down |

`DowntownServices` and its `.scss` were deleted with the Shop point (e50fe48). Medical's `DrnMedical.Directions`
("240 m north-east") is text in the EMS menu, not a world marker, so it stays.


## 2. NPC posts

`DrnNpcPostsSystem` (host) keeps one NPC standing at every post of the loaded map. Each NPC is Assets' outfit prefab
(`prefabs/drn/npc/outfit_<role>.prefab`) with Server's `DrnBusinessNpc` (a `drn_fixture`: unkillable, unpushable, never
wanders) and a `DrnNpcPost` for Use. NPCs are tagged `drn_npc_post`, never saved, and come back within seconds if removed.

| Kind | Use opens | Default role (outfit) |
|---|---|---|
| greeter | M menu, City page | greeter |
| teller | Banking's ATM screen, through a desk ATM 70 units in front of the teller (the customer side of the window) | teller |
| jobs | M menu, Jobs page | clerk |
| garage | M menu, Garage page | mechanic |
| permits | M menu, City page, Permits tab (`DrnCityPage.OpenPermits`; Government re-checks every permit action) | greeter (police desk: police_officer) |

**Use is host-checked:** the client only asks (`GameManager.RequestNpcPostOpen`). The host resolves the player from
`Rpc.Caller` and checks life, reach (eye to the NPC's chest within 160 units) and line of sight (nothing solid between
them but the NPC). Only then does it answer, and the client opens the screen. The page or ATM keeps its own host checks
for every action (Banking also checks the desk ATM's range).

**Where posts come from:** on a dedicated host, `darkrp/npcs/<map>.json` in the server's data folder; with no file,
the built-in list. In the editor dev session (`rp_dev_session 1`), the built-in list. A malformed file places no
posts and logs why, so a typo never puts an NPC in a wall.

```json
{ "Posts": [
  { "Id": "downtown.bank", "Kind": "teller", "Position": [-1870, 900, 0], "Yaw": 90,
    "Business": "", "Role": "teller", "Prefab": "prefabs/drn/npc/outfit_teller.prefab", "Name": "Bank teller" }
] }
```

The position above only shows the format; the built-in teller stands at (378, -2150, 0) behind the bank's window.
`Id` is lower-case `area.name`. `Kind` is greeter, teller, jobs, garage or permits. `Yaw` is optional (left out: face the
nearest player spawn). `Business`, `Role`, `Prefab` and `Name` are optional. At most 64 posts.

**Built-in posts, `thieves.rpdowntown3t`:**

| Post | Kind | Position | Yaw | Business | Source |
|---|---|---|---|---|---|
| downtown.greeter | greeter | (-1620, 1180, 32) | faces spawn | drn.cityhall | old City guide point; kept by the survey |
| downtown.jobcenter | jobs | (420, 1700, 0) | 90 | drn.cityhall | survey: inside the jobs office |
| downtown.garage | garage | (-1450, 900, 0) | faces spawn | — | old Garage point; kept by the survey |
| downtown.bank | teller | (378, -2150, 0) | 90 | — | survey: behind the bank's left teller window (space behind it not traced yet; R6 checks it) |
| downtown.cityhall_desk | permits | (800, -2250, 0) | 180 | drn.cityhall | survey: City Hall lobby, facing the entrance (R6 checks it); Government's desk for self-service permits |
| downtown.police_desk | permits | not placed yet | — | drn.police | Government; police_officer outfit, "Police front desk". Waits for a look inside the courthouse lobby: the public steps are custody release points (release_1, release_2), so no NPC stands there |

**Other roles' NPCs stay compatible, not duplicated:** Stores places store clerks per store site
(`darkrp/stores/<map>.json`, `DrnStoreUse`). Services (d3097fa) places its own dynamic posts from
`darkrp/services/<map>.json` (admins: `rp_services_place <kind>`), tag `drn_service`, `DrnServicePost` for Use:
`mechanic` (an NPC only while the garage has no mechanic on duty), `dispatcher` (always), `recipient` (an NPC only
while a parcel is addressed to them) and `office` (taxi duty site, no NPC). Medical places doctors and crews. All use `DrnBusinessNpc` on
Assets' outfit prefabs, so they look and behave the same. (Addons' legacy greeter was deleted in 79e92c4;
the `downtown.greeter` post is the only greeter.)

## 3. City directory data

`DrnPlaces.Posts(scene)` (client or host) lists the NPC posts standing now, read from the networked NPCs: post id,
name, kind, type ("City Hall", "Bank", "Job center", "Garage"), business id (empty: the city), staffed by ("npc") and
position. Businesses, stores and their owners, staffing and positions come from Business's directory
(`GameManager.RequestBusinessDirectory` → `BusinessDirectoryReply`). Service places and their staffing come from
`GameManager.LocalServices.Places` (Services). City ATMs come from `DrnPlaces.Atms(scene)` (`DrnAtmPlace`: id, name,
position; the teller's desk ATM is left out, because the teller is the Bank). The City page merges these rows with
store counters (`DrnStoreSite.In`) in `DrnCityPage.Places.cs`.

## 4. For server owners: placing NPC posts on your map

1. **Find the spot.** Join your server, stand where the NPC should stand, and look toward where customers will come
   from. In the console, run `rp_npcpost_here <kind> <area.name>`. For example, `rp_npcpost_here teller mycity.bank`
   prints `{ "Id": "mycity.bank", "Kind": "teller", "Position": [x, y, z], "Yaw": deg }`. It only reads your own
   position and changes nothing. Kinds:
   - `greeter`: opens the City page;
   - `teller`: opens the ATM screen;
   - `jobs`: opens the Jobs page;
   - `garage`: opens the Garage page.
   - `permits`: opens the City page's Permits tab (City Hall or police desk).
2. **Write the file.** Put the lines into `darkrp/npcs/<map>.json` in the server's data folder, inside
   `{ "Posts": [ ... ] }` and separated by commas. `<map>` is the map's package name, e.g.
   `darkrp/npcs/thieves.rpdowntown3t.json`.
3. **Optional fields:**
   - `Name`: the NPC's name, up to 32 characters;
   - `Business`: the business id it stands in for, e.g. `drn.cityhall`; empty means the city;
   - `Role`: the outfit id;
   - `Prefab`: your own outfit prefab.
4. **Reload.** The server reads the file every 10 seconds. Changed posts are re-placed within a few seconds, with no
   restart.
5. **Mistakes place nothing.** If the file has a mistake, no posts are placed, and the server log shows
   `[drn.npcs] darkrp/npcs/<map>.json: <reason>`. Fix it and save. Deleting the file goes back to the built-in posts
   (only `thieves.rpdowntown3t` has any). A file with `{ "Posts": [] }` turns posts off on that map.
6. **Check each post.** Players must be able to see the NPC's chest from where they stand, within 160 units. Use
   through a wall is refused. For a teller, the ATM screen opens from a point 70 units in front of the NPC, within
   `AtmUseDistance` (96 by default) of the player, so keep that point on the customer's side of any counter.

Store clerks are placed with Stores' `darkrp/stores/<map>.json`. Mechanics, dispatchers and taxi offices use
Services' `darkrp/services/<map>.json` (`rp_services_place`). ATMs use Banking's `Atms` in the map settings.
