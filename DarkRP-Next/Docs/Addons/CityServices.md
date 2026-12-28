# City services for addons: businesses, stores, banking, government, medical and services

This page shows what an addon can already do with the city systems, with one small example each. It only uses entry points the owning modules made public. `Rp.Banking` and `Rp.Stores` wrap Banking's and Stores' own calls at their request.

Two kinds of addon touch these systems:

- **Data packs** (server owner files, no code): a custom business type, a store with its own catalogue.
- **Compiled addons** (`Examples/Addons/Compiled`): C# that compiles into the server, runs only on the dedicated host and reads or charges through the module APIs below.

Everything here is host only. Off the dedicated host every read answers "no", empty or null, and every charge answers `Unavailable`.

| System | Addon entry point | Example |
|---|---|---|
| Business | `darkrp/business.json` (`Types`, `Seeds`); `DarkRPNext.Businesses` for compiled addons | [city-services.business.example.json](city-services.business.example.json), [ValetDesk.Server.cs](../../Examples/Addons/Compiled/ValetDesk.Server.cs) |
| Stores | `darkrp/stores/<map>.json` (`Sites`, `Products`); `Rp.Stores.TryRegisterSite` for compiled addons | [city-services.stores.example.json](city-services.stores.example.json) |
| Banking | `Rp.Banking.TryGetBalances` (read); Business's journaled money calls (`Balance`, `Treasury`, `PayFine`, `ChargeService`) | [CityAccounts.Server.cs](../../Examples/Addons/Compiled/CityAccounts.Server.cs) |
| Government | `Rp.Government`, `Rp.Laws` | [PermitCheck.Server.cs](../../Examples/Addons/Compiled/PermitCheck.Server.cs) |
| Medical and Services | `Businesses.OfType`, `Fee`, `Staffing`, `SetDutyCheck`, `StaffingChanged`, `DutyChanged` | [HospitalFees.Server.cs](../../Examples/Addons/Compiled/HospitalFees.Server.cs), [ValetDesk.Server.cs](../../Examples/Addons/Compiled/ValetDesk.Server.cs) |

## Business: a custom business type and roles

A new business type is a data entry in `darkrp/business.json`; no code is needed. The full key list is in [Configuration/Business.md](../Configuration/Business.md). The example adds a valet stand:

- **Type** `quayside.valet` in the `Service` group, foundable by players.
- **Roles:** an owner (rank 0, every permission), a head valet with `Serve`, `Prices`, `Hire` and `ViewAccount` and a 30% cut, and up to six valets with `Serve`, a 20% cut and a small wage.
- **Open role:** `valet`, so anyone can join while the city owns the stand.
- **Service:** `park` at $60 (owner may set $20–$300).
- **Seed:** one city-run stand, `quayside.valet_stand`.

Use your pack's own prefix for type and seed ids (`quayside.` here), so they never collide with built-in types (`store.*`, `medical.*`, `service.*`, `gov.*`). A type with a built-in id replaces the built-in one.

A compiled addon then charges the service through Business, never by moving money itself (`ValetDesk.TryPark`):

```csharp
if ( !Businesses.IsOnDuty( valet, id ) || !Businesses.Can( valet, id, DrnBusinessPermission.Serve ) ) return false;
var refusal = Businesses.ChargeService( id, "park", valet, customer, receipt );
```

`ChargeService` uses the business's own fee (the caller never names an amount). The customer pays cash first, then bank. Sales tax goes to the city, the valet's role cut goes to their bank, and the rest goes to the business account. Pass your own receipt `Guid` for the job: a retry with the same receipt never charges twice. Show `DrnBusinessText.Reason(refusal)` to the player.

## Stores: a custom store catalogue

A store is a site in the map's store file, `darkrp/stores/<map>.json` (format in [Modules/Stores/README.md](../../Code/Roleplay/Modules/Stores/README.md#server-owner-file-darkrpstoresmapjson)). Add the site to your map's existing file; the example is one site, not a whole file.

- `Kind` is one of `general`, `gun`, `hardware`, `armour` or `car`. It picks the business type (`store.<kind>`), the clerk and the default categories.
- `Products` replaces the kind's categories with an exact list of product ids, at most `DrnStoreRules.MaxRows`. Only approved shop products are sold. A product a compiled addon registers (for example `bindery.bookmark` from [BinderyBusiness.Server.cs](../../Examples/Addons/Compiled/BinderyBusiness.Server.cs)) sells once the host has approved its price.
- Staff can also place a site in game with `rp_store_add <kind> <area.name> ["Title"]` and reload with `rp_store_reload`.

A store is run by a real NPC clerk when no staff are on duty. There are no hidden vendor markers. A compiled addon can add a site at runtime instead:

```csharp
if ( Rp.Stores.TryRegisterSite( "quayside", "quayside.kiosk", DrnStoreKind.General, "Quayside Kiosk",
	new Vector3( -1480, 1260, 32 ), 180, new[] { "drn.water", "drn.coffee" }, out var site, out var error ) )
	keep = site; // dispose it to remove the site
else
	Log.Warning( error );
```

- The site is validated exactly like a store-file site, never saved, and spawns on the next store tick while stores are on for the map.
- A store-file site with the same ID wins, and the map's site cap counts the file's sites first.
- Staff can't save shelves on an addon site.
- Call `Rp.Stores.UnregisterAddon("quayside")` when your addon unloads to remove all of its sites at once.

### Its own settings

The valet pack ships [quayside.example.drnsettings](quayside.example.drnsettings): one Bool, `valet_open`, default true. `ValetDesk.TryPark` reads it with `Rp.Settings.TryGetAddonBool("quayside", "valet_open", out var open)` and refuses with "Valet parking is closed." when a server owner sets `"Addons": { "quayside": { "valet_open": false } }` in `darkrp/settings.json`. A missing file, unknown key or wrong type gives the default. Layering and limits: [SettingsApi.md](../Configuration/SettingsApi.md#addon-settings).

## Banking: balances and paying through the journal

Players have carried cash and a bank balance. Every move goes through the journal, so an addon never edits a balance. It asks Business to charge, and Business journals it:

| Need | Call |
|---|---|
| A player's carried cash and bank | `Rp.Banking.TryGetBalances(actor, out cash, out bank)` (false, both 0, until the player's profile is ready; with separate balances off, cash is 0 and bank is the single balance) |
| A business account's balance | `Businesses.Balance(id)` (null while the ledger is unavailable) |
| The city treasury | `Businesses.Treasury` |
| Charge a player for a business's service | `Businesses.ChargeService(id, serviceId, performer, customer, receipt)` (cash first, then bank) |
| A city charge (fine, ticket) to the treasury | `Businesses.PayFine(payer, amount, issuer, receipt)` (from the bank) |

`CityAccounts.Server.cs` reads a player's balances, a business and the treasury, and charges a parking ticket with `PayFine`. `Unavailable` means retry later with the same receipt; any other refusal is final.

`Rp.Banking` is read-only. There is no raw debit for addons: charge only through the calls above. Never cache balances; read them when you need them.

## Government: permits and laws

`Rp.Government` (host only, read-only):

- `HasPermit(connection, permitId)`: the built-in permits are `gun`, `business`, `event` and `construction`. Server owners can change them in `darkrp/government.json`.
- `Emergency(scene)`: `None`, `Lockdown`, `Curfew` or `Disaster`.
- `CustodySecondsLeft(scene, account)`.
- `IsPoliceOnDuty(connection)`.

`Rp.Laws.GetAll(scene)` and `Rp.Laws.TryGet(scene, id, out law)` list the laws in force. `PermitCheck.MayTrade` refuses a market stall without the `business` permit or during an emergency; `PermitCheck.LawsInForce` lists the laws. Granting permits, declaring emergencies, fines and arrests stay with the host's checked requests: see [Laws.md](../Laws.md#city-government).

## Medical and Services hooks

Hospitals, EMS, mechanics, taxis and couriers are businesses (types `medical.hospital`, `medical.ems`, `service.mechanic`, `service.taxi`, `service.courier`). Medical and Services charge their own fees. An addon can read them and hook a few points:

| Hook | What it does |
|---|---|
| `Businesses.OfType(type)` | Every business of a type, in id order. |
| `Businesses.Fee(id, serviceId)`, `Businesses.Services(id)` | Current fees: Hospital `heal`, `treat`, `revive`; EMS `callout`, `revive`; Mechanic `repair`, `refuel`; Taxi `fare`; Courier `delivery`. |
| `Businesses.Staffing(id)`, `OnDutyCount(id)` | Who serves it now: `Staff`, `Npc`, `Grace` or `Closed`. |
| `Businesses.StaffingChanged`, `Businesses.DutyChanged` | Events when who serves a business changes, or a member goes on or off duty. Unsubscribe when your addon shuts down. |
| `Businesses.SetDutyCheck(type, check)` | Lets members of one business type go on duty away from the site when your check says yes. One check per type; dispose the handle to remove it. Medical and Services use it for EMS and taxis, so set it only for your own types. |

`HospitalFees.Lines()` lists each hospital's treatment fee and who serves it. `ValetHooks` lets a valet holding the `event` permit go on duty away from the stand, and logs when no valet is left.

Revive, treatment, EMS calls and service jobs are run by Medical and Services through their own checked requests. An addon does not start them.

## Rules for compiled addons

- `DarkRPNext.Businesses` is Business's module API. It is `internal`, so it is reachable from compiled addons (which build into the server) but not from data packs. It may change with Business; the examples are kept in step.
- Check the actor yourself before you charge (`IsOnDuty`, `Can`), and pass a receipt per job.
- Never cache balances. Read them when you need them.
- Register hooks once per dedicated scene (`ISceneStartup.OnHostInitialize`), and dispose them in `Dispose`.

