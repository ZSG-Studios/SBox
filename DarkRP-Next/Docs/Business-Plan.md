# Businesses, stores, employees and a city budget: every job and place is real

## Context
The user wants the city's economy and places to be real and player-driven:
- **Stores, with an NPC when no player runs them:**
  - Stores (gun, car, general/food, hardware, armour) are staffed by a real NPC when no player runs them.
  - The NPC sells at base + 25% when the store is unowned. In an owned store, it sells at the owner's markup of 0–75%, and the owner earns that markup.
  - When the owner (or staff) is on duty, the NPC leaves. The owner buys stock wholesale, sets prices and customises the building.
  - There can be many stores of each type, and players can found custom businesses.
- **A business manager for all jobs:**
  - Each business has an owner, employees with roles, a set cut of sales plus an optional wage, and its own account.
  - Medical splits into Hospital (CEO, doctors, nurses) and EMS (chief, paramedics).
  - Services and Government are businesses too.
  - The elected government decides which public services the city funds, and how much.
- **No floating or hidden points of interest:** every job, store and point of interest is a real NPC, player or object. All floating world markers are removed.

**What exists today:**
- **Vendors:** invisible map markers (`Extensions/VendorMarker.cs` → `VendorBinding` / `VendorCatalog` / `ProductCatalog`), sold through `Modules/Commerce` (`NearbyVendor`, `PurchaseQuotes`, `VendorPage`).
- **Property titles and doors:** `Modules/Property` (`PropertyTitleLookup`, `PropertyAcquisition`) and `Modules/Downtown`.
- **Jobs:** `Modules/Jobs`, configured in `Configuration/BuiltinJobPolicy`.
- **Voting and laws:** `Modules/Voting`, `Modules/Law`, `Api/Laws`. Clinics: `Api/Clinics.Server.cs`.
- **Money:**
  - Salary: `Modules/Economy/Server/Salary`.
  - Cash and bank: Banking, being built now.
- **NPCs:** Sandbox ships an NPC framework in `Code/Npcs` (`BaseNpc`, schedules, `CitizenNpcAnimator`, `NpcOutfits`). We use it from our side without editing Sandbox.

## 1. Business manager (core of everything)
**A business** is a record. A new module `Modules/Business/{Server,Shared,Client}` owns it.
- **Fields:**
  - id, name, type (from a business-type template), owner account;
  - premises: one or more property titles, or a city site;
  - **business account:** its own balance, journaled like profiles, with payment-grade recovery;
  - **roles:** for example Owner/CEO, Manager, Clerk, Doctor, Paramedic. Each role has a set of permissions, a **sales cut %**, an optional **hourly wage**, and a seat limit;
  - **employees:** account → role;
  - settings: markup, opening state, fees;
  - activity log.
- **Business types** are config templates (`Configuration/BusinessPolicy*`). Each template sets:
  - the group: Store, Medical, Service or Government;
  - which job each role maps to;
  - allowed products or services;
  - whether there's an NPC fallback and its outfit;
  - default roles, cuts and wages;
  - whether the city can fund it.
- **Becoming an owner:**
  - **Buying a building** that is a business site makes you its owner.
  - **Founding a custom business:** pay a registration fee to register a business of an allowed type in a building you own. Capped per player.
  - Government bodies are owned by the city; their head comes from the election (section 4).
- **Employees:**
  - The owner hires players into roles: an invite the player accepts, and a fire action. A role is that player's job while they're on duty.
  - Going on duty requires being at the premises or, for EMS, with a service vehicle.
  - Hired Managers can run the business while the owner is away: stock, prices, hiring up to Clerk.
- **Pay:**
  - **Cut of sales:** on every sale or service an employee performs, their role's cut % goes to their bank. The rest goes to the business account.
  - **Optional wage:** paid each salary tick from the business account while on duty, skipped if the account can't afford it. The owner sees a warning.
  - The owner withdraws profit from the business account to their bank.
  - Every movement is server-validated and journaled through Banking.
- **One business manager screen** (M menu → "Business"), for owners, managers and employees by permission:
  - overview (account, today's sales, on-duty staff);
  - staff (hire, fire, roles, cuts and wages);
  - stock and prices (stores);
  - services and fees (medical, services);
  - settings (markup 0–75%, open or closed);
  - log.

## 2. Stores (business group: Store)
- **Types:** gun dealer, car dealer, general/food, hardware, armour. Several of each on the map; custom ones can be founded.
- **Store site:** a building (title) plus the counter spot and facing, the customer Use point, and an optional display area (the car lot).
- **States:**
  - **City:** unowned. The NPC sells at the city markup of 25%, and the money goes to the city treasury.
  - **Owner away:** owned, but nobody on duty. The NPC sells from the catalogue at the owner's markup (0–75%). The markup goes to the business account; the base is a wholesale sink. The owner's stock is untouched.
  - **Staffed:** the owner or an employee is on duty, so the NPC leaves (walks out the back, or despawns if blocked).
  - **Grace:** after the last staff member goes off duty or disconnects, a grace period (60 s, configurable) passes and the NPC returns.
- **Player-run:**
  - Stock is bought wholesale (base price) into store stock, journaled. Prices run from base up to a configurable maximum.
  - Customers buy at the counter (from staff), from `DrnStoreShelf` displays, or by a trade with a staff player.
  - The employee's cut goes to them; the rest goes to the business account.
  - The interior is built with normal props and shelves. Shelf prices show in the look-at prompt, never as floating labels.
- **Car dealer:**
  - Sells `Modules/Vehicles` listings, delivered to the buyer's garage or the lot bay.
  - When player-run, stock vehicles stand locked on the lot.
- **Gun dealer:** a licence check hook for Law, off by default.

## 3. Medical, Services and Government (business groups)
- **Hospital (Medical):**
  - Roles: CEO (owner), Doctor, Nurse, Receptionist.
  - Services: heal, revive or treat, with fees set by the CEO.
  - With no staff on duty, an NPC doctor treats patients for the configured fee (reuse `Api/Clinics.Server.cs`).
  - Staff get their cut of every treatment fee they perform.
- **EMS (Medical):**
  - Roles: Chief (owner), Paramedic.
  - Players call EMS from the phone or menu; the paramedic's call fee is split by cut.
  - With no paramedics on duty, an NPC ambulance crew handles revives at a slower response time (configurable). There are no floating call markers: the paramedic gets directions on their menu map.
- **Services:**
  - Mechanic/garage: repairs, using Vehicles.
  - Taxi company: fares, with a cut per ride.
  - Courier/delivery company: the existing courier runs become its jobs. The dispatcher NPC is at the depot, and recipients are NPCs at their doors.
  - Each service has the same owner, employee and cut model, with an NPC fallback where it makes sense (dispatcher, mechanic).
- **Government:**
  - Police Department: Chief, Officers. City Hall: the Mayor's staff.
  - Owned by the city. The Mayor and department heads come from elections or appointment (Voting).
  - Funded only from the city budget, plus fines where Law applies.

## 4. City treasury and the elected budget
- **The city treasury is a business-style account.**
  - **Income:** NPC store sales in unowned stores, sales tax (configurable %, default 0), business registration fees, fines.
  - **Spending:** public salaries, plus funding grants to businesses.
- **The elected Mayor sets the budget** from a "City budget" page (Voting / UI City):
  - per business group or business, a funding amount per salary tick: Hospital, EMS, Police, and optionally any service;
  - the public salary levels;
  - the tax rate within config bounds.
  - Funding is paid into each business account, and the business pays its staff wages and cuts from it. An unfunded Hospital lives on patient fees alone.
  - Changes take effect at the next tick and are logged publicly.
- **With no Mayor elected:** the config default budget applies.
- **Server owners** set the bounds and defaults (`BusinessPolicy`, `CityBudgetPolicy`).

## 5. NPCs and points of interest: no floating markers
- **`DrnBusinessNpc : BaseNpc`** is the NPC used for every fallback: clerk, doctor, paramedic crew, dispatcher, mechanic, greeter, teller.
  - It belongs to a business and a role, with an outfit per role.
  - It isn't hostile, and is invulnerable by default (configurable). It stands at its post, faces and greets customers, and opens the right screen on Use (host checks range and line of sight).
  - It can't be pushed by props (Physics Safety). Its name shows only when you look at it up close, like a player's.
- **Remove every floating or hidden world marker:**
  - the "City guide · 12 m" arrow (`Api/CityGuide.cs`, `Client/CityOverlay`) becomes a greeter NPC at spawn;
  - the courier indicator (`Modules/Jobs/Client/CourierIndicator`) becomes the dispatcher and recipient NPCs, plus the menu map;
  - hidden `VendorMarker`s become business NPCs or staffed stores;
  - `JobSpawnMarker`, `DowntownOverlay` and `DowntownServices` are audited one by one: each becomes an NPC, a physical sign or object, or is removed;
  - the bank becomes a teller NPC plus physical ATMs.
- **Finding places:** the M menu's "City" page (UI City) is the directory and map. It lists every business with its type, whether staff or an NPC is on duty, the owner, and its position. The Jobs page lists open employee positions to apply for.

## Modules, naming, config (existing conventions)
- **New modules:**
  - `Modules/Business`: records, accounts, roles, employees, payroll, cuts, the treasury and the budget.
  - `Modules/Stores`: sites, stock, sales, shelves, the car lot.
  - Medical, EMS and service actions live in each type's module (for example `Modules/Medical`) and call Business for payouts.
  - Each uses `{Server,Shared,Client}`, puts execution in `*.Server.cs`, and keeps the `GameManager.*` RPC and reply pattern.
- **Components:** `DrnBusinessNpc`, `DrnStoreSite`, `DrnStoreCounter`, `DrnStoreShelf`.
- **Commands and keys:** `rp_business_*` and `rp_store_*` commands (staff and owner, server-validated); `drn.business.*` and `drn.stores.*` keys.
- **Config:** `BusinessPolicy*` (types, roles, default cuts and wages, NPC fallback, sites per map, markups 25 / 0–75, grace, registration fee, caps) and `CityBudgetPolicy*` (tax bounds, default budget, public salaries).
- **Jobs:** they become business roles. `BuiltinJobPolicy` maps each role to a job id. Citizen and other plain jobs stay as they are.
- **Reuse:**
  - `ProductCatalog` / `ApprovedProducts` (base prices); `VendorCatalog` becomes the NPC store catalogue;
  - `PurchaseQuotes`; the Banking journal and payments;
  - `PropertyTitleLookup` (premises and owner); the CurrentJob API (on duty);
  - `GameManager.Salary*` (tick for wages and funding);
  - `Modules/Voting` (Mayor); `Api/Clinics`; `VehicleListings`;
  - Sandbox's `BaseNpc` and `NpcOutfits`.
- **Docs:** `Docs/Architecture.md` rows for every public API.

## Who builds what
| Role | Work |
|---|---|
| **Business** (new session) | `Modules/Business` + `BusinessPolicy`/`CityBudgetPolicy`: records, accounts, roles, hire/fire, cuts, wages, payroll tick, treasury, budget application, dev-session answers |
| **Stores** (new session) | `Modules/Stores`: sites, NPC handover, stock, prices, shelves, car lot, default rpdowntown3t sites |
| Server | Jobs → business roles; Medical/EMS/service actions and their NPC fallbacks; courier dispatcher/recipient NPCs; `VendorMarker` migration; `DrnBusinessNpc` base on Sandbox `BaseNpc` |
| Banking | Business accounts and journaled movements; treasury account; teller NPC |
| Voting owner (Addons) | Mayor's budget powers and appointments |
| UI Commerce | Store screen (customer and staff views); business manager screen (overview, staff, stock, services, settings, log) |
| UI City | City directory/map page; City budget page for the Mayor |
| HUD | Look-at prompts for NPCs, shelves and counters; on-duty indicator; remove floating markers it owns |
| Addons / Client UI / Server (owners of CityGuide, CityOverlay, CourierIndicator, DowntownOverlay) | Remove each floating marker once its NPC replacement lands |
| Assets | Counters, shelves, signage, NPC outfits per role, ambulance/car-lot props |
| Physics Safety / Protection | NPCs and shelves can't be pushed or killed; ownership and sharing of store interiors |
| Settings | Policy docs and keys |
| QA | Suites and checklist rows (below) |

## Order of work
1. **Business core:** records, accounts, roles and employees, cuts and wages, payroll, treasury, the default budget; the business manager screen (read-only first).
2. **City stores with NPCs**, and owned stores with the owner-away markup going to the business account.
3. **Staffed stores:** stock, prices, shelves, cuts per sale, hired managers, custom businesses.
4. **Hospital and EMS** with NPC fallbacks; the Mayor's elected budget and funding; Police and City Hall as city-funded businesses.
5. **Services:** mechanic, taxi, courier company; the car dealer lot.
6. **Points of interest:** remove all floating markers; greeter, dispatcher, recipients, teller; the City directory.

## Verification
- **Offline suites (QA):**
  - business account journal recovery; exactly-once sales and payouts under racing buyers;
  - cut and wage maths, including an unaffordable wage being skipped;
  - hire, fire and permission refusals; markup bounds 0–75; NPC handover states and the grace period;
  - budget application, tax bounds and the no-Mayor default; custom business caps;
  - a contract test that no floating world-marker types are mounted.
- **Editor dev session:** a dev business with toggles for "owner", "employee on duty", "Mayor" and "funded". Each screen is checked against the full `Docs/QA/UI-Matrix.md` standard.
- **Live (two players, `LocalRun-Checklist.md`):**
  - buy from the NPC gun dealer at +25%;
  - buy the building, hire the second player as Clerk, go on duty → the NPC leaves; the Clerk sells and gets the cut, the rest goes to the business account;
  - go off duty → the NPC returns after 60 s at the owner's markup;
  - the Mayor funds the Hospital → doctor wages are paid each tick.
  - Rows needing two players stay "not seen" until such a run exists.
