# Buildings, rooms and rent (plan, 2026-12-23)

Lead: Doors. Code is held as patches in `.data_drn/tmp/doors/`; nothing here is applied yet.

## What the user asked

Every door belongs to one building or is city/public. A player buys and sells the whole building, never a door. The owner makes rooms from its
doors, invites a tenant, sets rent and interval, gives per-player door rights, and can end a lease. Rent moves bank to bank on the host, with a grace
time and eviction, and survives restarts. Existing ownership loses neither money nor property. Keys, the door card and the Property page show
building, room, tenant and rent due.

## Today (read from the code)

- Nothing buys a single door. The host sells a *property group* (`PropertyKey(map, group)`).
- A group is a unit, not a building ("Parkside Block, Unit 1", "Flat 2A"), and many have one door. That is what reads as buying doors.
- Titles are a hash-chained journal (`drn_property/titles`). It is never rewritten or deleted; startup repair refunds any debit with no matching
  acquisition.
- There is no offline bank-to-bank payment and no rent timer. Selling means releasing for a percentage refund.

## Buildings

- A building is one physical building: 49 in Downtown's table (`downtown-buildings.md` in the shared notes), 111 of today's units.
- One-unit buildings keep their group id, so their titles need nothing.
- Multi-unit buildings get one new group holding all their doors. Price: the sum of the unit prices (server owners can override it in the price file).
- City (Government, Bank, Jobs Office) is never for sale. `door018`, `door029`, `pair032` and the two hatches stay public.
- An offline test lists every door and fails on one that is in no building and not listed as city or public, or is in two.

## Migration

For each title on a retired unit group, once, at host start: release it and credit the **full** price paid to the owner's bank, online or not, keyed
by the release so a restart cannot pay twice. A title with no recorded price is credited the unit's list price. Sharing on those units is lost and is
logged. Business premises, job-door settings and price files that name a retired group are moved to the building id.

## Rooms and rent

Rules: `Modules/Property/Shared/DrnTenancy.cs` (drafted, host only, no engine types). Suite: `ServerTests/Tenancy`.

- A room is a named set of the building's doors; a door is in at most one room. Old units are offered as ready-made rooms.
- Owner offers (rent $0–100,000, every 1 minute to 7 days); the player accepts those exact terms and pays the first period then. Nobody is charged
  without accepting.
- Rent is paid ahead. Refused charge: overdue, then eviction after 24 h of grace counted only while the server is up and the bank answering.
  Downtime is never billed.
- Tenant can leave at once. Owner gives notice: the room stays theirs until the paid time ends. No refunds needed.
- A building with tenants cannot be released until those leases end.
- Rights per player: open, lock/unlock, invite. Nobody gives more than they hold. A rented room is the tenant's: the owner cannot open or lock it.

## Host work

| Part | Change |
|---|---|
| Payment | `Profiles` method that pays bank to bank with either side offline, on `PostBusiness` with a new `Rent` kind; receipt derived from the rent key; a refused key stays payable. |
| Save | `drn_property/tenancy.json`, replaced atomically; bump `DataFormatGuard.CurrentFormat`. |
| Clock | A wall-clock tick beside business pay. |
| Access | Room rights checked in the one place both door paths use (`DrnPropertyDoors.TryGetDoorRights`, and native `PropertyDoorInteraction`, which today ignores parties). |
| Requests | New `*.Requests.Server.cs`: list my buildings and rooms, create/delete room, offer, accept, end, grant. Every one checks the actor. |

## Decisions (safe defaults, change if wanted)

Sum-of-units price; full refund on migration; 24 h grace; owner locked out of rented rooms; shop fronts inside larger footprints stay separate
buildings; the six public doors stay public.
