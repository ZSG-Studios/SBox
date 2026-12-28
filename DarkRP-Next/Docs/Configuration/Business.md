# Businesses: `darkrp/business.json`

Business role. Code in [Modules/Business](../../Code/Roleplay/Modules/Business); the keys are read by
[BusinessPolicy.Server.cs](../../Code/Roleplay/Configuration/BusinessPolicy.Server.cs). The city budget has its own file: [CityBudget.md](CityBudget.md).

Every store and job site is a business with an owner, staff in roles, its own account and one manager screen
(see [Business-Plan.md](../Business-Plan.md)). This file sets the business types, their default roles, the
city-run businesses, markups and limits.

## Loading

- The file lives in the server's data folder as `darkrp/business.json`. With no file, the built-in defaults below apply.
- Every key is optional. A key you leave out keeps its default.
- Unknown keys, duplicate keys and out-of-range values reject the whole file. The server keeps the settings it had and logs why.
- `rp_business_reload` (server console, admin) reloads this file and `darkrp/city-budget.json` together.
- Deleting the file after a custom one was loaded is refused. To go back to the defaults, save `{}`.

## Top-level keys

| Key | Default | Range | Meaning |
|---|---|---|---|
| `Enabled` | `true` | true/false | Turns businesses on or off. |
| `CityMarkupPercent` | `25` | 0–200 | An NPC in an unowned store sells at base price + this percent. The markup goes to the city treasury. |
| `OwnerMarkupMin` | `0` | 0–200 | Lowest markup an owner may set. |
| `OwnerMarkupMax` | `75` | 0–200 | Highest markup an owner may set. |
| `OwnerMarkupDefault` | `25` | 0–200 | Markup a newly owned store starts with. Must be between Min and Max. |
| `GraceSeconds` | `60` | 0–3600 | Seconds after the last staff member goes off duty before the NPC comes back. |
| `RegistrationFee` | `5000` | 0–10,000,000 | Price of founding a custom business. |
| `MaxFoundedPerPlayer` | `1` | 0–16 | Custom businesses one player may found. 0 turns founding off. |
| `MaxMembershipsPerPlayer` | `2` | 1–16 | Businesses one player may belong to at once. Owning one counts. |
| `InviteSeconds` | `120` | 10–3600 | How long a job invite stays open. |
| `DutyRadius` | `1200` | 64–20000 | How far from the business site, in world units, a player may go on duty. |
| `PayIntervalSeconds` | `0` | 0–86400 | Seconds between pay ticks for wages and city funding. 0 uses the salary interval, or 300 when there is none. |
| `RequestIntervalMs` | `250` | 0–5000 | Least time between two business actions, or two reads of the same kind, from one player, in milliseconds. |
| `Types` | built-in list | list | Business types (see below). A type with the same `Id` as a built-in one replaces it. A new `Id` adds a type. |
| `Seeds` | built-in list | list | Businesses the server always has (see below). Merged with the defaults by `Id` in the same way. |

## Business types (`Types`)

| Key | Required | Meaning |
|---|---|---|
| `Id` | yes | `pack.name`, lowercase letters, digits or `_`, for example `store.gun`. |
| `Name` | yes | Display name, up to 32 characters. |
| `Group` | yes | `Store`, `Medical`, `Service` or `Government`. |
| `Foundable` | no (`false`) | Players may found one. Government types can't be foundable. |
| `NpcFallback` | no (`false`) | An NPC runs it when no staff are on duty. |
| `NpcOutfit` | no (`""`) | The NPC's outfit, up to 32 characters. |
| `CityFundable` | no (`false`) | The city budget may fund it. |
| `Roles` | yes | 1 to 8 roles with unique ids and exactly one rank 0 role (the owner). |
| `Offers` | no | Lowercase words for what it sells or does, for example `weapons` or `repair`. |
| `Services` | no | Up to 8 paid services (below). A business of this type charges each one at the fee its owner sets, within the bounds. |
| `OpenRole` | no | A role id (not Rank 0) that any player may join without an invite while the city owns the business, within its seats. Built in: Hospital `nurse`, EMS `paramedic`, Mechanic `mechanic`, Taxi `driver`, Courier `courier`. |

Each role:

| Key | Required | Range | Meaning |
|---|---|---|---|
| `Id` | yes | lowercase letters, digits, `_` (≤ 24) | For example `clerk`. |
| `Name` | yes | ≤ 32 characters | For example `Clerk`. |
| `Rank` | yes | 0–7 | 0 is the owner (CEO, Chief, Owner). A lower number outranks a higher one. |
| `Permissions` | no | list | Any of `Sell`, `Serve`, `Stock`, `Prices`, `Hire`, `Fire`, `Roles`, `Settings`, `Withdraw`, `ViewAccount`, `Build` (place and edit colleagues' props inside the business site; built-in managers have it). Rank 0 always gets them all. Nobody withdraws from a city-owned account, whatever the role. |
| `CutPercent` | no (`0`) | 0–100 | Share of each sale or service this role earns. |
| `Wage` | no (`0`) | 0–100,000 | Paid from the business account every pay tick while on duty. |
| `Seats` | no (`1`) | 1–64 | How many players can hold the role. Rank 0 always has 1. |
| `JobId` | no | job id | The job a member switches to on duty, for example `drn.courier`. Built in: Courier `drn.courier`, Police Chief and Officer `drn.police`. A role stored without a job takes the one its type names later; a job already set is kept. |

Each service:

| Key | Required | Range | Meaning |
|---|---|---|---|
| `Id` | yes | lowercase letters, digits, `_` (≤ 24) | For example `treat`. |
| `Name` | yes | ≤ 32 characters | For example `Treatment`. |
| `Fee` | yes | `MinFee`–`MaxFee` | The fee until the owner changes it. |
| `MinFee`, `MaxFee` | no (`0`, `100000`) | 0–100,000 | The range a role with `Prices` may set. A stored fee outside new bounds is clamped to them. |

Built-in services: Hospital `heal` 50 (10–250), `treat` 100 (25–500) and `revive` 250 (50–1000); EMS `callout` 150 (25–750) and `revive`
250 (50–1000); Mechanic `repair` 200 (50–1000) and `refuel` 40 for a full tank (10–300); Taxi `fare` 50 (10–300); Courier `delivery` 75 (10–400).

Built-in types: `store.gun`, `store.car`, `store.general`, `store.hardware` and `store.armour` (Owner, Manager 15 %, Clerk 10 %);
`medical.hospital` (CEO, Doctor, Nurse, Receptionist); `medical.ems` (Chief, Paramedic); `gov.police` (Chief of Police, Officer);
`gov.cityhall` (Mayor, Mayor's staff); `service.mechanic`, `service.taxi` and `service.courier`.

## City-run businesses (`Seeds`)

| Key | Required | Meaning |
|---|---|---|
| `Id` | yes | `pack.name`, for example `drn.hospital`. |
| `Name` | yes | Display name, up to 32 characters. |
| `Type` | yes | A type `Id`, built-in or from `Types`. |
| `Premises` | no (`""`) | A property group such as `downtown.clinic`, or empty. |

Built-in: `drn.hospital`, `drn.ems`, `drn.police`, `drn.cityhall`, `drn.mechanic`, `drn.taxi`, `drn.courier`.

## Example

[business.example.json](business.example.json) raises the city markup, lets players found two businesses, gives
gun-store clerks a bigger cut and adds a pizza place:

```json
{
  "CityMarkupPercent": 30,
  "MaxFoundedPerPlayer": 2,
  "Types": [
    {
      "Id": "store.gun", "Name": "Gun dealer", "Group": "Store", "Foundable": true, "NpcFallback": true, "NpcOutfit": "clerk",
      "Roles": [
        { "Id": "owner", "Name": "Owner", "Rank": 0 },
        { "Id": "clerk", "Name": "Clerk", "Rank": 1, "Permissions": [ "Sell" ], "CutPercent": 15, "Seats": 4 }
      ],
      "Offers": [ "weapons" ]
    }
  ],
  "Seeds": [ { "Id": "drn.pizza", "Name": "Corner Pizza", "Type": "store.general" } ]
}
```

To check a change, run `rp_business_reload` and read the server log. A rejected file names the bad key.
