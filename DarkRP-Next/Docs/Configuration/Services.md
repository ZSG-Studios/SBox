# Services: garage, taxi company, courier company

Owned by the Services role (`Code/Roleplay/Modules/Services`, `Configuration/ServicesPolicy.Server.cs`).
Business-Plan §3. Three service businesses, each a normal Business record (owner, roles, cuts, wages, account):
`drn.mechanic` (Downtown Garage, type `service.mechanic`), `drn.taxi` (City Cabs, `service.taxi`) and
`drn.courier` (City Couriers, `service.courier`). Players can also found their own of each type (Business).

## Who decides what
| Setting | Who | Where |
|---|---|---|
| Repair, refuel and fare fees | The business owner (Prices permission), within the type's MinFee..MaxFee | Business manager screen; bounds in `darkrp/business.json` (`Types[].Services`) |
| Role cuts and wages (mechanic 35 %, driver 60 %, courier 50 % by default) | The owner | Business manager screen |
| Rates, ranges, timers, caps, switches | The server owner | `darkrp/services.json` (below) |
| Where the garage, depot, taxi office and recipient doors are | Admins in game | `drn_services/posts/<map>.json` via `rp_services_place` |

## `darkrp/services.json`
Every field is optional. An unknown field, a wrong type or a value out of range rejects the whole file; the last good
settings stay and the host logs why. Reload with `rp_services_reload` (admin).

| Field | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | true | | All services on or off |
| `MechanicEnabled`, `TaxiEnabled`, `CourierEnabled` | true | | One service on or off |
| `RequestIntervalMs` | 250 | 0–5000 | Minimum gap between two requests from one player |
| `ConditionEnabled` | true | | Vehicles wear from crashes (off: no wear, no repairs) |
| `SafeImpactSpeed` | 400 | 0–10000 | Impact speed (units/s) that does no damage |
| `FatalImpactSpeed` | 1400 | 1–20000 | Impact speed that takes 100 condition at 100 % (must be above Safe) |
| `DamagePercent` | 50 | 0–1000 | Share of the impact damage applied |
| `BrokenAt` | 15 | 0–99 | At or below this condition the vehicle limps |
| `FuelEnabled` | true | | Vehicles use fuel while the engine runs |
| `UnitsPerTank` | 120000 | 1000–10000000 | Units a full tank lasts |
| `LimpSpeed` | 12 | 5–150 | Top speed (mph) of a broken or empty vehicle |
| `GarageRange` | 700 | 64–5000 | Customer and vehicle must be this close to the garage's mechanic post |
| `WorkRange` | 250 | 32–2000 | A mechanic must be this close to the vehicle to do the job |
| `RepairRequestSeconds` | 300 | 10–3600 | A garage request waits this long for a mechanic |
| `NpcMechanic` | true | | With no mechanic on duty, the NPC mechanic works at the type's base fee |
| `CallSeconds` | 180 | 10–3600 | A taxi call waits this long for a driver |
| `StartRange` | 250 | 32–2000 | Driver and customer must be this close to start the meter |
| `RideRange` | 300 | 32–2000 | The meter only runs while the customer stays this close to the driver |
| `RequireVehicle` | true | | The driver must sit in a driver's seat to start a fare (and taxi duty is allowed anywhere while driving) |
| `FarePerThousandUnits` | 20 | 0–10000 | Added to the base fare per 1000 units ridden |
| `FarePerMinute` | 5 | 0–10000 | Added per started minute of the ride |
| `MinFare`, `MaxFare` | 10, 1000 | | Fare bounds |
| `MaxRideSpeed` | 2500 | 100–20000 | Faster movement (teleports) isn't metered |
| `MaxRideMinutes` | 30 | 1–240 | A fare ends and is charged by itself after this |
| `DepotRange` | 300 | 64–5000 | Couriers take parcels this close to the dispatcher |
| `HandoverRange` | 150 | 32–1000 | Couriers hand over this close to the recipient |
| `MinDistance`, `MaxDistance` | 1500, 20000 | | Recipient doors chosen within this distance of the depot |
| `BasePay`, `PayPerThousandUnits` | 40, 12 | | Courier pay: base + rate per 1000 units from depot to door |
| `MinPay`, `MaxPay` | 20, 400 | | Courier pay bounds |
| `MaxCourierSpeed` | 1200 | 100–20000 | A parcel can't be handed over sooner than distance ÷ this |
| `ParcelSeconds` | 900 | 30–7200 | An undelivered parcel returns to the depot unpaid after this |
| `ShipmentsEnabled` | true | | Stores' wholesale stock travels as a shipment (off: stores restock at once, no shipping fee) |
| `ShipmentBaseFee` | 30 | 0–1,000,000 | Shipping fee per shipment, added by Stores to the wholesale charge |
| `ShipmentFeePerUnit` | 2 | 0–10,000 | Plus this per unit |
| `ShipmentMaxFee` | 400 | 0–1,000,000 | At most this; not below `ShipmentBaseFee` |
| `MechanicCarPrefab` | `prefabs/drn/vehicles/service_van.prefab` | prefab path or `""` | The car parked at a mechanic company's van posts; `""` for none |
| `TaxiCarPrefab` | `prefabs/drn/vehicles/taxi.prefab` | prefab path or `""` | The same for a taxi company |
| `CourierCarPrefab` | `prefabs/drn/vehicles/box_truck.prefab` | prefab path or `""` | The same for a courier company |
| `VanReturnSeconds` | 120 | 10–3600 | A van-post car left with nobody driving more than 200 units from its post for this long is parked back there |

Recipients are NPCs, so courier pay enters the economy (like the old courier pay); it is set here, not by the
business's `delivery` fee, so owners can't raise it. The courier's role cut goes to their bank, the rest to the business
(the city treasury for the city-owned `drn.courier`).

## `drn_services/posts/<map>.json`
Runtime data (not config), so it lives in a `drn_*` folder. An older `darkrp/services/<map>.json` is read once and copied
here on first load; the old file is left as it was.
```json
{ "Posts": [
  { "Id": "downtown.garage", "Kind": "mechanic", "Business": "drn.mechanic", "Title": "Sal", "Address": "", "Position": [0, 0, 0], "Yaw": 90 },
  { "Id": "downtown.depot", "Kind": "dispatcher", "Business": "drn.courier", "Title": "Dispatch", "Position": [0, 0, 0], "Yaw": 0 },
  { "Id": "downtown.cabs", "Kind": "office", "Business": "drn.taxi", "Position": [0, 0, 0], "Yaw": 0 },
  { "Id": "harbor.alvarez", "Kind": "recipient", "Title": "Mrs. Alvarez", "Address": "14 Harbor Street", "Position": [0, 0, 0], "Yaw": 180 }
] }
```
- `mechanic`: the garage. The NPC mechanic stands here while no mechanic is on duty; customers ask within `GarageRange`.
  Use on the mechanic opens a screen with the vehicle's gauges and the price of Repair and Refuel.
- `dispatcher`: the courier depot. The dispatcher NPC always stands here (Use: a screen to take or hand back a parcel).
- `office`: the taxi company's duty site (no NPC). Drivers can also go on duty beside one of the company's parked taxis.
- `recipient`: a front door. The recipient NPC stands there only while a parcel is addressed to them.
- `van`: a company car parked at the garage, taxi office or depot while Services is on: the service van, a taxi or the box truck, by the post's business (`MechanicCarPrefab`, `TaxiCarPrefab`, `CourierCarPrefab`). No NPC, no duty site, nobody's owned car. It follows the [job car rules](VehiclePrices.md#job-cars).
The first non-recipient post of a business is its duty site and its place on the City page.

Admin commands (dedicated host): `rp_services_place <mechanic|dispatcher|recipient|office|van> <area.name> [business] ["Name"] ["Address"]`
(look at the floor; the NPC faces you), `rp_services_remove <id>`, `rp_services_list`, `rp_services_reload`.

### Built-in posts (thieves.rpdowntown3t)
With no post file, the downtown map uses these, from Downtown's R1 survey ([Sites.md](../Downtown/Sites.md), ad3b2a95). They are
real NPCs; no floating marker points at them. Saving with `rp_services_place` writes them to the file with the new post.
Every standing spot is **check** (not yet seen in the editor); Downtown's R9 confirms or moves them.

| Id | Kind | Where | Note |
|---|---|---|---|
| `downtown.svc_dispatcher` | dispatcher | (-1330, 900, 0) yaw 90 | By the garage attendant; R1 found no depot. R9 picks the depot |
| `downtown.svc_mechanic` | mechanic | (-1570, 900, 0) yaw 90 | By the garage attendant; R1 found no repair yard |
| `downtown.svc_van` | van | (-728, 2016, 0) yaw 0 | The mechanics' service van |
| `downtown.svc_courier_van` | van | (-1032, 1808, 0) yaw 90 | The courier company's box truck |
| `downtown.svc_taxi_office` | office | (-180, 120, 0) | West edge of the central square |
| `downtown.svc_taxi_1`, `downtown.svc_taxi_2` | van | (-190, -130, 0), (-190, 20, 0) yaw 180 | The taxi company's taxis, by its office |
| `downtown.to_bank` | recipient | (248, -1174, 0) yaw 90 | Outside the bank (pair450) |
| `downtown.to_hardware` | recipient | (-2112, 526, 0) yaw 90 | Outside Parker Building Materials (pair008) |
| `downtown.to_corner` | recipient | (-1064, 534, 0) yaw 90 | Outside the corner shop (pair015) |
| `downtown.to_gunshop` | recipient | (-3600, 2474, 0) yaw -90 | Outside Ammonation (door086) |
| `downtown.to_cityhall` | recipient | (594, -2280, 0) yaw 180 | Outside City Hall (pair016) |
| `downtown.to_clinic` | recipient | (-5864, 1430, 0) yaw 90 | Outside the clinic (pair001) |
| `downtown.to_jobs` | recipient | (392, 1998, 0) yaw 90 | Outside the jobs office (pair029) |

Each recipient stands 90 units outside its door (doors open inward) and 80 to one side, facing the street; it appears
only while a parcel is addressed to it. Not built in yet: the courthouse door (its steps are custody release points).

## Shipments (with Stores)
When store staff restock wholesale, Stores charges the wholesale cost plus the shipping fee and posts a shipment. It waits
at the courier depot, saved in `drn_services/shipments/<map>.json`, so a restart never loses one. A courier on duty who takes
a parcel at the dispatcher gets the oldest shipment first and is credited the shipping fee (with their cut) on handover.
The store's own staff on duty can also Collect it at the dispatcher and carry it unpaid. The handover is **Hand over** in
the menu within `HandoverRange` of the store's door; then Stores adds the stock, once. A shipment taken and not handed over
in `ParcelSeconds` goes back to the depot.

## Player commands
`rp_services` (status), `rp_taxi_call [business]`, `rp_taxi_cancel`, `rp_taxi_accept [n]`, `rp_fare_start`, `rp_fare_end`,
`rp_repair [business]`, `rp_refuel [business]`, `rp_repair_cancel`, `rp_repair_accept [n]`, `rp_repair_do`,
`rp_courier_take [business]`, `rp_courier_drop`. The M menu's Services page and the NPC screens use the same requests.

## Dev session (editor)
`rp_dev_session 1`, then `rp_dev_services driver|mechanic|courier|busy|empty|npcs 0|1` (`npcs 1` puts a mechanic, a dispatcher
and a recipient in front of you), and `rp_dev_vehicle_gauges <condition> <fuel>` for the vehicle within 5 m (low fuel, limping).
