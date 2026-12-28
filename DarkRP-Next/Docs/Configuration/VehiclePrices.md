# Vehicle price approvals

Keep `darkrp/vehicle-prices.json` in server `FileSystem.Data`. This optional file applies across maps. Prices stay out of public model assets. The [vehicle listings](../VehicleListings.md) are read-only. Browsing never charges money, spawns a vehicle or grants ownership.

Start with the [empty JSON object](vehicle-prices.empty.json) (`{}`) to approve nothing. A blank file fails validation. The [worked example](vehicle-prices.example.json) uses the [Millhaven fleet](../../Examples/Addons/Millhaven) IDs. For other packs, replace both with IDs from successful vehicle discovery. Check the result against the [schema](vehicle-prices.schema.json).

- Each key is an exact `pack.vehicle` ID. Each part must match `[a-z][a-z0-9_]{0,31}`. Display names and model paths cannot substitute for IDs.
- Supply exactly one field per entry. `{"Price":12500}` allows a quote of 12,500. Use plain integers from 1 through 2,147,483,647.
- Use `{"Purchasable":false}` to block a model explicitly. Blocked and omitted IDs both return false with price zero.
- Every entry, including a block, must exist in the discovered catalog. The loader also rejects duplicate keys, unknown fields and decimal or exponent spelling. Schema validation alone cannot enforce all these checks.

## Compare local copies offline

From the project root in PowerShell 7, run [Compare-VehiclePrices.ps1](Compare-VehiclePrices.ps1) with the previous and proposed policies and the complete list of proposed `.drnveh` paths. Use `-Definitions @()` for an empty fleet. Each invocation reads the files independently without changing them.

```powershell
$d = './Docs/Configuration'
$fleet = './Examples/Addons/Millhaven/Assets/millhaven/fleet'
$cart = "$fleet/market_cart.drnveh"
$pod = "$fleet/survey_pod.drnveh"
$prices = "$d/vehicle-prices.example.json"
$empty = "$d/vehicle-prices.empty.json"
$compare = "$d/Compare-VehiclePrices.ps1"
& $compare -Before $empty -Candidate $prices -Definitions $cart,$pod
& $compare -Before $prices -Candidate $prices -Definitions $cart
& $compare -Before $prices -Candidate $empty -Definitions $cart
```

1. **Add the fleet.** Expect `Priced` and 12,500 for the cart and `Blocked` for the pod. Blank prices mean no quote.
2. **Remove just the pod definition.** The identical policy gives `Changed = False` for both entries. The pod still shows `Blocked` with `MissingDefinition = True`. If discovery also lacks the pod, this one stale rule rejects the whole refresh, including any cart price change.
3. **Withdraw both rules.** With the empty candidate, both IDs show `Omitted`. The retired pod has `Defined = False` but no missing rule dependency. To keep just the cart at its original price, use `{"millhaven.market_cart":{"Price":12500}}` instead.

Check every `MissingDefinition` flag before applying prices. `Changed` compares only rule states and amounts. An unchanged block still requires its model. A previous rule can disappear along with its definition.

Duplicate IDs, repeated fields and invalid prices stop comparison before any rows appear. The script expects exactly the three Millhaven fields `VehicleId`, `DisplayName` and `Model`. It checks the name and `.vmdl` suffix locally. Only host discovery can establish whether a valid model actually loads. The comparison cannot report live listings or retained approvals.

## Refresh and removal

The dedicated host refreshes during initialization. Run `rp_vehicles_refresh` on the host after editing prices or changing packs. Look for `Vehicle listings refreshed from 2 models.` when only the two Millhaven models are mounted. This counts discovered models, including blocked and unpriced ones.

A missing initial file lists nothing. Use `{}` and refresh to clear prices. A failed refresh, including deletion after a successful file load, **pauses listings** even though the loader retains prior prices. Fix the problem and refresh again.

For a valid page request with listings active, the host checks model IDs, display names and model paths against the approved catalog. A mismatch or failed discovery pauses listings until a successful refresh, even after remounting. Content changes at an unchanged path cannot be detected from metadata alone.

## Check a connected player page

Characters, Vehicles, Commerce and Economy are [enabled by default](settings.example.json). Inventory is independent. Connect a player with a ready profile and allow at least 0.25 seconds between requests.

1. In the player console, enter `rp_vehicles` or `rp_vehicles 1`. Check private replies (**P**). With the worked example, expect `Market Cleanup Cart (millhaven.market_cart) — $12500`. The survey pod stays hidden.
2. Try `rp_vehicles 2`. With just that one price, expect `No vehicle listings on this page.` Pages start at 1 and contain up to three priced models in ordinal ID order. Blocked and unpriced models take no slots. The reply includes a next-page command only when more priced models remain.
3. To use the guide, open `rp_help`, select **Shop** and press **V** to show vehicle prices. Choose a page with **PgUp** or **PgDn**, then press **B** to request it. Products and vehicles keep separate page numbers. After reconnecting, reopen the guide and select Shop again.

| Player result | What to check |
| --- | --- |
| `No vehicle listings on this page.` | Retry page 1. If that is empty too, check for a missing initial file, an accepted `{}` or no approved prices. |
| `Use rp_vehicles 1 to browse.` | The page number is outside 1–715,827,882. Start with page 1. |
| `Vehicle listings unavailable.` | Check discovery and the host log. Repair the pack or prices and run `rp_vehicles_refresh` successfully. |
| `Vehicle listings disabled.` | Check Vehicles, Commerce and Economy with `rp_settings_status`. |
| No reply | Check the connection, profile readiness, active settings, Characters and request timing. |

## QA reproduction

1. Supply `millhaven.market_cart` and `millhaven.survey_pod`. With no file, expect no offers. Load the worked example. Only the market cart should return 12,500.
2. Change the market cart price to 1 and omit the blocked survey pod from the supplied IDs. Refresh and expect unavailable listings. The retained 12,500 must stay hidden. Repeat with a duplicate discovered ID, duplicate Price field, zero, overflow or a read failure.
3. Restore discovery and load the empty example. Every lookup should return false and zero. Repeat after restart with no file. Neither operation should write to storage.

## Player console shortcuts for driver passes

Read private replies (**P**). These commands default to English. Use `true` or `fr` for French and `false` or `en` for English.

- `rp_garage_incoming` reads your current preference. For a French status check, use `rp_garage_incoming status fr`.
- `rp_garage_incoming default` clears your personal choice and follows the server default, including future changes. Any active pause keeps its original deadline.
- `rp_garage_incoming pause` blocks new passes for five minutes. Use `rp_garage_incoming resume` to end the pause early. Reception follows your saved choice or the current server default. Existing passes stay intact.
- `rp_garage_incoming none` declines new passes. Use `short` for two-minute passes only, `timed` for two- or ten-minute passes, or `all` for all durations the server allows. These choices last until you leave and keep existing passes intact.
- `rp_garage_terms [french]` reads the server rules, your grant allowance when enabled and your incoming preference. Try `rp_garage_terms fr`. This check leaves all settings and passes unchanged.
- `rp_garage_passes borrowed [page] [french]` lists passes you hold. Use `issued` for passes you granted. Each page shows up to three passes. The first page is 1. Try `rp_garage_passes issued 2 fr`.
- `rp_garage_passes suspended-borrowed 1 en` lists return codes for live passes suspended by an owner lock. Use `rp_garage_passes suspended-issued 1 fr` for your corresponding vehicle IDs in French, including parked cars. Each private reply page shows up to three entries. Reading a page leaves passes and locks unchanged.
- `rp_garage_passes next-borrowed` or `rp_garage_passes next-issued` shows the next timed pass to expire. Session passes have no timed expiry. Omit the page or use 1, as in `rp_garage_passes next-issued 1 fr`. Neither lookup returns or revokes a pass.
- `rp_garage_inspect_borrowed <reference> [french]` checks one pass you hold. Replace `<reference>` with the 32 lowercase hexadecimal return code from `rp_garage_passes borrowed`. Owned vehicle IDs do not work here. Inspection leaves the pass in your possession. Returning it requires a separate action.

## Player console shortcuts for garage usage

Use `rp_garage_usage` to read your private capacity summary in private replies (**P**). Use `rp_garage_usage locks` for a summary of guest access locks. Both summaries accept only page 1, which you can omit.

For usage by model, try `rp_garage_usage active 1` or `rp_garage_usage parked 1`. For vehicle titles with guest access locked, use `rp_garage_usage locked 1`. Lists show up to three entries per page. Use `fr` or `true` after the page for French, as in `rp_garage_usage locked 2 fr`. English is the default and accepts `en` or `false`. These checks leave vehicles and access unchanged.

Use `rp_garage_find all "Harbor Van"` to count your active and parked vehicles with that full title. Quote multiword titles. Either the English or French title matches. Try `rp_garage_find locked "Harbor Van" fr` for a French reply counting only vehicles with guest access locked. This lookup leaves your selection unchanged. Use `rp_vehicle_find` separately for catalog prices.

Use `rp_garage_seats active 3` to find your active vehicles with an empty driver seat and at least three free passenger seats. Use `rp_garage_seats parked 3 1 fr` for page 1 in French of your parked vehicles designed for at least three passengers. Choose a minimum from 1 to 8, excluding the driver. Parked results give design capacity only. They leave seat availability and retrieval unchecked. Neither search moves a vehicle or reserves a seat.

Use `rp_garage_nearest active` to locate your closest eligible unoccupied vehicle or `rp_garage_nearest parked fr` for your closest eligible parked vehicle in French. To narrow a parked search, put the exact lowercase model ID after the language, as in `rp_garage_nearest parked en millhaven.market_cart`. The model filter applies only to parked vehicles. Read the private direction and distance in private replies (**P**). The search leaves vehicles in place.

Copy an exact lowercase model ID from your usage page. For example, `rp_garage_model summary millhaven.market_cart` shows your counts for that model and your overall garage room. The summary accepts only page 1. Use `rp_garage_model occupied millhaven.market_cart 1` for occupied vehicle IDs without occupant details. Use `active` or `parked` for titles in that state, as in `rp_garage_model parked millhaven.market_cart 1 fr`. Lists start at page 1 and show up to three matches per page. These private searches leave ownership and vehicles unchanged.

For one owned vehicle, copy its 32 lowercase hexadecimal ID from your garage or issued pass list. Use `rp_garage_inspect_owned seats <vehicleId>` for active seat availability, `driver` for driver access or `issued` for the pass you granted. Replace `<vehicleId>` with the vehicle ID and append `fr` for French. Borrowed pass return codes are separate. These private checks leave access and occupants unchanged. The [dedicated operator command](OperatorCommands.md) remains `rp_garage_inspect <vehicleId>`.

## Optional dedicated garage assignments

Use this only for vehicles already present at scene startup. A mounted model definition alone cannot create a vehicle. On each eligible, unowned, host-controlled network root with a FourWheelVehicle, put one enabled [Garage Vehicle Marker](../../Code/Roleplay/Modules/Vehicles/Shared/GarageVehicleMarker.cs). Set MapId to the canonical launch map ID and VehicleKey to a stable, unique key such as `harbor.depot_one`. Use lowercase pack.item syntax for the key. Keep account IDs out of scene components.

On the server, the optional file is `darkrp/garage-assignments/<canonical-map-id>.json`. Replace both placeholders below with a public individual SteamID64 and the exact positively priced model ID matching the existing vehicle. A model path shared by several IDs is ambiguous.

```json
{
  "harbor.depot_one": {
    "Account": "<17-digit SteamID64>",
    "ModelId": "<pack.vehicle>"
  }
}
```

The file accepts up to 128 entries and 65,536 characters. Missing files and `{}` leave manual binding available. The host checks the selected map, vehicle approvals, empty seats, ownership and account limits before applying the entire batch on the first update. A missing or duplicate key, including a disabled duplicate marker, rejects the batch. A successful manual assignment or release before that update takes precedence and cancels the batch.

Before restarting, run `rp_garage_preview` in the dedicated host console. It reads the file against current map settings, markers and active vehicle price approvals. It counts the proposed file against per-account limits independently of existing assignments. Parked vehicles require a startup recheck. Any failed entry blocks the batch. The report shows up to eight problem keys and leaves live ownership and pending startup work unchanged.

If startup rejected the file, correct it and run `rp_garage_preview`, then `rp_garage_apply` in the dedicated host console. Apply rereads the file and checks the original map and markers, current approvals, empty seats and limits. A rejected retry leaves ownership unchanged. Correct the cause and retry explicitly. A successful retry consumes the recovery opportunity.

Recovery is unavailable while startup is pending, after a successful batch or after any successful manual bind or release in that scene. A file absent at startup or an initial `{}` leaves automatic assignments off. Use manual binding or wait for a new scene startup in those cases.

### Check and release a garage assignment

To distinguish several cars of the same model assigned to one owner, run `rp_garage_list_owner_model <SteamID64> <modelId> [page]` in the dedicated host console. Each page contains up to eight matching roots in GUID order. Check the intended root before reassignment.

Use `rp_garage_list_model <modelId> [page]` in the dedicated host console to find assignments for one approved model. For example, `rp_garage_list_model millhaven.market_cart 1` shows up to eight matching scene roots in GUID order, including parked cars. Use the exact ID. The command distinguishes a model without current approval from an approved model with no matching assignments. Use `rp_garage_list_parked` to investigate withdrawn approvals.

Run `rp_garage_list_unassigned [page]` in the dedicated host console to find current scene roots without an assignment. Each page shows up to eight roots. A dash means no approved model could be verified. Even a listed model needs a separate `rp_garage_check_bind` for the intended account and vehicle.

In the dedicated host console, run `rp_garage_list 1` to find the startup key and current root GUID. To review one owner's current assignments, use `rp_garage_list_owner <SteamID64> [page]`. Pages start at one and show up to eight matching roots in GUID order. Wait for pending startup assignments to finish before checking. The list distinguishes active, inactive and parked vehicles and explains missing approvals for parked vehicles. Use the 32 lowercase GUID digits without dashes.

1. Run `rp_garage_check_unbind <original SteamID64> <root GUID>`. The check leaves the assignment, guest pass and lock unchanged. If parked, retrieve the vehicle first. If occupied, wait for everyone to leave. For an unavailable binding, verify the original account and current scene root.
2. To release the active, empty vehicle for this scene, run `rp_garage_unbind <original SteamID64> <root GUID>`. This repeats all checks even after a successful preview.
3. For a new assignment, run `rp_garage_check_bind <SteamID64> <root GUID> <model ID>`, then `rp_garage_bind` with the same arguments.

Never save the runtime GUID as a startup key. Settings and vehicle refreshes do not reapply assignments. Remove an entry from the private file before the next scene startup to keep it released.

## Player-owned cars

Players can also own cars that the garage stores and brings out on demand. These are separate from the map-placed cars above.

- **Ownership.** Each account's cars are kept in `drn_vehicles/<SteamID64>/` in the server's data folder. Every change is written once and never edited. A row's receipt stops a retried grant from adding a second car.
- **Getting a car.**
  - A car dealer sale grants one. The dealer sells only models priced in its store file (`CarPrices`, owned by Stores) and checks the buyer has room before charging.
  - An operator can grant one with `rp_vehicle_grant <SteamID64> <modelId>` in the server console.
  - `rp_vehicle_owned <SteamID64>` lists a player's cars, with each car shown as out or stored.
  - Built-in models: `drn.hatchback`, `drn.hatchback_red`, `drn.pickup` and `drn.pickup_yellow` (sold by default), `drn.police`, `drn.taxi`, `drn.box_truck`, `drn.ambulance` and `drn.service_van` (work vehicles), and `drn.buggy` (the Sandbox buggy, no longer sold; saved ones keep working). A dealer sells any of them once it is in `CarPrices`. Every addon vehicle pack entry that ships a `Prefab` (see Docs/Addons/VehicleModels.md) can also be owned, under its pack id; entries without a prefab are metadata only. Packs are re-read at most every 10 seconds. A player may own up to 10 cars.
- **Taking a car out.** In **M → Garage**, select a parked car and choose **Take out**. It appears on flat ground a few metres in front of the player, owned by them. A player can have only one owned car out at a time.
- **Storing a car.** Choose **Park** with the car empty, stopped and within 256 units. This removes it from the world.
- **When cars return to the garage.** A car that is out goes back to the garage when its owner leaves. After a server restart, every owned car is in the garage.
- **Modules.** Owned cars need `Modules.Vehicles` on. They do not use the price rules above.

To test, grant yourself `drn.hatchback` and open **M → Garage** on a dedicated server. In the editor, use the dev session (`rp_dev_session 1`), which shows a stand-in fleet.

## Job cars

Ambulances, police cars, taxis, the box truck and the service van are parked for staff at bays. They cost nothing, belong to nobody and are never saved. The bays and prefabs are set per job: [Medical.md](Medical.md), [Laws.md](../Laws.md) and [Services.md](Services.md).

- **Driving.** Only staff on duty at the car's business can drive it; anyone else is put out of the driver seat. Each player can have one job car out at a time and must park it at its bay before taking another.
- **Passengers.** Staff on duty can get in at any time. Other players can ride while staff on duty are at the wheel.
- **Going back.** A car left away from its bay with nobody driving returns after the job's return time. When its driver goes off duty or leaves the server, the car goes at once, unless another staff member on duty is in it; anyone still inside is put out first.
- **Bays.** One car per bay. A new one appears only while no player, vehicle or prop stands in the bay.
