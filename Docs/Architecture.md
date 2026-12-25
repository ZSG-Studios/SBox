# Architecture and C# API

Start with [operator settings](Configuration/README.md) for local policy and [addon jobs](Addons/JobAdmission.md) for admission examples. Workshop content supplies definitions. Server calls below require compiled host code. Import `DarkRPNext.Api`. Examples use an active scene, a verified connection named actor and values supplied by the calling service.

## Dependency direction

Under Code/Roleplay, Core composes services and owns cross-feature orchestration. Modules consume narrow contracts. GameManager partials translate lifecycle and network calls, deriving the actor on the host. Account reads use IProfileReader and mutations use IProfileSession from [ProfileContracts](../Code/Roleplay/Core/Server/Accounts/ProfileContracts.Server.cs). Profiles and journals share one transaction path. Keep historical validation independent of current content rules.

Place feature UI next to its module. Keep only common presentation in Client. Match shared RPC signatures on both sides. For example, the duplicator retains a client PasteReady stub while the server partial owns paste execution and reference cleanup. An RPC guard alone cannot remove a method from a client assembly.

## Existing profile admission

[Profiles.TryOpenExisting](../Code/Roleplay/Modules/Characters/Server/Profiles.Admission.Server.cs) is an internal server method for one serialized operation on 1–64 existing profiles. It validates the batch before exposing any player. A revoked claim cancels the batch. Storage errors propagate after cleanup. Ordinary admission still uses Open.

The host does not queue connections through this method. Review the [admission and timing requirements](Persistence/JournalReplay.md#proposed-reconnect-barrier-for-existing-profiles) before changing host lifecycle code. A reduced read count alone cannot establish acceptable frame time.

## Survival: food, water and stamina

Survival role, 2026-12-18. Module [Needs](../Code/Roleplay/Modules/Needs). Core systems, on by default, server-authoritative and configurable in `darkrp/needs.json` ([policy](Configuration/NeedsPolicy.md)). It extends the earlier hunger code: fullness is Food, `SecondsPerPoint` keeps its meaning, every existing `needs.json` key still parses, and a file with `"Enabled": false` still turns everything off.

### State per player

| Need | Range | Drains | Restored by |
| --- | --- | --- | --- |
| Food | 0–100 whole points (the old fullness) | 1 point per `SecondsPerPoint` (120) of active play, up to 1.5 times faster as stamina runs out (`ExertionFoodPercent`) | Food items |
| Water | 0–100 whole points | 1 point per `WaterSecondsPerPoint` (90) of active play, up to 2 times faster as stamina runs out (`ExertionWaterPercent`) | Drink items |
| Stamina | 0–100 | `SprintDrainPerSecond` (6) while sprinting, `JumpCost` (5) per jump | `StaminaRegenPerSecond` (15) after `StaminaRegenDelay` (1 s) without sprinting; some drinks |

Only active play drains Food and Water: a live pawn with a ready profile. Dead, loading and disconnected players pause.

### Effects

- **Low** (Food or Water at or below `LowLevel`, 25): stamina regenerates at `LowStaminaRegenPercent` (50%) and the player moves at `LowMoveSpeedPercent` (85%).
- **Empty** (Food or Water at 0): the player moves at `EmptyMoveSpeedPercent` (70%) and loses `StarveDamage` (1) health every `StarveIntervalSeconds` (5), never below `StarveMinHealth` (0 = can die). Both at 0 count once.
- **Exhausted** (Stamina reached 0): no sprint and no jump until Stamina is back to `StaminaRecoverAt` (25). A jump also needs at least `JumpCost`.

### Restoring

A consumable is an approved shop product with food, water and stamina values. Built-in products: `drn.apple` (Food 15, Water 5), `drn.bread` (Food 25), `drn.sandwich` (Food 40), `drn.burger` (Food 60), `drn.water` (Water 40), `drn.soda` (Water 25, Stamina 15), `drn.coffee` (Water 15, Stamina 40). Operators change or add values per product ID in `darkrp/consumables.json`, any addon product included. An entry in the older `darkrp/food-approvals.json` still counts as its Food value. Eating takes one held unit through the same profile debit as discard (`Profiles.TryDebitItem`), then restores the values, capped at 100. A unit that would restore nothing is refused, so nothing is wasted.

### Death, respawn, job change and reconnect

- Death pauses drain. On respawn, Food and Water are raised to at least `RespawnLevel` (50) and Stamina is full.
- A job change changes nothing.
- On disconnect the host keeps Food and Water in memory by account for `RememberMinutes` (30). Reconnecting within that time restores them; a player who left while dead comes back at least at `RespawnLevel`. A server restart starts everyone full. Nothing is written to profiles or journals.

### Server and network

The dedicated host samples every live player once a second, applies drain, regen and starvation, and sends the owning client its values through the owner-only `GameManager.ReceiveSurvival` push (rounded whole values plus flags), only when something visible changes, at most four times a second, and once after join and respawn. Other players never receive them.

Requests, all owner-only and checked on the host (`Rpc.Caller`, current session, ready profile, live pawn, item held, approved product, positive restore, one request per 0.25 s, repeated request ID ignored):

| Entry point | Side | Result |
| --- | --- | --- |
| `GameManager.RequestConsume( request, productId )` | Client request | Eat or drink one unit. Reply `GameManager.ConsumeReply` (`Action<Guid request, string productId, string status>`). Status: `Ate <name>` / `Drank <name>`, or a refusal: `Survival is off`, `Not available right now`, `Item not owned`, `Not food or drink`, `Already full`, `Too fast`, `Storage unavailable`. |
| `GameManager.ReportStamina( sprintMilliseconds, jumps )` | Client report | The owner's movement since the last report. A lower bound only: see "Stamina authority" below. |
| `GameManager.TryConsumeItem( owner, productId, out status )` | Server (host code) | The same validated path, for the hotbar `use` of an `i:` shortcut. |

### Stamina movement

[DrnStaminaMovement](../Code/Roleplay/Modules/Needs/Shared/DrnStaminaMovement.cs) is our own component. A client system adds it to the local player at run time; no Sandbox file or prefab changes. Before Sandbox's `PlayerController` reads input (`PlayerController.IEvents.PreInput`), it drops the jump input and lowers `RunSpeed` to `WalkSpeed` while exhausted, scales walk, run and crouch speed by `DrnSurvival.MoveSpeedPercent` while Food or Water is low or empty, and puts back the controller's own values afterwards. It predicts stamina locally with the shared [StaminaMeter](../Code/Roleplay/Modules/Needs/Shared/StaminaMeter.cs) for instant response, takes the host value whenever a push arrives and reports sprint time and jumps to the host. Movement is simulated on the owner, so a modified client can ignore the speed limit; the host's stamina value and the HUD stay correct.

### Stamina authority

The host's numbers decide. Every 0.25 s it observes each live pawn's networked position: horizontal speed above `WalkSpeed` + 40 counts as sprint time, and the start of a rise of more than 30 units in one sample counts as a jump (at most one per 0.6 s). Vehicles, seats, noclip, swimming, ladders and jumps of more than 2,000 units a second (teleports) are not counted. Owner reports are a lower bound: the host keeps running totals since spawn and charges up to the larger of observed and reported, so a late report never charges twice and an under-report never charges less than observed. Reports are dropped above 8 a second and clamped to wall-clock time since the previous report (sprint) and one jump per 0.3 s. A report above wall-clock time, or a sustained gap of more than 5 s sprint or 5 jumps below what the host saw, is logged on the host as `[drn.survival.stamina] <name> (<steamid>): <detail>`, at most once a minute per player. There is no Moderation log API yet; staff tools can pick up that tag. Observation is coarse (slopes, being pushed), so it only adds drain and never refuses movement.

### Client API for HUD and Inventory

[DrnSurvival](../Code/Roleplay/Modules/Needs/Shared/DrnSurvival.cs), client, read-only: `Available`, `Food`, `Water`, `Stamina` (0–100), `FoodTrend`/`WaterTrend`/`StaminaTrend` (-1, 0, +1), `FoodLow`, `WaterLow`, `Starving`, `Exhausted`, `MoveSpeedPercent` (100, or the low/empty slowdown) and `Slowed`, `Enabled( need )`, `Revision` (include in BuildHash) and `Changed` (event). `DrnConsumables.TryGet( productId, out values )` gives the built-in values for item tiles; the host's values decide. Survival's status effects (hungry, thirsty, starving, slowed, exhausted, recovering, each with severity and time left) are published only through the shared `DrnStatusEffects` list below, as Ids `survival.starving`, `survival.exhausted`, `survival.hungry`, `survival.thirsty`, `survival.slowed` and `survival.regenerating`.

### Status effects (shared, any module)

[DrnStatusEffects](../Code/Roleplay/Modules/Needs/Shared/DrnStatusEffects.cs), client only, is the one list the HUD draws as status chips. A `DrnStatusEffect` is `( Id, Severity, SecondsLeft, Icon, Title, Detail, Order )`: Id namespaced by module (`medical.bleeding`), `DrnStatusSeverity` Info/Warning/Danger, SecondsLeft or NaN, a Material icon name, a short English Title (40 characters at most) and Detail (120). A module adds effects either with `Register( source, provider )`, a function returning its current effects that is read on every call (Survival does this), or with `Set( effect, seconds )`, `Clear( id )` and `ClearAll( prefix )` for host-driven states with an optional countdown (at most 32). `Active` is sorted Danger, Warning, Info, then Order and Id; `Hash` goes in BuildHash; `Changed` fires on register, set and clear. Pushed effects are cleared on disconnect. A provider that throws is skipped and logged once as `[drn.status]`. The list is presentation only: the host decides every effect.

### Editor dev session

With `rp_dev_session 1`, the editor host runs the same meters with default settings against the test profile, answers `RequestConsume`, `ReportStamina` and the push, and the test foods restore values. Starvation never kills in the dev session. `rp_dev_needs food|water|stamina|all <0-100>`, `on|off <need>`, `freeze|thaw` and `reset` set it up for screen checks.

### Operator reload

`rp_needs_reload` (host or admin, dedicated host) reads `needs.json`, `food-approvals.json` and `consumables.json` and applies them to every player at once; an invalid file changes nothing.

## Rp entry points

See the [building contributor guide](BuildingLayout.md#command-entry-points) for command and preview ownership.

Every example below starts at Rp. A Try method returns bool and fills its out parameters. Check success before use. Keep successful registration and observer handles alive and dispose them on unload. Scene approvals never reserve capacity. Recheck permission and state at commit.

| Owner and source | Availability | Example call | Result |
| --- | --- | --- | --- |
| [Civilian name suggestions](../Code/Roleplay/Api/CharacterNames.cs) | Both | `CivilianNames.GetAll()` or `GetAll(additional)` | Ordered read-only suggestions. Use `TryRegister(sourceId, names, out registration)` for removable local contributions. Only the dedicated host accepts a session name. |
| [Civilian gestures](../Code/Roleplay/Api/CivilianGestures.cs) | Both | `CivilianGestures.GetAll()` | Supported gesture IDs and local phrase keys |
| [Courier actions](../Code/Roleplay/Api/CourierActions.cs) | Client | `CourierActions.TryGetDestination(out var destination)` | Private current route. Hide when false. RequestCancel and RequestStatus send requests only. The host refuses RequestStart and RequestDelivery: parcels come from a dispatcher. |
| [City guide](../Code/Roleplay/Api/CityGuide.cs) | Client | `CityGuide.OpenJobs()`, `OpenInventory()`, `OpenCourier()`, `TryOpenCity()` | Open a guide page when idle. `RequestBulletin(bool french)` requests a private announcement. The city greeter is Places & NPCs' `downtown.greeter` post (see Places.md); there is no world marker. |
| [Social actions](../Code/Roleplay/Api/SocialActions.cs) | Client | `SocialActions.RequestNearbyTip()` | Request a quote only. Identity and gesture helpers also defer to the host. |
| [Activity](../Code/Roleplay/Api/ActivityActions.cs) | Client | `ActivityActions.RequestCheck()` | Private check-in, rest, cancellation and remaining time requests. |
| [Property requests](../Code/Roleplay/Api/PropertyActions.cs) | Client | `PropertyActions.RequestInspection()`, `TryPreviewAccess(steamId64, right, change)` | Request a door inspection or a private change preview. The host requires separate confirmation. |
| [Jobs](../Code/Roleplay/Api/Jobs.cs) | Both | `Rp.Jobs.GetAll()` | IEnumerable<JobInfo> in menu order, built-ins only |
| Jobs | Both | `Rp.Jobs.GetCanonicalId(JobId.Courier)` | string drn.courier, null for unknown enum |
| [Built-in availability](../Code/Roleplay/Extensions/BuiltinAvailability.Server.cs) | Server | `Rp.Jobs.IsBuiltInAvailable(scene, JobId.Courier)` | bool for current module and operator policy. The shared menu stays stable and actor eligibility is checked separately |
| [Optional job occupancy](../Code/Roleplay/Api/CurrentJob.Server.cs) | Server | `Rp.Jobs.TryGetOccupancy(scene, jobId, out var occupied, out var maxOccupants)` | Read the current counts for an approved optional job on the dedicated host thread. Failure clears both outputs. Lowering the cap can leave more occupants than seats. A successful read reserves no seat. |
| [Jobs session](../Code/Roleplay/Api/CurrentJob.Server.cs) | Server | `Rp.Jobs.TryGetCurrent(actor, out var id)` | bool and canonical string including optional roles |
| [Addon jobs](../Code/Roleplay/Extensions/CompiledJobs.Server.cs) | Server | `Rp.Server.TryRegisterJob(job, out var handle, out var error)` | bool, IDisposable and error string |
| [Job admission](../Code/Roleplay/Extensions/JobAdmission.Server.cs) | Server | `Rp.Server.GetApprovedJobs(scene)` | IReadOnlyList<AddonJob> of approved optional jobs |
| Job admission | Server | `Rp.Server.TryGetApprovedJob(scene, id, out var job, out var limit)` | bool, AddonJob and int capacity |
| Job admission | Server | `Rp.Server.CanEnterJob(scene, actor, id, out var denial)` | Reads the current seat count and evaluates policy. Check the boolean even when denial is null. Does not reserve a seat or assign a job. |
| Job admission | Server | `Rp.Server.CanEnterJob(scene, actor, id, occupied, out var denial)` | bool and optional RuleDenial. A missing denial can still mean failure |
| Job admission | Server | `Rp.Server.TryRegisterJobRule(scene, "port.shift", 10, denies, out var handle)` | bool and IDisposable. A true predicate blocks admission |
| [Job changes](../Code/Roleplay/Extensions/JobChangeEvents.Server.cs) | Server | `Rp.Server.TryObserveJobChanges(scene, "port.roles", 10, observe, out var handle)` | bool and IDisposable for JobChanged |
| [Deliveries](../Code/Roleplay/Api/DeliveryEvents.Server.cs) | Server | `Rp.Server.TryObserveDeliveries(scene, "port.routes", 10, observe, out var handle)` | bool and IDisposable for DeliveryCompleted |
| [Commerce](../Code/Roleplay/Api/Products.Server.cs) | Server | `Rp.Server.TryRegisterProduct(product, out var handle, out var error)` | bool, IDisposable and error string |
| [Approved products](../Code/Roleplay/Extensions/ApprovedProducts.Server.cs) | Server | `Rp.Server.TryGetApprovedProducts(scene, out var products)` | bool and fresh ProductCatalog metadata. Empty can be valid. Clear cached listings on failure and check again before use. |
| [Pack validation](../Code/Roleplay/Extensions/PackOrder.Server.cs) | Dedicated server | `Rp.Server.TryGetPackOrder(utf8, out var order, out var error)` | bool with read-only prerequisite-first IDs and a diagnostic on failure. Validates [supplied manifests](Addons/PackDependencies.md) without checking mounts or activating content. |
| [Purchase admission](../Code/Roleplay/Extensions/PurchaseAdmission.Server.cs) | Server | `Rp.Server.TryRegisterPurchaseRule(scene, "port.stock", 10, denies, out var handle)` | bool and IDisposable for a PurchaseAdmission veto |
| [Purchases](../Code/Roleplay/Extensions/PurchaseEvents.Server.cs) | Server | `Rp.Server.TryObservePurchases(scene, "port.sales", 10, observe, out var handle)` | bool and IDisposable for ProductPurchased |
| [Salary payments](../Code/Roleplay/Extensions/SalaryEvents.Server.cs) | Server | `Rp.Server.TryObserveSalaryPayments(scene, "port.payroll", 10, observe, out var handle)` | bool and IDisposable for committed SalaryPaid credits. Keep account and receipt server-side. |
| [Communication](../Code/Roleplay/Extensions/NoticeAdmission.Server.cs) | Server | `Rp.Server.TryRegisterNoticeRule(scene, "port.board", 10, denies, out var handle)` | bool and IDisposable for a NoticeAdmission veto |
| [Law](../Code/Roleplay/Api/Laws.Server.cs) | Server | `Rp.Laws.GetAll(scene)`, `Rp.Laws.TryGet(scene, id, out var law)` | IReadOnlyList<LawInfo> or bool and LawInfo |
| [Banking](../Code/Roleplay/Api/Banking.Server.cs) | Server | `Rp.Banking.TryGetBalances(actor, out var cash, out var bank)` | bool; false with both 0 until the profile is ready. Read-only over Banking's `GameManager.TryReadBankBalances`; charges go through Business's journaled calls. [Details](Addons/CityServices.md#banking-balances-and-paying-through-the-journal) |
| [Addon content list](../Code/Roleplay/Api/AddonContent.Server.cs) | Server | `Rp.Addons.GetAll()`, `Rp.Addons.GetAll(kind)`, `Rp.Addons.Kinds`; staff command `rp_addons [kind]` (`drn.admin.view`) | IReadOnlyList<AddonContentRow(Kind, Id, Name, Source, Error)>; a rejected catalogue is one row with Error. Replacements: `Replaces` on jobs, products, vehicles, noticeboards, laws, proposals, approved as `kind:id` in `darkrp/addons/replacements.json` (`AddonReplacements`). [Details](Addons/ContentList.md) |
| [Store sites](../Code/Roleplay/Api/Stores.Server.cs) | Server | `Rp.Stores.TryRegisterSite(addonId, id, kind, title, position, yaw, products, out registration, out error)`, `Rp.Stores.UnregisterAddon(addonId)` | bool, IDisposable (removes the site), English error; int. Runtime only, over Stores' `DrnStoresApi`; a store-file site with the same id wins. [Details](Addons/CityServices.md#stores-a-custom-store-catalogue) |
| [Events](../Code/Roleplay/Api/Events.Server.cs) | Server | `Rp.Events.TryObserveJobChanged`, `TryObserveSalaryPaid`, `TryObserveProductPurchased`, `TryObserveCustodyChanged`, `TryObserveDeliveryCompleted` (scene, listenerId, order, observer, out subscription); `ObserveMayorChanged((prev, now) => …)` | bool + IDisposable; IDisposable. Forwards to the owners' observers (also on `Rp.Server`). |
| [Economy](../Code/Roleplay/Api/Economy.Server.cs) | Server | `Rp.Economy.TryGetBalances(actor, out cash, out bank)`, `TryGetApprovedProducts(scene, out products)`, `TryRegisterProduct(product, out registration, out error)`, `TryRegisterPurchaseRule(scene, ruleId, order, denies, out registration)` | bool. Forwards to Banking and Commerce (also on `Rp.Banking`, `Rp.Server`); charges stay with Business. |
| [UI pages](../Code/Roleplay/Api/Ui.cs) | Client | `Rp.Ui.TryOpenPage(page)` (also `CityGuide.TryOpenPage`) | bool; opens the M menu on a rail page by id, never sends a request. |
| [Commands](../Code/Roleplay/Api/Commands.Server.cs) | Both | `Rp.Commands.TryRegister(name, staffCapability, (caller, args) => reply, out registration, out error)` (host), `IsRegistered(name)`, `Send(name, args)` (client, from the addon's own `[ConCmd]`) | bool + IDisposable. Over `DrnCommandRegistry` (Server); the host checks name, arguments, pace and capability, then replies privately. |
| [Mayor's office](../Code/Roleplay/Api/CityOffice.Server.cs) | Server | `Rp.CityOffice.IsMayor(caller)`, `TryGetMayor(scene, out var mayor)`, `ObserveMayor((prev, now) => …)`, `GetDepartments(scene)`, `Appoint(mayor, businessId, target)`, `Dismiss(mayor, businessId)` | bool, CityMayorInfo, IDisposable, IReadOnlyList<CityDepartmentInfo>, `DrnBusinessRefusal`. Business registers `ICityAppointments` with `SetAppointments`; until then appointments answer Unavailable. [Details](Addons/CityOffice.md) |
| [Moderation](../Code/Roleplay/Api/Staff.Server.cs) | Server | `Rp.Server.HasStaffCapability(actor, capability)` | bool for this connected actor |
| [Custody admission](../Code/Roleplay/Extensions/CustodyAdmission.Server.cs) | Server | `Rp.Server.TryRegisterCustodyRule(scene, "port.policy", 10, denies, out var handle)` | bool and IDisposable for a CustodyAdmission veto. Registration alone has no gameplay effect |
| [Custody changes](../Code/Roleplay/Extensions/CustodyEvents.Server.cs) | Server | `Rp.Server.TryObserveCustodyChanges(scene, "port.summary", 10, observe, out var handle)` | bool and IDisposable for committed CustodyChanged outcomes. No release token is shared |
| [Staff reports](../Code/Roleplay/Modules/Moderation/Shared/GameManager.Reports.cs) | Client request | `GameManager.ReadReports(1)`, `GameManager.ResolveReport(reportId)` | void. Confirm the exact report ID first. The host checks current staff permissions. |
| [Garage](../Code/Roleplay/Modules/Vehicles/Shared/GameManager.Garage.cs) | Client request | `GameManager.RequestGarage("list", "")` | void. Use a returned instance ID for park or retrieve. Listing does not grant ownership. |
| [Appearance](../Code/Roleplay/Client/AppearanceCommand.cs) | Client | `rp_appearance` · `DarkRPNext.Client.AppearanceCommand.Open()` | void. Opens the Character page's Appearance card (DrnAppearanceCard). The host validates Apply. |
| [Inventory](../Code/Roleplay/Modules/Commerce/Shared/GameManager.InventoryDiscard.cs) | Client request | `GameManager.RequestInventoryDiscard(id, quantity, requestId)` | void. Confirm 1–8 units. Keep the same GUID in N format across retries. An interruption can remove fewer units. |
| Inventory | Client event | `GameManager.InventoryDiscardResult += OnDiscard` | Action<Guid, string, int, int> with request ID, product ID, newly removed units and remaining units. Match the pending request and unsubscribe on teardown. |
| Staff reports | Client request | `GameManager.RequestReportSummary(true)`, `GameManager.ReadReportById(id)`, `GameManager.ReadMyClaimedReport(1)` | void. Host replies privately. The first call requests French output. |
| Staff assignments | Client request | `GameManager.ClaimReport(id)`, `GameManager.ReleaseReportClaim(id)` | void. Both staff permissions are required. A claim is advisory and ends when the staff session closes. |
| [Inventory totals](../Code/Roleplay/Modules/Commerce/Shared/GameManager.Inventory.cs) | Client request | `GameManager.BrowseInventorySummary(true)` | void. Requests French private totals. Catalog availability determines whether delisted items can be identified. |
| [Appearance presets](../Code/Roleplay/Api/AppearancePresets.cs) | Client | `AppearancePresets.GetAll()`, `AppearancePresets.TryGet(5, out var light)`, `AppearancePresets.TryGetApplied(out var current)` | Read-only list or bool with a preset. The applied value excludes drafts. |
| Appearance preview | Client | `AppearancePresets.TryOpenEditor()`, `AppearancePresets.TryPreview(5)` | bool. Opens the local editor if available. Only an explicit Apply requests a host change. |
| [Garage driver seat](../Code/Roleplay/Modules/Vehicles/Shared/GarageDriverSeat.cs) | Authoring and host | Assign `GarageDriverSeat` as `FourWheelVehicle.Seat` in place of the native driver chair. | `CanEnter(player)` returns bool. The host checks assigned drivers before seating. Native and passenger seats retain their own rules. |
| [Property](../Code/Roleplay/Api/Property.Server.cs) | Server | `Rp.Property.CanUse(actor, door)`, `Rp.Property.CanLock(actor, door)` | bool per action |
| [Configuration](Configuration/SettingsApi.md) | Server | `Rp.Settings.Current`, `Rp.Settings.GetModules()`, `Rp.Settings.TryGetModule("Jobs", out var enabled)`, `Rp.Settings.TryGetAddonInt("harbor", "dock_fee", out var fee)` (also Bool, Text), `Rp.Settings.GetAddonSettings()` | RpSettings or null, read-only key/value list, bool and switch state; an addon's own setting (addon default, then operator, then map) and the list with sources |
| [Server name](../Code/Roleplay/Configuration/GameManager.ServerName.cs) | Client and server | `GameManager.ServerName` | string or null. Read-only display name from `ServerName` in the server settings (trimmed, at most 48 characters). On a client the first read asks the host and the value is checked again every minute; null while unset or unknown, so show your own fallback. |
| [Bank, ATM and loadout settings](../Code/Roleplay/Configuration/RpSettings.Bank.Server.cs) | Server | `RpConfig.Current`: `BankEnabled`, `StartingCash`, `StartingBalance` (bank), `Bank{Deposit,Withdraw,Transfer}FeePercent`, `BankMaxPerTransaction`, `BankDailyLimit`, `CashDropOnDeathPercent`, `AtmUseDistance`, `GiveCashDistance`, `Fee`, `WithinTransactionLimit`, `WithinDailyLimit`, `CashDroppedOnDeath`, `StartingLoadout`; `RpConfig.AtmSites`, `RpConfig.Applied` | Validated operator rules ([keys](Configuration/README.md#bank-and-atms)). `AtmSites` is the map file's `Atms` list or `AtmDefaults.ForMap`, empty with no map selected. `StartingLoadout` is null when `StartingLoadoutEnabled` is false. `Applied` fires after every accepted load or reload. Server code only |
| [Ownership grants](../Code/Components/Ownable.cs) | Host only | One delegate in `HasAccess` (our access hook), set by DarkRP Next | It answers yes, no or "Sandbox decides". It is not a listener list. `Rp.Props` no longer exists, and nothing in `Rp` replaces it |
| [Safeguard bridge](../Code/Roleplay/Modules/BuildAccess/Server/DrnSafeguardBridge.Server.cs) | Server (client stubs do nothing and answer false) | `DrnSafeguardBridge.Bind( scene, handler, collision )`, `DrnSafeguardBridge.GroupAllows( owner, actor, target )` | For the Safeguard adapter, which keeps the shares, trusted builders, expiry and physics. `GroupAllows` is true for a party Tool grant or the business interior rule; never for city or paid objects |
| [City events](../Code/Roleplay/Api/CityEvents.Server.cs) | Server | `Rp.CityEvents.TryGet( scene, french, out info )`, `TryGetVenue`, `IsVolunteerDrawOpen`, `TryGetVolunteerMinimum`, `TryGetSignupRemaining` | bool; `CityEventInfo( Message, RemainingSeconds )` |
| [Emotes](../Code/Roleplay/Api/Emotes.Server.cs) | Server | `Rp.Emotes.TryGet( scene, id, french, out label, out action )`, `TryGetAt( scene, index, french, out id, out label, out action )` | bool; reads operator text without sending chat. `index` starts at 1 |
| [Clinics](../Code/Roleplay/Api/Clinics.Server.cs) | Server | `Rp.Clinics.TryGet( scene, french, out label, out position, out radius )`, `TryGetNearest`, `TryGetDirections`, `TryGetNearestDirections` | bool per read |
| [Courier goals](../Code/Roleplay/Api/CourierChallenges.Server.cs) | Server | `Rp.CourierChallenges.TryGetRules( scene, out target, out durationSeconds, out minimumSecondsBetweenStarts )` | bool; no player's progress |
| [Client helpers](../Code/Roleplay/Api/JobActions.cs) | Client | `CivicActions`, `GarageActions`, `InventoryActions`, `JobActions`, `NeedsActions`, `ReportActions`, `ShopActions`, `VehicleActions` (files in `Code/Roleplay/Api`) | Send a request or open a page. The host checks every request |
| [Material policy](../Code/Roleplay/Modules/BuildAccess/Shared/DrnMaterialPolicy.cs) | Shared (same answer on client and host) | `DrnMaterialPolicy.Allows(path)`, `Allows(material)`, `Choices()`, `RopePresets`, `Title(path)` | Which surface materials players may use; pickers list `Choices()`, the host refuses the rest |

## Vendor displays

For [vendor displays](Addons/Vendors.md), compiled server code calls `DarkRPNext.VendorCatalog.TryDiscover(products, out var vendors, out var error)` with a fresh approved ProductCatalog. `TryBuild(resources, products, out vendors, out error)` accepts explicit resources. Both return bool, a detached IReadOnlyList<VendorDefinition> and diagnostic string. Clear listings on failure or unload. Display order never authorizes a purchase.

For server-side addon lookup outside Rp, use `DarkRPNext.VendorCatalog.TryGet(products, vendorId, out var vendor)`. It returns bool and a detached VendorDefinition for an exact ID. See [vendor displays](Addons/Vendors.md).

Hidden vendor markers (`VendorMarker`, `VendorBinding`) were removed: players buy at Stores' visible counters ([Stores](#stores-city-stores-npc-handover-store-sales)).

## Job spawn markers

The dedicated GameManager checks Modules.JobSpawns, Jobs and Characters before using the current role's map points. Place each marker at foot height over level ground with room for a standing player. The host probes from four units above the marker to 32 below it. It skips obstructed hulls, steep surfaces and occupied positions, preferring a different position from the last spawn. With no usable candidate the game uses normal spawn selection. A normal respawn listener can cancel or override the destination. Forced respawns skip that listener and still require a ready profile.

In compiled server code, call `DarkRPNext.JobSpawnCatalog.TryDiscover(scene, mapRoot, approvedJobIds, out var points)` with the current trusted launch map root and canonical job IDs. The bool result distinguishes invalid input from a valid empty list. The returned IReadOnlyList<JobSpawnPoint> contains detached poses in PointId order. Rebuild after a map or approval change. Discovery does not move players or authorize job changes.

## Custody points

On the dedicated host, `DarkRPNext.CustodyPointCatalog.TryDiscover(scene, mapRoot, out var points)` returns bool and an IReadOnlyList<CustodyPoint> for the single loaded launch map. Each detached pose has a unique PointId and a Detention or Release purpose. See [map setup](Addons/CustodyPoints.md). Marker discovery grants no authority over a player.

## Integration checkpoint

Public Workshop notices use the [registered reader API](Addons/Noticeboards.md). Call `NoticeboardPresentation.DrawHeldPreview(scene, boardId, this)` on each StartUpdate for F8 selection. The scene checks registration again before drawing and requires a fresh press after interruption. Bell Square uses `NoticeboardPresentation.TryDrawHeld(scene, "bellsquare.club", this, continuing)` for F7. Start with `false` and pass only the preceding frame’s return value as `continuing`.

Existing `DrawPreview(scene, boardId, this)` callers retain reader validation. The two-argument overload lacks reader identity. Keep private command replies in the session-bound F6 panel, outside public previews and retained chat.


Review ID grammar, linked fixtures, command uniqueness and scope when changing the API. Run the full offline check against one stable revision. Record live dedicated behavior, UI rendering, storage performance and clean-client Workshop contents separately.


## Owner-only shortcut layout and presentation

The client sends a request ID, last confirmed layout revision, operation, two integer arguments and typed key through [GameManager.LayoutRequest](../Code/Roleplay/Modules/Loadouts/Shared/GameManager.Loadouts.cs). The host resolves the active account from the caller. Only that recipient can receive the reply. Replacing the scene, pawn or session retires the local mirror. A timeout requires a new read before another edit.

The [layout codec](../Code/Roleplay/Modules/Loadouts/Shared/DrnLayout.cs) records an active bar and three groups of ten shortcut preferences. A slot is empty or identifies a weapon prefab, approved tool mode or usable product. The host rechecks eligibility. No operation grants an item. Account layouts use two revision-checked slots in [DrnLayoutStore](../Code/Roleplay/Modules/Loadouts/Server/DrnLayoutStore.Server.cs). Layout revisions do not establish an inventory revision or a quantity guarantee.

The read operation returns one private range of up to 24 owned stacks, using a zero-based offset and an optional name or product search. The low bit filters for meals and the next bit sorts by quantity. A missing row never deletes a shortcut. [The menu shell](../Code/Roleplay/Client/DrnMenuShell.Shortcuts.cs) handles a selected food with the existing private offer protocol. The host receipt stays in the guide and expires independently of panel layout. Only explicit confirmation can request consumption.

The isolated system scene replaces Score, the inventory selector, tool instructions, interaction prompts, ownership labels and vitals presentation. The [HUD owner](../Code/Roleplay/Client/Interface/HUD/DrnHudMount.World.cs) attaches passive children directly to the active canvas and yields to existing presenters in alternate scenes. Native interaction, persistence across devices, and direct tool and preset enforcement require independent verification.

The host includes unique approved tool type names in the private layout reply when Building is enabled and the current player has a toolgun. Build Quick tools ([DrnQuickTools](../Code/Roleplay/Client/Interface/Build/DrnQuickTools.razor)) shows the filtered list. Choosing targets only a shortcut position. The owner and tool mode are revalidated at use. This assignment projection is not a general placement permit. The cloud activity mark uses the real aggregate busy flag and never reports a percentage.

### Shortcut stock and navigation

The owner-only layout reply includes a quantity snapshot for assigned bag items across all three bars. DrnShortcutStock projects each distinct product once from the authenticated profile, independently of search results. The view distinguishes a missing reply, zero stock and an unavailable action. Counts describe the last acknowledged layout response. The server checks availability again at activation and the original review still gates consumption. The snapshot is neither a permission nor a persisted inventory copy.

DrnHudMount.WheelTarget takes the currently equipped weapon as its anchor, skipping invalid, blank and repeated entries. The tenth position displays 0 in movement and swap hints. Weapon eligibility stays with the existing switch path.

### Menu and HUD integration

| Client entry point | Owner and result |
| --- | --- |
| [DrnLoadout.Read and Send](../Code/Roleplay/Modules/Loadouts/Client/DrnLoadout.cs) | The local player inventory owns one pending request. A true return means the request was sent. Use the correlated private reply for the outcome. After a timeout, issue a fresh read before editing. |
| [Hotbar reset confirm](../Code/Roleplay/Client/Interface/Loadouts/DrnInventoryPage.razor.cs) | Client | Clear bar and Reset all on the Inventory page wait for a second press or Cancel. The request is dropped if the layout changed or is not ready. The host validates the reset. |
| [DrnHudMount.ProjectHints](../Code/Roleplay/Client/Interface/HUD/DrnHudMount.BindingHints.cs) | HUD-internal: the hotbar works out which slot and bar keys are bound for gameplay and which work right now, separately, and labels its cells from that ([DrnHudMount.Weapons](../Code/Roleplay/Client/Interface/HUD/DrnHudMount.Weapons.cs)). Slot and bar bits are independent; bit 9 is the tenth position. The old in-menu key guide is gone (Client UI 850209bc). |
| [PrivateReplies.Shortcuts](../Code/Roleplay/Client/PrivateReplies.razor.cs) | The reader checks the local bindings for P and F6 separately. Preferred returns the first free key or an empty string. Read replies remains the menu path for a current summary. A free key establishes no message or recipient access. |
| [DrnHudMount display owner](../Code/Roleplay/Client/Interface/HUD/DrnHudMount.DisplayOwner.cs) | The client binds one local display session to the current HUD and Home. The settings store uses local cookies for visibility, size and legends. The server stores the three shortcut layouts. Detach the prior Home and release the admission when the session ends. |
| [DrnBuildPages.Offer](../Code/Roleplay/Client/Interface/Build/DrnBuildPages.cs) | The Build workspace may receive an immutable approved catalogue for its current audience and visit. Invalid or absent approval returns no offer. The guide remains available. The first new catalogue waits for the active estimate and its Back transition to finish. Existing offers remain subject to immediate withdrawal. |

## Server-authoritative building policy

Owned by Protection ([BuildAccess](../Code/Roleplay/Modules/BuildAccess), [PropProtection](../Code/Roleplay/Modules/PropProtection)). The host decides every building capability. The actor is always the RPC caller or the toolgun's network owner, never a client-supplied name or account. A client UI that hides or disables a control is presentation only.

### One capability registry

| Registry | Meaning | Used by |
| --- | --- | --- |
| [DrnToolPolicy.Allows(typeName)](../Code/Roleplay/Modules/BuildAccess/Shared/DrnToolPolicy.cs) (shared) | Exact CLR names of reviewed tool modes: Select, Builder, Duplicator, Remover, Colour, Material, Inflator, Weld, BallSocket, NoCollide, Elastic, Rope, Slider, Light, Button, Camera. Any other mode, including a new or addon mode, is unreviewed and denied. A match grants no build rights by itself. | Q tool list, C inspector, hotbar shortcuts, preset chooser, host selection and action checks |
| [BuildingTools.Allows(type)](../Code/Roleplay/Modules/Building/Server/BuildingTools.Server.cs) (server) | Prohibited component types: motors, wheels, length constraints, thrusters, hoverballs, balloons, emitters, entity spawners, trails, weapons (`BaseCombatWeapon`, which are equipment, not building), and any tool mode outside DrnToolPolicy. | Duplicator pastes (serialized and live graph) and entity prefab spawns |
| [DrnSpawnPolicy.Allows(ident)](../Code/Roleplay/Modules/BuildAccess/Shared/DrnSpawnPolicy.cs), `Allows( kind, path, source = null )`, `AllowsBuilder( id )` (shared, bool) | What players may spawn: `prop:` models listed in `spawnlists/sandbox/steel_structures.spawn` (without vehicle frames) or the `spawnlists/drn/` prop lists, and builder pieces with an approved material. The one scripted entity is the Kestrel turret, see [Turrets](#turrets). Every other kind is refused; furniture spawns as ordinary props. Nothing longer than 512 units on any side spawns: loaded models are checked on the host, and an over-long builder piece is left out of Q (`AllowsBuilder` false) while a request for it is refused with the `TooLarge` reason (`DrnPropLength`). Example: `DrnSpawnPolicy.Allows( "prop:" + modelPath )`. | Q catalogue, spawn lists, saved shortcuts, `GameManager.Spawn` |
| `DrnSpawnHooks.Filter` ([DrnToolPolicy.cs](../Code/Roleplay/Modules/BuildAccess/Shared/DrnToolPolicy.cs), shared event) | An addon's extra refusal, `(kind, id) => bool`. It can only narrow the lists above. The `entity` kind covers the turret only. | Every check above |

### Enforced on the host

| Operation | Check | Result when denied |
| --- | --- | --- |
| Selecting a tool (`Toolgun.SetToolMode`, `PlayerInventory.HostSetToolMode`, hotbar use) | `DrnBuildAccess.AdmitsSelection`: caller is the gun's owner, active session, Building module enabled, current pawn holds this toolgun, mode approved and its name unique among loaded modes. `SpawnerTool` is selectable only while it carries a payload admitted by `Toolgun.SetSpawner`. Checked before a mode is created or enabled. | Mode unchanged, no reply |
| Granting a missing toolgun (`HostSetToolMode`, `Toolgun.SetSpawner`) | `DrnBuildAccess.AdmitsActor`: active session, Building enabled, current pawn | Nothing granted, no payload set |
| Restoring a preset | Presets are personal client files ([ToolPresetStore](../Code/UI/ToolPresets/ToolPresetStore.cs)) with no RPC. Restored values reach the host only as owner-synced tool properties or as the `configuration` string of a placement RPC. The host revalidates them at use with [DrnToolSettings](../Code/Roleplay/Modules/BuildAccess/Server/DrnToolSettings.Server.cs): numbers, vectors and colours finite, a clamped `[Range]` respected, enums defined, text at most 512 characters. Every tool action checks the tool's current `[Property]` settings. Camera and button placement check their configuration before staging. Light, emitter and thruster placement keep their own `TrySettings`. A preset for an unapproved tool can never act. | Action cancelled, nothing created or changed |
| Any tool action | `DrnBuildAccess.OnToolAction` cancels unapproved modes, stale actors, a disabled Building module and unusable settings before mutation, including updates to existing objects and reloads. Then `BuilderPolicy`, limits, ownership (`HasAccess`) and the dedicated placement validators run. The chosen material travels inside the tool's own RPC, so `DrnMaterialGuard` checks the result right after the action (see Materials below). | Cancelled, nothing created or changed |
| Any spawn (Q catalogue `GameManager.Spawn`, `SpawnerTool`, duplicator, entity spawner) | `DrnBuildAccess.OnSpawn` requires an active session and the Building module. An entity prefab must also be fully resolved and pass `BuildingTools.Allows`. Unresolved prefab aliases fail safe. | Cancelled |
| Loading and pasting a duplication | Every serialized object, child and disabled component passes `BuildingTools.Allows`. `__type` is resolved the way the engine deserializer resolves it. An unresolved name, which the engine would retry without its namespace, rejects the paste. Prefab links are rejected, not inspected: any object key containing `Prefab`, any engine `__` key other than `__guid` and `__version` (this covers the engine's misspelled `__NetworkedPrefaInstance`), and ambiguous key spellings. The live graph, including disabled objects and components, is checked again before and after network publication and must contain no prefab instance. One prohibited part rejects the whole paste and rolls it back. Old saved creations go through the same path. | Paste refused, nothing kept |
| Editing an owned object | Sandbox's `GameObject.HasAccess( caller )`, which asks our access hook first; "Sandbox decides" means `sandbox.ownership.checks` (owner or admin). Our grants: saved Parties grants (`DrnPropGrants`: Physgun, Tools, Delete, Duplicate) and Safeguard's narrow grants on the two inspector actions (axis locks, collisions) | Denied |

Ordinary models, builder shapes, map objects, vehicles and unrelated gameplay entities are not tool capabilities and are unaffected.

### Opening the Build pages

[DrnBuild.TryOpen( DrnBuild.Page page = Guide )](../Code/Roleplay/Client/Interface/Build/DrnBuild.cs) (client only) is the one entry to the city menu's Build area for the Q Utilities button, the menu shell and addons (also reachable as `DrnMenu.TryOpenBuild`). `Page` is `Guide`, `Construction`, `Physics` or `ToolShortcuts` (append only). It returns true when the menu opened from idle and the page is queued. The workspace mounts over a few frames and shows the page within about 90 frames. `Construction` falls back to the Building guide when the host offers nothing. It returns false when another menu or a text entry is active, there is no live session, or the language is not English. It never toggles a menu closed and grants nothing. Client UI implements the opening in [DrnMenuShell.BuildOpener.cs](../Code/Roleplay/Client/DrnMenuShell.BuildOpener.cs) (`DrnMenuShell.TryOpenBuild`).

### Showing the right disabled states (Q and C menus)

- Hide or disable any tool whose type name fails `DrnToolPolicy.Allows`. Prefer the host's projected list: the private layout reply carries the unique approved tool names when Building is enabled and the player has a toolgun. An empty list means "no building now", not "all tools".
- When the Building module is disabled, show tool selection, Q spawning and pastes as unavailable. The host denies them all.
- Treat a stored preset for an unapproved tool as unavailable rather than offering to restore it. A preset with a non-finite number or an out-of-range value for a clamped setting will be refused at use. Flag it rather than restoring it silently.
- For a duplication, the client cannot predict the result. Show the outcome only after the host replies. A dupe that contains a prohibited part or a prefab instance is refused as a whole.
- A disabled state is advice only. Never assume a visible control is permitted.

### Permission changes while a placement waits

Source review (2026-12-17) of every host path with an `await` between admission and effect:

| Path | Waits on | Rechecked after the wait |
| --- | --- | --- |
| `GameManager.Spawn` (Q catalogue) | `spawner.Loading` | Spawn context, then all `OnSpawn` checks, then `BuildingModels` creation, which re-reads session, Building, model policy, burst and quota synchronously |
| `SpawnerTool.DoSpawn` | `Loading` (prop, dupe only). Entity payloads do not wait; `OnSpawn` refuses an unfinished load. | Same as above |
| `DuplicatorSpawner.Spawn` (tool paste and Q dupe) | Builder block prewarm | Spawn context, `BuilderPolicy.CanBuild`, then `PasteReady`: model policy snapshot, burst, quota, live graph, all without further waits |
| `MaterialTool.SetMaterial` | Cloud material download (Sandbox, unedited) | Not rechecked by Sandbox. The download can happen, but `DrnMaterialGuard` resets a refused material on the post-action event and every second, and tells the player |

Light, button, camera, balloon, thruster, hoverball, wheel, emitter, rope and constraint actions are synchronous from their checks to creation. `spawner.Spawn` returns a completed task on the dedicated host for props, mounts, prefabs and builder shapes.

### Direct and internal spawns

The Q catalogue calls `GameManager.Spawn` directly. The SpawnerTool path reaches the same `ISpawner` through `Toolgun.SetSpawner`. Both raise `OnSpawn` with the same spawner and player, then create through the same `BuildingModels` functions. They differed for weapon prefabs: the direct path gave the prefab to the caller's inventory, skipping `BuildingModels`, quotas and the Building module, while the SpawnerTool placed it in the world. For example, `spawn entity:weapons/M4a1/m4a1.sent` from any client console granted an M4A1. Weapons are now in `BuildingTools.Allows`, so both paths, pastes and entity spawners refuse them. Direct spawns also check the Building module in `OnSpawn` itself, not only at creation.

### Refusal reasons shown to the player

The host picks the reason and sends it to the refused player only. The client words it and never decides one itself. Enum [DrnBuildRefusal](../Code/Roleplay/Modules/BuildAccess/Shared/DrnBuildRefusal.cs) (wire value is the number, append only):

| Code | Sent when | Player sees |
| --- | --- | --- |
| `BuildingOff` (1) | Tool action, selection, toolgun grant or spawn while the Building module is off | Building is turned off in this city right now. |
| `ToolNotApproved` (2) | Tool action or selection of a mode outside `DrnToolPolicy` | That tool isn't available in this city. |
| `SettingInvalid` (3) | `DrnToolSettings.Valid` fails at use, or a camera, button or light placement configuration is unusable | A tool setting is out of range. Reset the tool or pick another preset. |
| `ProhibitedPart` (4) | Entity prefab or paste (serialized or live graph) with a part refused by `BuildingTools.Allows` | Refused: it contains a part this city doesn't allow, such as machinery or a weapon. |
| `PrefabLink` (5) | Paste object with a prefab key or engine `__` key other than `__guid`/`__version` | Refused: the saved creation links to a prefab. Save a plain copy and try again. |
| `BurstLimit` (6) | `BuildingModels.Reserve` finds the rolling burst full | You're placing too fast. Wait a moment and try again. |
| `ModelPolicy` (7) | Q prop or mount spawn, or paste, with a model the dedicated model policy refuses | That model isn't allowed in this city. |
| `MaterialNotAllowed` (8) | Material tool, rope, elastic or slider line, builder block or placed entity with a material outside `DrnMaterialPolicy` | That material isn't allowed in this city. Pick one from the list. |
| `NotYours` (9) | An undo skipped objects the ledger no longer gives to this player (someone else's, or bought or handed over) | That belongs to another player. |
| `CityProperty` (10) | A non-admin physguns, freezes or unfreezes a city-owned root (`DrnCityLock`) | That belongs to the city. Only staff can move or change it. |

- Host: `DrnBuildRefusals.Send( actor, reason )` (server only). The actor is always the validated RPC caller or owner. One message per player per 0.75 s, so the first and most specific layer wins and a held trigger doesn't spam. A stale or foreign actor, malformed paste JSON, ownership (`HasAccess`) and an unresolved prefab get no reason. Category limits keep their existing `#limit.reached` notice.
- Client: `DrnBuildRefusals.Received` (event), `Last`, `LastAt` and `Text( reason )`. Each reason shows as a notice. Build UI may use `Last` to point at the matching entry in the Building guide's Refusals help.
- Light placement reports `SettingInvalid` when its configuration is unusable. Emitter and thruster are unapproved tools and stop at `ToolNotApproved` first.

### Turrets

The Kestrel turret is a Buildkit add-on (scripts under `Assets/turret`). [Modules/Turrets](../Code/Roleplay/Modules/Turrets) fits it to this city, server only:

- [DrnTurretAccess](../Code/Roleplay/Modules/Turrets/Server/DrnTurretAccess.Server.cs): `MayPlace( player )` says who may place one ([turrets.json](Configuration/Turrets.md), admins by default) and tells a refused player `TurretNotAllowed` (18). Asked for the Q spawn, by `DrnCircuitGate` in front of Circuit's host, and for every turret that appears.
- [DrnTurrets](../Code/Roleplay/Modules/Turrets/Server/DrnTurrets.Server.cs): checks each new turret once, keeps it breakable (`drn_breakable`), switches it off while its owner is in custody, credits its rockets to the owner, and lends owned and job guns to it. `Lent( owner, prefab )` is true while such a gun is mounted; Equipment then hands out no second one. The item never leaves the profile.

### Materials

[DrnMaterialPolicy](../Code/Roleplay/Modules/BuildAccess/Shared/DrnMaterialPolicy.cs) is the one rule, compiled on client and host: local mounted `.vmat` files only (workshop packages and downloaded package materials refused), not under engine, editor, effect or interface folders of `materials/`, not error, line, helper or decal materials; Sandbox's six rope looks (`RopePresets`) and the builder default always allowed. Pickers list `Choices()` and never offer what the host refuses. The host ([DrnMaterialGuard](../Code/Roleplay/Modules/BuildAccess/Server/DrnMaterialGuard.Server.cs), dedicated only) checks results, because Sandbox sends the path inside each tool's own RPC:

| Path | Check | When refused |
| --- | --- | --- |
| Rope, elastic, slider | Created line objects after the action | Destroyed, `MaterialNotAllowed` |
| Material tool | Tracked builds after the action | Override reset, `MaterialNotAllowed` |
| Builder block (Q) | `BuilderSpawner` data in `OnSpawn` | Cancelled, `MaterialNotAllowed` |
| Placement tools and the builder tool | `DrnPlacementAudit` before attributing | Destroyed, `MaterialNotAllowed` |
| Sandbox inspector RPCs (`GameManager.ChangeMaterialOverride`, `ChangeWholeMaterialOverride`), pastes | Every second over tracked builds | Override reset silently (no player to tell) |

### Undo and ownership guards

- Sandbox's undo history is per player and holds only what that player created; `UndoSystem.UndoEntry(id)` can only address the caller's own entries. [BuildLedger](../Code/Roleplay/Modules/Building/Server/BuildLedger.RopeUndo.Server.cs) (`Global.IUndoEvents.OnUndo`) takes out of the entry any object it now gives to someone else or records as Paid (it stays, the rest is undone, the player gets `NotYours`), and vetoes an entry whose rope would remove someone else's child. Shares never grant undo.
- The physgun asks the held root (`IPhysgunEvent.OnPhysgunGrab`). DarkRP Next refuses a grab or hand carry for city-owned objects (`DrnCityLock`, below) and for another player's build unless its owner saved a Physgun grant (`DrnBuildLifetime`, `BuildLedger.MayHandle`).
- Sandbox's tool, remover and inspector RPCs check `GameObject.HasAccess`, which with `sandbox.ownership.checks` on means owner or admin only. [DrnOwnershipChecks](../Code/Roleplay/Modules/BuildAccess/Shared/DrnOwnershipChecks.cs) turns it on (the code default is off) unless the PropProtection module is disabled. Our access hook is the only way to widen or narrow it.
- City lock ([DrnCityLocks](../Code/Roleplay/Modules/BuildAccess/Server/DrnCityLocks.Server.cs), host): every city-placed root (collider or model; not world, terrain, player, debris, a ledger build or already owned) gets an `Ownable` owned by `Connection.Host` and a host-only [DrnCityLock](../Code/Roleplay/Modules/BuildAccess/Shared/DrnCityLock.cs). Sandbox's `HasAccess` then refuses non-admin tool, remover, duplicator and inspector RPCs (silently, no event), and DrnCityLock refuses non-admin physgun use with `CityProperty`. Use and each module's own RPCs are unaffected. `DrnCityLock.IsCity(go)` lets systems that treat any `Ownable` root as player-made skip city objects.

### Circuit hardware on Downtown doors

Owned by Protection. The Buildkit scripts in `Assets/drn` call these public types to attach a Circuit door device, such as a keypad, to a fitted Downtown property door. Ladder hatches are never supported.

| Entry point | Side | Result |
| --- | --- | --- |
| [DrnCircuitPreview.Supported( root )](../Code/Roleplay/Modules/Downtown/DrnCircuitPreview.cs), `HasHardware( root )` | Both | bool. Whether the door can take a device, and whether something pressable is already attached. Neither grants anything. |
| `DrnCircuitPreview.TryPress( root, e, out var handled )` | Client | bool. True when attached hardware owns the press, so the door's own Use must not run. `handled` says whether the device accepted it. |
| [DrnCircuitHost.Open( root )](../Code/Roleplay/Modules/Downtown/DowntownCircuit.Server.cs), `Locked( root )` | Host | bool. Open or moving, and locked. An unsupported door answers closed and locked, and so does every call in a client build. |
| `DrnCircuitHost.Request( root, caller, action, commit, forget )` | Host | bool. `action` is `install`, `use`, `lock`, `unlock`, `open`, `push`, `pull` or `close`. With `commit` false it only checks; `install` and `use` are checks only. The host checks the caller's aim, job door rule and property rights: only the owner installs, the owner or a co-owner locks. `forget` clears the device's stored PIN when the title has a new owner. |
| [DrnCircuitParts.Excluded()](../Assets/drn/Shared/DrnCircuitParts.csx) | Script, both | string[] of the Circuit physics parts DarkRP Next turns off: hydraulic, servo, magnet, vector thruster, hoverball, weight and latch. |

Example: `DrnCircuitHost.Request( door, caller, "unlock", true, forget )`.

### Still unverified

Not yet demonstrated in a running dedicated server: direct selection RPCs against a live client, prefab aliases and patches that could be inspected safely instead of rejected, the spawn and wait cases above against a live client, refusal messages reaching a joined client, and legitimate vehicle and map behavior. Q-spawnable health and ammo pickups and NPCs armed with the player's chosen weapon are still allowed; whether a city allows them is a product decision. Most tool settings use an unclamped `[Range]`, which the panel lets players exceed. The host enforces only finiteness for those, so very large but finite values (for example a rope radius) still pass. Whether to enforce hard bounds is a product decision.

## Inventory, equipment and gear shortcuts

Server role. Module [Equipment](../Code/Roleplay/Modules/Equipment). The profile stack in `Profile.Inventory` stays the only ownership record. Equipment marks owned units and applies their effects. It never creates, grants or moves ownership.

### Item capabilities

[DrnItemDefinition](../Code/Roleplay/Modules/Equipment/Shared/DrnItemDefinition.cs) adds optional capabilities to a saved product ID: category, maximum stack, `DrnItemActions` (Use, Equip, Hotbar, Protect, Discard), slot, job list, staff capability, armor points (0–100), an optional `ArmorTier` shown to players (`HG1`, `HG2`, `RF1`, `RF2` or `RF3`; it changes no protection, and an unknown value is left out of `Effects`), environmental `Resistances` (tag to percent), weapon prefab, icon and model. Name and description still come from inventory labels and the approved product.

| Owner and source | Availability | Example call | Result |
| --- | --- | --- | --- |
| [DrnItems](../Code/Roleplay/Modules/Equipment/Server/DrnItems.Server.cs) | Server | `DrnItems.TryRegister( new DrnItemDefinition { Id = "city.vest", Category = DrnItemCategories.Armor, Actions = DrnItemActions.Equip \| DrnItemActions.Discard, Slot = "armor", ArmorPoints = 50 }, out var handle, out var error )` | bool, IDisposable and error string. One registration per ID. Dispose on unload. Validation checks the ID, category, slot and effect pairing. |
| DrnItems | Server | `DrnItems.TryRegisterSlot( new DrnEquipmentSlotDefinition( "gloves", 70, DrnSlotKind.Gear, false ), out var handle, out var error )` | bool, IDisposable and error string. Adds a slot without changing the base inventory. Only the built-in armor slot grants armor. |
| DrnItems | Server | `DrnItems.Slots`, `DrnItems.GetSlot( id )`, `DrnItems.TryGet( id, out var item )`, `DrnItems.Generation` | Read-only slot list in presentation order, one slot, an exact registration and a change counter. |

A product without a registration keeps its previous behavior. An approved meal resolves to a usable consumable with Use and Hotbar. Any other product resolves to a miscellaneous item with Discard and Protect. No product or addon needs rewriting. Addons ask the Addons role for an `Rp.Server` wrapper if they need one.

Built-in slots: `armor` (Armor), `special` (Gear) and `job` (Job). Only `armor` is always visible. The other two appear when the player owns eligible equipment. There are no weapon slots (user decision, 2026-12-18): weapons live in the item grid and on the hotbars only. A weapon item declares `WeaponPrefab` and no slot. `TryRegister` turns an older registration that named `primary`, `secondary` or `melee` into a carried weapon, and `TryRegisterSlot` refuses a Weapon-kind slot or one of those IDs. `DrnSlotKind.Weapon` stays only for wire compatibility.

### Client requests and replies

All requests are owner-only. The host derives the account from `Rpc.Caller`, limits each connection to one request per 0.1 s, ignores a repeated request ID and replies only to the caller. Client UI and HUD subscribe on the client.

| Entry point | Side | Result |
| --- | --- | --- |
| [GameManager.BrowseInventoryRange( request, offset, count, query, category, sort )](../Code/Roleplay/Modules/Equipment/Shared/GameManager.Equipment.cs) | Client request | bool. True means the request was sent. `count` is 1–64 (`InventoryBrowseMax`). `query` matches the ID and English label. `category` is a `DrnInventoryFilters` filter (at most 29 characters): a `DrnItemCategories` ID, `equipped`, `favorites` (session-protected), `equippable` (every owned item with a slot and the Equip action), `slot:<slot id>` (`DrnInventoryFilters.ForSlot( slot )`: items that fit that slot) or empty. Restricted rows stay in the results with `DrnItemFlags.Restricted`. An unknown filter replies with no rows and status "Unknown category". `sort` is `DrnInventorySort`. |
| `GameManager.InventoryBrowseReply` | Client event | `Action<Guid request, long inventoryRevision, int offset, int total, IReadOnlyList<DrnInventoryRow> rows, IReadOnlyList<string> categories, string status>`. The revision is the profile sequence and changes with every committed profile change. -1 means unavailable. `categories` lists every category present in the whole inventory, so hide the others. An offset past the end returns no rows and the real total. |
| `DrnInventoryRow` | Both | `Id`, `Quantity` (including equipped units), `Equipped`, `Free`, `Name` (empty means use the client presentation name), `Category`, `Actions`, `Slot`, `Flags` (`DrnItemFlags`: Protected, ServerProtected, Delisted, Restricted, Usable), `MaxStack` (0 = configured limit), `Icon`, `Effects` and `Weapon` (the weapon prefab path a weapon item gives, such as `weapons/colt1911/colt1911.prefab`, or empty; for picking weapon art). |
| `GameManager.ReadEquipment( request )` | Client request | bool. Sends a read. |
| `GameManager.RequestEquip( request, expected, slot, product, unit )` | Client request | bool. `expected` is the last equipment revision you received. `unit` is `Guid.Empty` for the best available unit, or a stored `DrnTrackedUnitView.Instance`. |
| `GameManager.RequestUnequip( request, expected, slot )` | Client request | bool. The unit's remaining condition stays with that unit. |
| `GameManager.EquipmentReply` | Client event | `Action<Guid request, long revision, IReadOnlyList<DrnEquipmentSlotView> slots, IReadOnlyList<DrnTrackedUnitView> storedUnits, string status>`. Request is `Guid.Empty` for host updates after spawn, death, job change or inventory change. Revision -1 means unavailable; read again before editing. The revision changes only when slot occupancy changes, not when armor wears. |
| `GameManager.LocalArmorTier` | Client | string. The tier of the armor you wear from the latest equipment reply, `Unarmored` for a confirmed empty armor slot, or null when unknown or unrated. |
| `DrnEquipmentSlotView` | Both | `Slot`, `Kind`, `Visible`, `Instance` (`Guid.Empty` when free), `Product`, `Condition`, `MaxCondition`, `Name`, `Restricted` and `Effects`. |
| `Effects` | Both | The item's effects, shown before equipping: comma-separated `kind:value` pairs in a fixed order, for example `armor:50,tier:HG1,resist.fall:50,weapon:1`. Read it with `DrnItemEffects.Parse( effects )` and label each pair with `DrnItemEffects.Describe( kind, value )` ("Armor 50", "50% less fall damage", "Carried while owned"). Unknown pairs are skipped. Rows and slots from the first release, without this field, still decode with it empty. |

Status strings: empty or `Equipped`, `Unequipped` on success. Refusals are `Equipment unavailable`, `Storage unavailable`, `Equipment changed · Review and try again` (stale revision), `Not available right now` (no live pawn), `Weapons are carried, not equipped` (`DrnEquipmentSlotDefinition.WeaponsCarried`: a retired weapon slot or a weapon item), `Unknown equipment slot`, `Item not owned`, `Item does not fit this slot`, `Restricted for your job or permissions`, `No available unit`, `That unit is not available` and `Save unconfirmed · Reload before editing`. A host update can carry `Some equipment was removed`.

### Equip validation and effects

Each equip or unequip checks, in order: the dedicated host, a ready profile for this connection, enabled Characters and Inventory modules, readable equipment storage, the expected revision, a live pawn owned by the caller, a registered slot, current ownership (`Inventory[product] > 0`), the item's slot, job and staff capability, and enough owned units. A unit can be equipped in only one slot. Tracked units never exceed the owned quantity.

Armor sets `Player.Armour` to the unit's condition, capped at the definition's armor points and `MaxArmour`. Damage lowers armor as before. The host folds the loss into the unit every frame. It saves at most every 2 s, and immediately on death, unequip and disconnect. Unequipping removes only the protection this service applied and stores the unit with its remaining condition. Re-equipping, reconnecting, respawning and changing jobs re-apply the stored condition. They never restore it. If a save fails, the lowest known condition is reapplied after the reread.

Weapons are carried, not equipped. Each owned weapon item (quantity above 0, allowed for the job and staff capability) gives its prefab once per life, after the engine restores the saved loadout, unless the pawn already holds that weapon. It then goes on the hotbar as an ordinary `w:` weapon key. When the item is sold, discarded or no longer allowed, the host takes back only the weapon this service gave. Saves made when weapon slots existed load as before: a unit saved in `primary`, `secondary` or `melee` has no slot to return to, so the next reconcile stores it and saves once. The item stays in the inventory (ownership is the profile stack), so nothing is lost or copied. No built-in product declares a weapon. Carried weapons have been compiled but not yet exercised in a running game.

Starting loadout (user decision, 2026-12-18): a player spawns with the physics gun and tool gun only, with no guns, camera or crowbar. The host's `Global.IPlayerEvents.OnPlayerLoadout` handler ([GameManager.SandboxHooks.Server.cs](../Code/Roleplay/Core/Server/GameManager.SandboxHooks.Server.cs)) replaces the player prefab's starter items with `DrnStartingLoadout.For( RpConfig.Current )` ([DrnStartingLoadout.Server.cs](../Code/Roleplay/Core/Server/DrnStartingLoadout.Server.cs)). That is the server owner's `StartingLoadout` setting, which defaults to `weapons/physgun/physgun.prefab` and `weapons/toolgun/toolgun.prefab`, or the built-in list when no settings are loaded. `player.prefab` stays upstream. Null (`StartingLoadoutEnabled` off) leaves Sandbox's own list; an empty list gives no weapons. When an admin turns on Sandbox's Re-equip Last, the remembered hotbar is filtered before respawn. It keeps only the starting list and the weapon items the player still owns, so a pistol or camera picked up from the world never comes back. An emptied list falls back to the starter items. The editor dev session (client build) keeps Sandbox's list.

Resistances reduce environmental damage on the host, before armor and health: `fall`, `explosion`, `shock` and `crush`, 1–75% each, only on items with a slot. The host applies them in the pre-damage event (`Component.IDamageable.IEvents.OnDamaging`) to the equipment pawn only. Nothing stacks. Per tag, the highest equipped value counts, and when damage carries several tags, the best of them applies once. Combat damage is not reduced except through armor.

Not offered: movement, job and utility bonuses. Movement is simulated on the owning client and the host cannot enforce speed, so such an effect would be cosmetic or exploitable. Job and utility effects need their owning systems to read equipment first. Add them only after that design is approved.

Reconciliation runs when the profile sequence, registrations or job change. Units beyond the owned quantity are dropped. Stored units go first, best condition first, then equipped units. Units whose item no longer fits their slot or job become stored units. The owner receives a host update.

### Consistency with existing inventory actions

`Profiles.TryDebitItem` refuses to take an equipped unit. The host installs `Profiles.ReservedUnits`. If that reader fails, the debit is blocked, and while equipment is unreadable, products that can be equipped are blocked too. Meal consumption and discard both go through this path. Discard admission refuses a quantity larger than the free units. The preview adds `Equipped units cannot be discarded`. Gives remain preview-only.

### Shortcut layout additions

`ReceiveLayout` gains a final `availability` argument, so client and host must run the same build. After `DrnLoadout.Receive`, the client raises `GameManager.LayoutAvailabilityReply` (`Action<Guid request, long revision, string availability>`). It carries one character per slot, 30 in all: `.` empty, `+` available, `e` equipped gear, `-` not held now (lost on death, exhausted or not owned), `r` restricted by job, permission or tool policy, and `?` saved identity without a current definition. An empty string means no layout. The projection is for display. The `use` operation checks eligibility again.

A `g:<product>` shortcut refers to equippable gear. It is eligible while the product is owned, can be equipped and is not restricted. On the active bar, `use` toggles the item in its slot through the same validated path and sends an equipment host update. Existing `w:`, `t:` and `i:` behavior is unchanged.

The host pushes the projection without a request: after spawn (once the saved loadout is restored), after death (weapons and tools then show `-`), and after any reconciliation when the inventory, registrations or job change. The push is `GameManager.ReceiveLayoutAvailability( recipient, revision, availability )`, owner-only, and it raises `LayoutAvailabilityReply` with request `Guid.Empty`. Ignore a push whose revision differs from your loaded layout and read again. Identical pushes are not repeated.

Reconciliation removes only gear that is confirmed gone: a `g:` shortcut whose product has a current equippable registration and zero owned units, on every bar ([DrnLayoutReconcile](../Code/Roleplay/Modules/Loadouts/Server/DrnLayoutReconcile.Server.cs)). The host commits the cleared slots as a new layout revision and reports `Removed N shortcut(s) for gear you no longer own`. A write that was based on the old revision is refused with that status plus ` · Review and try again`. Everything else is kept and only marked: weapons and tools lost on death (`-`), exhausted meals (`-`), restricted items (`r`) and identities without a current definition (`?`).

### Persistence and compatibility

Staff limits for the add-on tools live in `drn_addon_limits/0000000000000001/<0|1>.limits` (magic `DRAL1`, one row for the server, same revision store; `DrnAddonLimits.Server.cs`).

Equipment records live in `drn_equipment/<account>/<0|1>.equipment`. They use the [revision store](../Code/Roleplay/Core/Server/DrnRevisionStore.Server.cs) shared with layouts: two alternating digest-checked slots, header `DRE1` and payload version `E1`. A record is created on first equip. No existing record is migrated or rewritten. Profiles, purchase journals, balances and receipts are not changed. Layout files keep their exact `DRN1` format, and `DrnLayoutStore` now wraps the shared store. An unreadable equipment record stays on disk, equipment stays unavailable, and no reset happens.

### Profile journal row versions (Server)

`drn_profiles/<account>/<sequence>.json`, create-only, replayed and fully checked on load:
- v1: opening balance and credits.
- v2: a purchase paid from the bank, only while the account holds no cash.
- v3: a property debit.
- v4: one held unit removed.
- v5: one cash movement (`ProfileJournal.Cash.Server.cs`). Kinds: `Opening` (once), `Deposit`, `Withdraw`, `DeathDrop` and `Pickup` (each of the last two once per reference). The row holds the amount, fee, reference, resulting cash and bank, and UTC time.
- v6: a purchase paid from cash first (`Amount`), with the rest from the bank (`Debit`).
- v8: units of one item credited (a world pickup, or a dropped item returned).
- v9: processing (`ProfileJournal.Processing.Server.cs`). `Stage` 0 takes every input in one row and opens the process named by `Reference` (`Items` lists the inputs as `product*units` joined by `,` in ordinal order; `ProductId`, `Amount` the promised output; `Time` the unix second it is due). Stage 1 gives the output (only once due) and stage 2 gives the inputs back; either closes the process for good. Replay rebuilds each row from its digest.

Rows from v3 up are canonical JSON, and replay rebuilds each one from the previous position. Cash is kept beside the account position, never inside `AccountPosition`, so stored transfer and property positions still compare equal.

Transfer intents (`drn_transfers/<index>.json`): v1 moves bank money and never contains `Cash`, so its bytes are unchanged. v2 gives carried cash: both legs have `"Cash":true`, `Balance` is unchanged, and the profile replay refuses a leg that would take cash below 0. Property intents accept only bank pairs. `Profiles : IBankLedger` is in `Modules/Characters/Server/BankLedger.Profiles.Server.cs`. v3 is one business entry (`IBusinessLedger`): no pair, a `Business` record with 2–6 legs. Player legs are ordinary transfer legs that advance that profile one sequence, with `Delta` the bank change and `CashDelta` the cash change (a player's bank and cash legs merge into one step). Business account legs chain `Before → After` balances per account and replay from the intents alone; they never touch `drn_profiles`. `Outside` balances money entering or leaving the economy. Every leg commits with the one file. The same receipt with the same kind, business, actor and legs answers Repeated. `Profiles : IBusinessLedger` is in `Modules/Characters/Server/BusinessLedger.Profiles.Server.cs`, and the journal side is in `ProfileJournal.Business.Server.cs`. A player leg needs that player's ready profile. In `RecentActivity` a business leg is Version 7, its Kind is the `BusinessEntryKind`, its time comes from the entry and its Counterparty is 0. Repeated compares each player's net (bank + cash) delta, not its split, so a retry after a commit that changed the payer's cash still answers Repeated; a player with cash and bank legs of opposite signs is refused. v4 is a bank pair with `Fee` (the sender's leg debits amount + fee; the fee leaves the economy) and `Time` (unix seconds), both omitted when 0. The payment flow (`IssuePaymentQuote`/`CompletePayment`) calls Banking's `GameManager.BankTransferCheck` through the `PaymentBankCheck` hook (`Core/Server/GameManager.PaymentFees.Server.cs`) at quote and again at confirm, and writes v4 only while banking is on, so a v4 transfer row has its time and counts toward `BankDailyLimit`; one-balance servers keep writing v1.

Item drops (`Modules/Equipment/{Shared,Server}/GameManager.ItemDrops*`, `DrnItemDrop`): `GameManager.RequestItemDrop( request, product, quantity 1–8 )`, `RequestHeldWeaponDrop( request )` and `RequestItemPickup( dropId )` answer the caller with `ItemDropResult` / `ItemPickupResult` (`DrnItemDropRefusal`). A drop debits single units with profile rows v4 (receipts derived from the request); a pickup, or the return of a despawned drop to the dropper's ready session, credits all units in one profile row v8 (`ProfileJournal.Items.Server.cs`: position, product, prior holding, quantity 1–64, receipt and the drop id as `Reference`, digest-checked and rebuilt on replay). The pickup receipt derives from the drop id, so a drop is credited at most once. Module switch `ItemDrops` (on when absent); per-item blocks reuse the Discard action, the non-discardable list and the player's discard lock.

Save format and pre-upgrade backup (H1-09, `Core/Server/DataFormatGuard.Server.cs`, `DataFormatStartup.Server.cs`): `drn_format.json` stamps the data folder's save format (`DataFormatGuard.CurrentFormat`, now 1). On a dedicated host, before the scene loads (`ISceneStartup.OnHostPreInitialize`), an unstamped or older folder is copied once to `drn_backups/pre-upgrade-f<from>-f<to>-<utc>/` with an Ops manifest and checked, then stamped. A fresh folder is only stamped. A newer or damaged stamp, or a failed backup, blocks every journal and revision write and closes the server. **Bump `CurrentFormat` in any release whose code writes data the previous release cannot read, or migrates a file on load**, so each such upgrade leaves a backup.

Processing (P-11, `Modules/Production`): server owners list `DrnRecipe`s (id, station kind, 1–4 inputs, output and units, 1–3600 s, optional jobs) through the `GameManager.ReadProcessingRecipes` hook (Settings). Use on a `DrnProcessingStation` sends `GameManager.RequestProcessStation( request, stationObjectId )`, answered through `ProcessStationOpened` (reason, kind, every recipe of that kind including job-gated ones, and the running process with seconds left). A player near a station of the recipe's kind calls `GameManager.RequestProcessStart( request, recipeId, stationObjectId )` or `RequestProcessCancel( request )`; the host answers the caller only through `GameManager.ProcessUpdate` (request, `DrnProcessStage` Refused/Started/Finished/Refunded, `DrnProcessRefusal`, recipe id, output, units, seconds left). One process per player; free (unequipped) units only; staying within 250 units of the station until done; leaving, dying, the station going or cancelling refunds; an open process with no running job (restart, disconnect) is refunded on the next ready session (`Recovered`, request empty). Module switch `Processing` (on when absent).

One writer per data folder (H1-08, `Core/Server/DrnWriterLock.Server.cs`): the dedicated server writes `drn_writer.lock` (instance id and time) before its first journal or revision write and renews it every 5 s. A second server that finds a claim younger than 20 s under another id refuses every journal and revision write. A crashed server's claim goes stale by itself.

### World objects are not saved

DarkRP Next never saves or reloads the world. Spawned props, chips, vehicles in the world and dropped world pickups end with the server process (dropped items are still owed to their account, and garage cars stay in the garage). Sandbox's Save menu is hidden (`DrnSpawnRouter` hides the Q menu's left half). Within one run, `BuildLedger` gives a leaver's objects to the host and returns them by account; it takes in their other owned objects, an occupied car included, when they leave.

Before anything saves the world, the save must carry each object's owner as an account id (SteamID64) that the host writes and never takes from a client. `Ownable` holds only a connection id, which means nothing after a restart, and `BuildLedger`'s records live in memory. A load would have to rebuild those records, keep each object held by the host until its account joins, count it against that account's limits and cleanup, and accept older saves that carry no account.

## Editor dev session

Server role. [DrnDevSession](../Code/Roleplay/Core/Shared/DrnDevSession.cs) lets UI be seen in editor play mode without a dedicated server. Type `rp_dev_session 1` in the editor console before pressing Play, on any scene (for example `minimal`). No special scene is needed. When play starts, the session opens a private, hidden, single-player network session (through Platform's `DrnHostLobby` lobby hook), because only a dedicated host creates a lobby by itself. The engine then admits the editor's own connection, and `GameManager` creates its `PlayerData` and spawns its player through the normal `OnActive` join path. Setting the switch after Play has started has no effect until the next Play. `DrnDevSession.Active` is true only when `rp_dev_session` is on, `Application.IsEditor`, the process is not a dedicated server and it is the host. In a build compiled with SERVER it is the constant `false`.

| Entry point | Side | Result |
| --- | --- | --- |
| `DrnDevSession.Active` | Both | bool. Read it to relax client gates that require a joined, non-host connection. It never changes anything on a dedicated server. |
| `DrnDevSession.Enabled` | Both | The `rp_dev_session` console variable. Not saved. It does nothing outside the editor. |

Why a stand-in: the editor build is compiled without SERVER, so no `*.Server.cs` code exists there. Profiles, storage, payments and `HandleLayout` are not present. Defining SERVER would remove every `#if !SERVER` client block from the editor instead. So when the session is active, [GameManager.DevSession](../Code/Roleplay/Core/Shared/GameManager.DevSession.cs) answers the host's own `LayoutRequest`, `BrowseInventoryRange`, `ReadEquipment`, `RequestEquip` and `RequestUnequip` from a throwaway profile held in memory. It replies through the normal reply RPCs, wire codecs and client events (`LayoutAvailabilityReply`, `InventoryBrowseReply`, `EquipmentReply`). Once per local pawn it also sends the ordered job title (Citizen) and wallet notice (wallet 2500, salary 150 every 300 s). Only the editor's own connection is answered.

The test profile has 5 apples, 2 large waters, 3 bread, a notebook, 2 medkits, a test vest (`dev.vest`, armor 50) and a test mask (`dev.mask`, 40% less explosion damage). Bar 1 starts with the held weapons and bar 2 with the food and gear. Using food takes one unit. Equipping the vest sets the pawn's armor. Edits, uses and equips change only memory and are lost when play stops. Nothing reads or writes `drn_layouts`, `drn_equipment`, profiles or journals. Needs, salary payments and server validation are not simulated. Test server rules on a dedicated host.

F4 jobs, shop and payments are answered too, as private replies in the host's own text layout and through the same structured replies:

| F4 flow | Calls answered | Dev behaviour |
| --- | --- | --- |
| Jobs ([DevSession.Jobs](../Code/Roleplay/Core/Shared/GameManager.DevSession.Jobs.cs)) | `JobActions.TryRequestPage`, `RequestJob( "" \| page \| id )`, `ApplyJobLocalized`, `RoleplayCommand( "citizen" \| "status" )` | Five test jobs (`dev.medic`, `dev.mechanic`, `dev.chef`, `dev.guard`, `dev.taxi`), four per page. Joining or leaving pushes the ordered job title, wallet and salary, `PlayerData` public job and `LocalJobRevision`. Other `rp` actions answer that the dev session does not cover them. |
| Shop ([DevSession.Shop](../Code/Roleplay/Core/Shared/GameManager.DevSession.Shop.cs)) | `BrowseShop`, `BrowseFeaturedShop`, `SearchShop`, `SearchShopBudget`, `BrowseShopBudget`, `FindSellers`, `RequestShopReview` → `ShopReviewReply`, `QuotePurchase`, `ConfirmPurchase`, `CancelShopReview` | Seven test listings (the test profile's items, with prices and stock limits). A quote is single use for 30 s. Confirming takes the wallet and adds one unit to the inventory. There are no vendors. |
| Payments ([DevSession.Payments](../Code/Roleplay/Core/Shared/GameManager.DevSession.Payments.cs)) | `RequestPaymentReview` → `PaymentReviewReply`, `QuotePayment`, `ConfirmPayment`, `CancelPaymentReview` | The only recipient is the stand-in Steam ID `GameManager.DevPaymentRecipient` (1000000000000001), because the editor session has one player. A quote is single use for 30 s. Confirming takes the wallet. |

The shared RPC files call these handlers only through `partial void` hooks declared under `#if !SERVER` (`DevJobRequestHook`, `DevRoleplayRequest`, `DevShopRequest`, `DevPurchase…Request`, `DevPayment…Request`). A build without the DevSession files, such as a ServerTests project, compiles the calls away. Each handler reads `Rpc.Caller` and answers only the editor's own connection while the session is active.

Downtown openings (Downtown role): on `thieves.rpdowntown3t` the editor host spawns the same doors, windows and Keys as a dedicated host. The Downtown host code is compiled on both sides and runs only when `DowntownHost.Active` (`Application.IsDedicatedServer || DrnDevSession.Active`; in a SERVER build just `IsDedicatedServer`). A door use runs the host's slot, revision and aim checks; the dedicated host also validates the caller's profile and session in `DowntownDoorUse.Server.cs`, while the dev stand-in `DowntownDoorUse.DevSession.cs` accepts only the editor's own connection and pawn. Doors in a downtown building (`DowntownBuildings`, groups `downtown.bldg_*` in `Assets/darkrp/property/downtown/*.drnprop`) carry a `PropertyDoorMarker` (`downtown-<opening>`); the overlay calls `DrnPropertyDoors.RequestRefresh` after install and removal. Such a door can be locked with Keys (primary locks, secondary unlocks) only by a caller with `canLock`, and opens while locked only for `canUse`; a vacant or unbound building's doors never stay locked. Other downtown doors stay public (Keys open and close them). In the dev session use `rp_dev_property_own downtown.bldg_013 1`.

When the session is off, every path is unchanged. The host still ignores its own private replies, and the dedicated build has no dev code at all. `DrnBagPage` (moved to Loadouts/Shared) and `DrnShortcutStock.Project` are now compiled on both sides, because the stand-in reuses them.

## Public job per player

Server role. Every player's current job is visible to everyone through [PlayerData](../Code/Roleplay/Modules/Jobs/Shared/PlayerData.PublicJob.cs), so the scoreboard and other UI can group players by job.

| Entry point | Side | Result |
| --- | --- | --- |
| `PlayerData.PublicJobId` | Both, synced from the host | Canonical job ID: `drn.citizen`, `drn.courier` or an approved addon job ID. Empty means unknown. |
| `PlayerData.PublicJobTitle`, `PublicJobTitleFrench` | Both, synced from the host | English and French labels, the same text the owner receives as their private title. |
| `PlayerData.PublicJobLabel` | Both | The label for the current language, falling back to English. Read it with `PlayerData.For( connection )`. |

The host sets these values only after it has validated and delivered the owner's private job title, on spawn and on every job change. When no title can be delivered (jobs disabled, an unapproved addon job, no live pawn), it clears all three, so a stale job is never shown. The private `LocalJobTitle` path and salary ordering are unchanged. Staff roles stay private. In the editor dev session the local player shows as Citizen.

## Property door owner summary

Server role. Every authored property door carries a read-only summary on its [PropertyDoorInteraction](../Code/Roleplay/Modules/Property/Shared/PropertyDoorInteraction.Status.cs), and every fitted Downtown property door on its [DrnPropertyDoorStatus](../Code/Roleplay/Core/Shared/DrnPropertyDoorStatus.cs), so the HUD can show who holds a door while a player looks at it, with no request. The dedicated host refreshes it once a second ([PropertyDoorStatus](../Code/Roleplay/Modules/Property/Server/PropertyDoorStatus.Server.cs)) from the same title journal that authorizes use and lock, and writes only changed values. Clients only read. The summary grants nothing: use, lock, purchase and grants are still checked by the host on each request.

| Entry point | Side | Result |
| --- | --- | --- |
| `PropertyDoorInteraction.Ownership` | Both, synced from the host | `PropertyDoorOwnership`: `Unknown` (property disabled, door not bound, or no title record yet), `ForSale`, `Owned` or `City`. |
| `PropertyDoorInteraction.OwnerName` | Both, synced from the host | Display name of the owner while they are online. Empty when offline or not `Owned`. Co-owners are not listed. |
| `PropertyDoorInteraction.OwnerSteamId` | Both, synced from the host | The online owner's Steam ID, else 0. Compare with `Connection.Local.SteamId` to list your own doors. Offline owners are never identified. |
| `PropertyDoorInteraction.PropertyTitle` | Both, synced from the host | English property group title, or empty. |
| `PropertyDoorInteraction.Price` | Both, synced from the host | Listed price while `ForSale`, otherwise 0. 0 while for sale means no price is listed. |
| `PropertyDoorInteraction.Locked` | Both, synced from the host | The door's lock state. |
| `DrnPropertyDoorStatus` | Both, synced from the host | The same six values for a fitted Downtown door, plus `GroupId`. It has no Use or lock of its own; `DowntownDoor` keeps those. |
| `DrnPropertyDoors.TryGetSummary( door, out var summary )` (internal) | Both | bool and a `DrnPropertySummary` with `GameObject`, `DoorKey`, `GroupId` and the values above, whichever component the door has. `GroupId` is empty for a `PropertyDoorInteraction` door. |
| `DrnPropertyDoors.Summaries( scene )` (internal) | Both | `IReadOnlyList<DrnPropertySummary>` of the scene's property doors. Empty when two doors share a key or one object has two markers. |

Game code should read a door with `TryGetSummary`. Addons can only reach the public components, so check the aimed object for `PropertyDoorInteraction`, then `DrnPropertyDoorStatus`. Values are up to one second old. A new door starts as `Unknown` until the first refresh. Editor play has no title journal: the components stay `Unknown` there, while `TryGetSummary` and `Summaries` answer from the dev session's own prices and ownership.

## Structured M-menu listings

Server role. Read-only pages for the M-menu Jobs and Shop pages, so they don't parse private text replies. Each request takes a fresh nonempty token; only the reply to the latest token and page is raised. The host applies the usual 0.25 s request pacing and answers only the caller. Nothing is reserved: applying and buying still go through `RequestJob` and the purchase quote and confirm calls, which the host checks as before. Row fields are tab-separated, rows are LF-separated, and tabs or line breaks inside a value become spaces.

| Entry point | Reply | Row |
| --- | --- | --- |
| `GameManager.ReadJobListing( int page, Guid token )` | `JobListingReply( token, page, hasNext, payload )`, 8 rows a page | `id`, `name`, `occupied`, `seats` (0 = unlimited), gross `salary` per interval (0 = none configured), `description` (may be empty). `drn.citizen` comes first, then `drn.courier` when enabled, then approved addon jobs. |
| `GameManager.ReadLawPage( int page, Guid token )` | `LawPageReply( token, page, hasNext, payload )`, 6 rows a page | `number` (1-based, enactment order), `id`, law `text`. Empty when laws are disabled or none are active. |
| `GameManager.ReadCitySummary( Guid token )` | `CitySummaryReply( token, CitySummary )` | Not rows: `VotingEnabled`, `LawEnabled`, `Representative` (office holder's name while online, else empty), `Phase` (`CityElectionPhase`: None, Nominations, Voting, Term) with `PhaseSecondsLeft`, the open advisory `PollQuestion` (not the election) with `PollSecondsLeft`, and `ActiveLaws`. |
| `GameManager.ReadShopListing( string term, int page, Guid token )` | `ShopListingReply( token, page, hasNext, payload )`, 12 rows a page | `id`, `name`, unit `cost`, `limit` per account, units `owned` by the caller, `category` (`featured` for the featured shelf, else empty). An empty term lists everything; otherwise it must be a valid inventory search phrase. |

After a confirmation, the host also raises `PurchaseResultReply( code, completed, message )` after `ConfirmPurchase` or `PaymentResultReply( code, completed, message )` after `ConfirmPayment`, for the confirming player only. `code` is the confirmed quote code, `completed` says whether money moved, and `message` is the same short English text sent as the private reply (the receipt line, or the refusal reason). A confirmation the host drops without replying (pacing, profile not ready) raises nothing, so time out the waiting state.

An empty payload means no rows or no answer (feature disabled, page past the end, no match). Read your current job from `PlayerData.For( Connection.Local ).PublicJobId`. The editor dev session answers both from its test catalogues.

## Property purchase and release

Server role. Built 2026-12-18 as option C (one debit row, one title row, matched by ID) protected by option A's host checkpoint. Host: [GameManager.PropertyMarket.Server.cs](../Code/Roleplay/Core/Server/GameManager.PropertyMarket.Server.cs). Calls: [GameManager.PropertyMarket.cs](../Code/Roleplay/Modules/Property/Shared/GameManager.PropertyMarket.cs).

**Player calls.** Client statics on `GameManager`. Each host RPC validates `Rpc.Caller` (ready profile, live pawn, exact aim at the door within 110 units, 0.25 s pacing) and answers only the caller. Codes are single use and last 30 s.

| Call | Reply event | Host behaviour |
| --- | --- | --- |
| `RequestPropertyQuote( Guid token )` | `PropertyQuoteReply( token, code, price, title, reason )` | Prices the aimed vacant door. Holds nothing. `code` is empty unless `reason` is `None`. |
| `ConfirmPropertyPurchase( Guid code )` | `PropertyPurchaseResult( code, completed, reason )` | Debit, then title. `completed` means the caller owns it and paid once. |
| `RequestPropertyRelease( Guid token )` | `PropertyReleaseReply( token, code, refund, title, reason )` | Aimed door the caller owns. Quotes the refund. |
| `ConfirmPropertyRelease( Guid code )` | `PropertyReleaseResult( code, completed, refund, reason )` | Title row, then credit. `completed` with `Pending` means the title is released and the refund is credited automatically later. |

`PropertyMarketReason`: `None`, `NotForSale`, `Owned`, `NoPrice`, `Funds`, `Unavailable`, `Disabled`, `Stale`, `Pending`, `NotOwner`, `Limit`.
- `Stale`: a used, expired or replaced code; the door, price, title revision or profile changed; or the player stopped aiming.
- `Unavailable`: also returned while purchases are paused (below).
- `Pending`: money moved but the host could not finish. Repair settles it once.

**Purchase.**
1. `TakePropertyQuote` consumes the quote and holds the vacancy.
2. `Profiles.DebitProperty` writes one profile debit row (version 3), keyed by the quote's transaction ID.
3. `CommitAcquisition` writes one title acquisition row (version 2) carrying the same ID, after rechecking aim, profile and `MaxProperties`.
4. If no title was written, the buyer is refunded at once. The refund receipt is `PropertyRefundReceipt( transactionId )`, which is deterministic, so a refund can never be paid twice.

Two buyers can't both pay. The vacancy hold is per title. A later confirm sees a new title revision and gets `Stale` before any money moves.

**Release.**
1. `PropertyJournal.Release` writes one title row (version 4): owner to vacant, grants cleared. The row carries a new release ID, the seller and the refund owed.
2. The refund is credited with the release ID as the receipt.

Refund = `PropertyRefundPercent` (Settings, 0–100, default 0) of the price in the owner's own purchase debit, rounded down. A title the owner was given or transferred refunds 0. With 0 no credit is written.

**Startup and repair.** Runs once a second from `PropertyDoorStatus` until it succeeds, and again after any uncertain write. Purchases and releases answer `Unavailable` until it succeeds.
- **Checkpoint.** `drn_property/checkpoint/` holds append-only numbered rows: title row count, last row's SHA256 digest, and whether staff attested it. The host writes one after every title append. At startup the title journal must still hold the checkpointed digest at the checkpointed row. Extra rows are fine (a crash before the next checkpoint). A shorter or rewritten journal is not.
- **On a mismatch.** Purchases and releases stay off, and the server logs a warning naming the rows. After checking the data, staff run `rp_property_attest` on the server console: it records the current tip as attested and reopens.
- **No checkpoint yet.** The first run starts one from the current titles.
- **Refunds.** Every profile property debit without a title acquisition of the same ID is refunded once, through the deterministic receipt.
- **Release credits.** Every release row owing a refund is credited once, under its release ID.
- **Offline accounts.** They are credited straight to the profile journal. An account that is busy or unreadable leaves the repair pending, and it retries every 5 s.

**Known limit.** The checkpoint is in the same data folder. Restoring the whole folder from an old backup restores a matching checkpoint, so it is not detected. The operator owns backups. It does catch the title journal alone being rolled back, cut short or replaced.

**Door bindings and runtime doors.** `PropertyBindings` matches active `PropertyDoorMarker`s to the map's groups at host start, on `rp_property_refresh`, and whenever a module calls `DrnPropertyDoors.RequestRefresh(scene)` (Downtown, after its doors install or are removed). An unknown marker key, a key on two markers or two markers on one object rejects the whole snapshot. A group missing a marker (a runtime door that could not install) is skipped and logged: it is neither usable as property nor for sale, and the rest of the map binds.

**Runtime door API** ([DrnPropertyDoors](../Code/Roleplay/Core/Shared/DrnPropertyDoors.cs), host only, both builds; the read-only summaries above also work on clients):
- `RequestRefresh(scene)`: rebind now.
- `TryGetDoorRights(scene, caller, doorObject, out canUse, out canLock)`: true for a bound door with a title; the outs are the caller's owner or co-owner rights. False means a public door.
- `TryGetOwner(scene, mapId, groupId, out owner)`: SteamID64, 0 when no player owns it; false when the group is unbound or untitled.
- In the editor dev session these answer from a stand-in: `rp_dev_property_own <groupId> 0|1` makes the editor pawn the owner.

**Upkeep** (every 5 s, [GameManager.PropertyUpkeep](../Code/Roleplay/Core/Server/GameManager.PropertyUpkeep.Server.cs)):
- A bound group with a configured price and no title row gets a vacant title, only while the market is verified against the checkpoint.
- The two ladder hatches on `thieves.rpdowntown3t` (`downtown.trade_manhole001` and `002`) are public and no longer for sale. Old title rows and price file entries for them still load, but are ignored and don't count toward `MaxProperties`.
- A business whose `Premises` is a bound group follows that title's owner through `Businesses.SetOwner`. This covers purchase, release and recovery.

**Old engine.** The multi-journal engine (`BeginPropertyPurchase`, `CommitHeldProperty`, `PropertyIntents`, `PropertyRecoveryLocks*`, `PropertySettlementRecovery`) stays in the tree, unused, with a note in `GameManager.PropertyPurchase.Server.cs`. Its funds journal mirrors every balance from an opening roster, and salary, shop and payments never update that mirror, so every hold after a buyer's first balance change is refused. It also needs an offline checkpoint the running host can't produce. The Inspection contract tests still exercise it.

**Editor dev session.** [GameManager.DevSession.Property.cs](../Code/Roleplay/Core/Shared/GameManager.DevSession.Property.cs) answers all four calls in memory, with a 50% refund and the same reason codes. On a map with property doors you aim at a door as on a real server, and prices follow the built-in Downtown list. Without any property doors it falls back to one "Dev test apartment" at $1,000 that needs no aiming.

**Tests (QA).**
- Double confirm charges once.
- A stale quote charges nothing.
- Insufficient funds moves nothing.
- A crash between debit and title is refunded exactly once.
- A crash between release row and credit is credited exactly once.
- Two players buying the same property at once: one title, one charge.

## Worn body armor

Module [Equipment](../Code/Roleplay/Modules/Equipment). The vest a player wears is shown on their body to everyone. Setup and the five built-in vests: [Armor.md](Configuration/Armor.md).

| Owner and source | Availability | Example call | Result |
| --- | --- | --- | --- |
| [DrnWornArmor](../Code/Roleplay/Modules/Equipment/Shared/DrnWornArmor.cs) | Client and server, any player | `DrnWornArmor.LevelOf( pawn )` | `HG1`, `HG2`, `RF1`, `RF2`, `RF3`, or `""` when no armor is worn or it has no tier. |
| DrnWornArmor | Client and server, any player | `DrnWornArmor.MaxOf( pawn )` | Full armor points of the worn piece, 0 when none is worn. `Player.Armour` is what is left. |

- **Host.** `GameManager.AdvanceWornArmor` runs after equipment each frame and writes `PlayerData.WornArmor` (host-only sync) from the armor the equipment service has applied to the live pawn. No client request exists.
- **Client.** `DrnWornArmorView` puts the matching model from `Assets/models/drn/armor` on each body as a bone-merged child tagged `clothing`, so corpses and the character preview copy it. It never affects protection.
- **Editor dev session.** `rp_dev_armor 0-5` shows a level, `-1` follows the equipped test vest.

## Shop defaults without a price file

With no `darkrp/shop-prices.json`, the shop lists only the built-in food, drink and vests that are registered products (`ShopCatalog.BuiltInPrices`; food and drink match `Docs/Configuration/shop-prices.survival.json`): apple $5 (limit 20), bread $8 (10), sandwich $15 (10), burger $25 (5), water $5 (20), soda $8 (10), coffee $12 (10), and the five built-in vests at the prices in `Docs/Configuration/shop-prices.armor.json`. Every other product still needs operator approval. Any price file, even `{}`, replaces all defaults, so an operator removes the food by writing a file without it. `ShopStartup` picks the source at host startup and on `rp_shop_refresh`; `ShopCatalog.TryRefresh` still reads only the file.

## Window focus in the editor dev session

Use `DrnFocus.Has` (Core/Shared/DrnDevSession.cs) instead of `Application.IsFocused` in DarkRP Next code. It is the real window focus, except in the editor-only dev session (`DrnDevSession.Active`: editor, host, not dedicated, `rp_dev_session 1`), where editor checks run with the window unfocused by rule (CLAUDE.md, never give the editor focus). On a server, in a standalone game, and in the editor without the dev session, it equals `Application.IsFocused`, so no real player gains anything. It never grants anything on the host: every request is still validated there.

## Inventory drag and drop: request map

Server role, 2026-12-18. For the single drag-and-drop Inventory page. No new server calls were needed: each drop maps to an existing request. Every request is checked by the host:
- The caller's active session, ready profile and live pawn.
- The expected revision.
- Eligibility, including job, slot, ownership and tool policy.

The reply goes only to the caller, and the editor dev session answers the same operations.

| Drop | Call | Notes |
| --- | --- | --- |
| Item onto an equipment slot | `GameManager.RequestEquip( request, expectedEquipmentRevision, slot, product, unit )` | `unit` = `Guid.Empty` for the best available unit, or a stored unit ID. Reply: `EquipmentReply`. |
| Equipped slot onto the inventory | `GameManager.RequestUnequip( request, expectedEquipmentRevision, slot )` | The unit and its condition are stored. |
| Item onto a hotbar cell | `DrnLoadout.Send( "assign", cell, 0, key )` | `cell` = bar × 10 + column (0–29). `key` is `w:`, `i:`, `g:` or a tool key, as in `DrnLayout`. The same key elsewhere on that bar is cleared, so assigning moves it within the bar. |
| Hotbar cell onto another cell | `DrnLoadout.Send( "swap", from, to )` | One atomic revision. An empty `to` makes it a move. Both keys come from the same snapshot. |
| Hotbar cell off the bar | `DrnLoadout.Send( "clear", cell )` | |
| Switch bar | `DrnLoadout.Send( "select", bar )` | |

`DrnLoadout` keeps one request pending. Its outcome comes through `DrnLoadout.Presentation` and `LayoutAvailabilityReply`. A conflict (stale revision) or a timeout needs a fresh `DrnLoadout.Read()` before the next edit. Equipment edits use the last confirmed equipment revision from `EquipmentReply`.

## Player settings and controls

Client-only, per account. The server never reads these values. The full setting list, defaults and disabled behavior are in [Configuration/PlayerSettings.md](Configuration/PlayerSettings.md).

| Entry point | Use |
| --- | --- |
| [DrnSettingsCatalog.All](../Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.Model.cs) | Every player setting: id, group, kind, English label, default, choices, store, reload and disabled behavior. Linked rows (palette, HUD choices, hotbar display) are listed for the screen but edited through their own stores. |
| [DrnPlayerSettings.Effective, Flag, Percent, Chord](../Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.cs) | Read the value to use now (draft preview while the settings screen holds one, else saved). Include `DrnPlayerSettings.Revision` in BuildHash. |
| DrnPlayerSettings.Begin, Apply, Cancel, Refresh | Settings screen lifecycle. `Begin(attached)` returns a `DrnSettingsDraft` that is the live preview while `attached()` is true. `Apply` returns Saved, Unchanged, Conflict, ExternalChange or Unavailable and never writes over an outside change. |
| DrnSettingsDraft | `Value`, `Changed`, `Set`, `SetChord`, `Reset(group, id)`, `Undo`, `Discard`, `Conflicts(gameActions)`. Saved values stay in `Saved` until Apply. |
| [DrnControls.Pressed, Label, Labels, State, Explain](../Code/Roleplay/Configuration/Preferences/DrnControls.cs) | Runtime shortcuts. Use `Pressed(DrnControl.X)` instead of a fixed key string, and `Label`/`Labels` in prompt text instead of literal "F6". A control that is off, conflicts, is set to an F-key (console bind only: F1–F12 never reach game input) or has no keyboard returns false and an empty label. `Explain` gives the reason and, for F-keys, the console bind text. |
| DrnControls.AltHeld | The hotbar resolver checks this before ordinary number-key activation, so Alt+1 selects bar 1 and never uses slot 1. |
| DrnControls.GameActions, Conflicts | Player's s&box bindings on an exact chord, and the current conflict list (rechecked every second). |

## Startup, introduction and Q/C presentation

Owned by Addons. Files: `Code/Roleplay/Client/Interface/{Startup,Loading,Spawn}`.

- **Startup menu** (`DrnStartupHost` on `scenes/drn_startup.scene`): Browse servers, Getting started, Settings (`Game.Overlay.ShowSettingsModal`) and Controls (`Game.Overlay.ShowBinds`). A join that returns to the menu without a session shows a notice, unless the player pressed Cancel. `DrnStartupMenu.Bind( owns, DrnStartupView.Actions )` takes the action set; the old three-argument `Bind` still works. The optional last action `CanInteract` (`Func<bool>`, default always true) keeps the menu visible but not clickable while it answers false, for example under the platform's dock.
- **Joining view** (`DrnJoiningView`): stage from `LoadingScreen.Title`, server and map, `LoadingScreen.LoadFraction` when known (otherwise an indeterminate bar), rotating tips, and Cancel (`Networking.Disconnect`). It still yields to the engine loader as before.
- **Introduction** (`DrnIntro`, a `CityOverlay`): five short cards, shown once per computer after the local player spawns and nothing else is open (`DrnIntroLauncher`). Escape, Skip or Start playing close it and release the cursor. Reopen with `DrnIntro.Show()` (for Help) or the `rp_intro` console command. Preference: `drn.ui.intro.v1`.
- **Q menu** (Sandbox's own spawn menu, filtered since 41cb73c9): pages Props, Tools, Utilities and Circuit's, listed by [SpawnMenuTabs](../Code/UI/SpawnMenu/SpawnMenuTabs.cs) whose refused tabs our menu mount removes. There is no Entities page. An addon can hide a page with `DrnSpawnHooks.Filter` (kind `tab`, the page's class name), which affects navigation only. Models and builder pieces follow `DrnSpawnPolicy`, tools follow `DrnToolPolicy.Allows`, and the host checks both again on use. `DrnSpawnCatalogue`, `DrnSpawnShelf` and `DrnSpawnTile` no longer exist. `DrnSpawnRouter` no longer replaces the Q menu. It mounts the builder wheel, applies the interface scale, and sets up the C menu's object card and pick layer.
- **C object card** (`DrnObjectCard`): added inside the Sandbox `ContextMenuHost`, which keeps selection, multiselect, drag, pips and wiring. Actions are the `[ContextMenu]` providers' options for the target, so a new provider appears in the card automatically. The inherited inspector and tools panel are always hidden.

## Scoreboard route

[RosterShortcut](../Code/Roleplay/Client/Interface/Scoreboard/RosterShortcut.cs) is the only Score handler. Hold Score to show [DrnScoreboard](../Code/Roleplay/Client/Interface/Scoreboard/DrnScoreboard.razor); release closes it unless a click pinned it. The Settings control `DrnControl.ScoreboardToggle` (default O, read through `DrnControls.Pressed`) or `rp_roster` opens it pinned. Esc, Score or the toggle closes a pinned roster. Chat, build menus, inventory, city overlays and focus loss close it in the same frame, and the root is hidden before the screen is destroyed so mouse look returns at once. Any `Sandbox.UI.Scoreboard` still present in a scene is disabled. `RosterShortcut.Describe(scene)` stays a read-only description for the guide.

[DrnRosterModel](../Code/Roleplay/Client/Interface/Scoreboard/DrnRosterModel.cs) builds rows from live connections and groups them by public job. `DrnRosterJobs.For(connection)` is the single job lookup: it reads the host-synced `PlayerData.PublicJobLabel` (ordered by `PublicJobId`, Citizen then Courier, then others by name). Players with no public job appear under "Other players". Staff markers and staff actions use the replicated Sandbox `admin` permission. Kick and ban call the existing host RPCs, which recheck the caller. `rp_roster_preview <n>` adds sample rows in the editor only.

## World pickups

Module [WorldPickups](../Code/Roleplay/Modules/WorldPickups). It manages dropped cash and items on the host, configured in `darkrp/physics-safety.json` ([policy](Configuration/PhysicsSafety.md)); administrators apply edits with `rp_pickups_reload`. Prop ghosting, anti-push, anti-surf, anti-climb, throw limits, prop damage filtering, fixture protection and lag guards are no longer in DarkRP Next. They belong to the Buildkit Safeguard addon, which the game does not depend on. The former `DrnPhysicsSafety` and `DrnPropSafety` types no longer exist.

### Pickup API
- Implement [IDrnSafePickup](../Code/Roleplay/Modules/WorldPickups/Shared/DrnWorldPickups.cs) on a component of the pickup's root: `PickupKind` (only the same kind merges, such as `"cash"`), `TryAbsorb( other )` (move the other pickup's contents into this one and return true; the other is then destroyed without its expiry call) and `OnPickupExpired( reason )` (journal it). All three run on the host only.
- On the host, after `NetworkSpawn`, call `DrnWorldPickups.RegisterPickup( this )` (bool). The game keeps the pickup non-solid to players while touch triggers still fire, stops it hurting players, caps its speed, merges it, limits how many share an area and despawns old ones. `DrnWorldPickups.IsPickup( go )` works on every machine.
- A whole-map cleanup leaves pickups where they lie ([DrnPickupKeep](../Code/Roleplay/Modules/WorldPickups/Shared/DrnPickupKeep.cs)).
- `DrnWorldPickups.GhostTag` (`drn_ghost`) and `FixtureTag` (`drn_fixture`) are names kept for Safeguard. DarkRP Next still tags business NPCs, counters and shelves `drn_fixture`, but the tag alone protects nothing without Safeguard.

## Sandbox core layer

Sandbox is the inherited Facepunch gamemode that DarkRP Next runs on. It comes from the official repository, Facepunch/sbox-public, at one fixed commit named in `Tools/Sandbox/sandbox.lock`. It is fetched, never committed, and lands at Sandbox's own paths in `Code/`, `Editor/`, `Assets/` and `Localization/` (everything but `Code/Roleplay`). DarkRP Next changes it only through two small hooks (`Tools/Sandbox/hooks/`). Buildkit's eight tools (Access, Align, Blueprint, Circuit, Safeguard, Stack, Sign, Surface) and the turret are built in; the tools come at the Buildkit commit in `Tools/Sandbox/addons.lock`. No Workshop addons are loaded.

Sandbox and Roleplay compile into one assembly, and Roleplay extends Sandbox's partial types (`GameManager`, `Player`, `PlayerData`) in its own files. A partial type can't span assemblies, so Sandbox is vendored in place rather than referenced as a package.

Sandbox's asset files are in no package or bundle of ours. The published package references `facepunch.sandbox` (only that copy of the project file), a dedicated server mounts the installed content ([DrnSandboxContent](../Code/Roleplay/Modules/Hosting/DrnSandboxContent.Server.cs)) and reads its own models and sounds from `.sbox/cloud` (`Tools/Ops/Get-SandboxAssets.ps1`), which is never sent. A server with Sandbox's own code beside ours closes itself ([DrnPackageServerStop](../Code/Roleplay/Modules/Hosting/DrnPackageServerStop.cs)). Sending the files from the server is the fallback (`-ServeSandboxFiles`, `-Into Assets`).

### Changing behaviour without editing Sandbox

Use the upstream extension points from `Code/Roleplay`:
- `Global.ISpawnEvents`: `OnSpawn` can cancel, `OnPostSpawn` runs after.
- `IToolActionEvents`: `OnToolAction` can cancel, `OnPostToolAction` runs after.
- `IToolgunEvent.OnToolgunSelect`, `IPhysgunEvent` (`AllowsGrab`), `ICarryEvent`.
- `Global.IConnectionEvents`, `Global.IPlayerEvents`, `IAdminEvents`, `ICleanupEvents`, `Global.ISaveEvents`.
- `Permissions.Has/Allows`.
- The convars `sandbox.allow.builder`, `sandbox.limit.*` and `sandbox.ownership.checks`.
- `[ContextMenu]` providers.
- Our own components and UI in our scenes.
- Two small hooks in Sandbox (`Tools/Sandbox/hooks/`), only where the points above can't do it. Access: `Ownable.HasAccess` passes the calling method's name to one delegate of ours, which answers yes, no or "Sandbox decides". Spawning: `ISpawner.Create` asks one delegate of ours before anything loads.

Sandbox UI and tools that players must not reach are blocked or unmounted from our side (HUD, UI Spawn, Protection's tool policy), never by editing the Sandbox file. If something can't be done this way, ask MAIN for a new hook.

### Fetching and checking

`Tools/Sandbox/Setup.ps1` fetches Sandbox and Buildkit's tools at the commits in `sandbox.lock` and `addons.lock` and applies our hooks. `Tools/Sandbox/Check.ps1` (run by PreReport) refuses any other change to a fetched file. No script moves a commit by itself: a chat moves it on purpose, compiles and reruns what it touches.

## Bank and ATMs

Banking role, 2026-12-18. Module [Banking](../Code/Roleplay/Modules/Banking). Behaviour and settings: [Banking.md](Configuration/Banking.md). Two balances per profile: **bank** is the existing journaled `Profile.Balance`, and **cash** is `Profile.Cash`, a second running total that only version 5 journal rows change (Server, `Core/Server/Accounts/ProfileJournal.Cash.Server.cs`). Old accounts replay to their balance as bank and 0 cash, and no row is rewritten.

### Ledger contract (Server implements, Banking calls)
`IBankLedger` in `Modules/Banking/Server/BankLedger.Server.cs`, implemented on `Profiles`. Banking reaches it through `(object)profiles as IBankLedger` (live since 45f3b21; if a build ever lacks it, every money action answers `Unavailable` and the HUD falls back to the single wallet). Business money goes through `IBusinessLedger` on the same journal (transfer intent v3, Server 7c547a7).
| Member | Meaning |
|---|---|
| `int? Cash( Guid session )` | The ready session's carried cash, or null. |
| `BankPostResult PostCash( Guid session, Profile before, CashMove move )` | One cash row: `Opening`, `Deposit`, `Withdraw`, `DeathDrop` or `Pickup`. `before` must be the ready instance. `Applied`, `Repeated` (same receipt and content), `Refused` or `Unavailable`. An exception means the row may have committed, so the caller closes the profile (`ProfileUnavailable`). |
| `BankPostResult GiveCash( sender, senderBefore, recipient, recipientBefore, amount, receipt )` | Cash between two ready sessions, all or nothing. |
| `IReadOnlyList<MoneyActivity> RecentActivity( Guid session, int count )` | Newest first: kind, cash and bank deltas, counterparty and UTC time (0 when the row has none). |
| `CashMove` | `Kind, Amount, Fee, Receipt, Reference`, with `CashDelta`, `BankDelta`, `Valid` and `Fits( cash, bank )`. A deposit fee comes out of the amount; a withdrawal fee is charged on top. |

### Rules (pure, host)
`BankRules` (`Modules/Banking/Server/BankRules.Server.cs`) needs no scene: `Enabled`, `ParseAmount`, `InRange`, `Deposit`, `Withdraw`, `Transfer`, `Give`, `DeathDrop`, `SpentToday` (withdrawals plus transfers sent on the UTC day, fees not counted), `Kind`, `Rows`, `Resolve` (uncertain writes) and `BusinessKind` (a player's leg in a business entry, journal Version 7: money in is `Credit`, a buyer is `Purchase`, deposit, registration and fine are `BusinessPayment`, which is outside the daily limit). `CashDropClaim` (Shared) guards each pickup's single credit: `TryClaim`, `Release`, `TryAbsorb` and `TryExpire`.

### Components
- `DrnAtm` (Shared, `Component.IPressable`). One per configured site (`RpConfig.AtmSites`). The host spawns them (`GameManager.ReconcileAtms`, not saved) and respawns them when the list changes. Model `models/drn/atm/atm.vmdl` (Assets). `[Sync] Label`. `DrnAtm.In( scene )` and `DrnAtm.Find( scene, id )`. Press asks the host to open; it never opens the screen by itself.
- `DrnCashDrop` (Shared, `Component.IPressable`, `IDrnSafePickup` kind `"cash"`). `[Sync] Amount`. The host builds it with `Create` (so its id exists before the journal row names it), writes the `DeathDrop` row, then calls `Publish` (network spawn and `DrnWorldPickups.RegisterPickup`). World pickups merges, caps and despawns it; cash in a despawned drop is gone. Model: a placeholder green `models/dev/box.vmdl` until Assets supplies one.
- `DrnBankingSystem` (Server, `GameObjectSystem`): `Global.IPlayerEvents.OnPlayerDied` → `GameManager.BankingDied`, plus a per-frame `AdvanceBanking` (balance pushes every 0.25 s, ATM sites, cleanup).

### Client requests and replies (`GameManager`, `Modules/Banking/Shared/GameManager.Banking.cs`)
| Client call | Host check | Reply |
|---|---|---|
| `RequestAtmOpen( atm )` (from Use, or from Places & NPCs' bank teller, whose desk is a model-less `DrnAtm`) | ready, alive, banking on, within `AtmUseDistance` of that ATM and in line of sight (eye to `BankRules.AtmSightHeight`; the ATM's own root hierarchy, players, cash drops and ghosted props never block) | `AtmOpened( DrnAtmSnapshot )` (with `UseDistance`, so the screen can close itself), or `BankResultReply` with request = ATM id and action `Open` |
| `RequestAtmDeposit / RequestAtmWithdraw( atm, amount, request )` | as above, plus amount, `BankMaxPerTransaction`, `BankDailyLimit` (withdrawals), balance and fee | `BankResultReply( request, action, DrnBankRefusal, cash, bank )` |
| `RequestAtmActivity( atm, request )` | as above | `BankActivityReply( request, rows )`, at most 10 |
| `RequestAtmTransfer( atm, steamId, amount, request )` | as above, plus limits, then the existing `IssuePaymentQuote` | `PaymentReviewReply` / `PaymentReviewRefused`; confirm with `ConfirmPayment( code )` |
| `rp_givecash <amount>`, or `RequestGiveCash( amount, request, recipient )` (SteamID64, or 0 for the aimed player) | `FindGiveTarget`: that player, or the nearest one the giver faces, ready and live within `GiveCashDistance`. Clients preview with `LocalGiveTarget()` and `LocalGiveCandidates()` (default reach 128) | `BankResultReply` (`GiveCash`) plus a private reply to both players |
| `RequestCashPickup( drop )` (from Use) | alive, within 128 units, then claim, write and destroy | `BankResultReply` (`Pickup`) |
| (host push) | the profile instance, cash or mode changed | `LocalBankBalances` `(long? Cash, long? Bank)` and `BankBalancesChanged` |

The host paces requests at 0.25 s per connection. `DrnBankRefusal` lists every reason code, and `DrnBanking.Reason( code )` gives its English text. `DrnBanking.Fee` and `DrnBanking.Money` are for previews.

- **Opening cash:** once per admission, a ready profile at sequence 0 with no cash gets `StartingCash` through `PostCash( Opening )`, with the fixed receipt `GameManager.OpeningReceipt( account )`. A retry is `Repeated`, never a second grant.
- **Uncertain writes:** when a `DeathDrop` or `Pickup` write throws (it may have committed), the host keeps the drop hidden or claimed, closes the profile, and resends the same `CashMove` (same receipt) once that account is ready again. `BankRules.Resolve` maps the answer: `Applied`/`Repeated` finishes the action, `Refused` undoes it, anything else waits. Pending rows live in memory (at most `BankRules.MaxPendingCash`).
- **Payment flow helper:** `GameManager.BankTransferCheck( caller, amount, out fee )` (host) applies `BankMaxPerTransaction`, `BankDailyLimit` and `BankTransferFeePercent` (fee on top) to a bank transfer, and answers `None` with no fee on one-balance servers. For Server's `IssuePaymentQuote`/`CompletePayment` once the transfer intent carries a fee and a time.

### Editor dev session
`GameManager.Banking.Dev.cs` answers every request above from in-memory numbers: cash 350, bank = the dev wallet, deposit fee 0%, withdrawal fee 2%, 5,000 per transaction, a daily limit of 10,000, and the transfer and gift stand-in recipient `1000000000000001` (a gift to any other SteamID answers `NoRecipient`). `rp_dev_atm` places a test ATM in front of the player, and `rp_dev_cashdrop [amount]` drops test cash.

### Not yet done
- Live on the journal: `Profiles : IBankLedger` and the Shop taking cash first (45f3b21), cash `GiveCash` (6ca701e), the business ledger (7c547a7), and bank transfer intent v4 with `BankTransferFeePercent` and the daily limit, checked by `GameManager.BankTransferCheck` at quote and confirm, plus business activity through `BankRules.BusinessKind` (f8300e3).
- The payment review screen shows the amount only; the fee is in the console reply until `ReceivePaymentReview` carries it.
- The built-in ATM sites for `thieves.rpdowntown3t` wait for an editor check.

## Businesses and the city budget
Owned by Business: `Modules/Business/{Shared,Server}`, `Configuration/{BusinessPolicy,CityBudgetPolicy}.Server.cs`. The full design is in [Business-Plan.md](Business-Plan.md).

### Model
- **Records:** `BusinessRecord` (id, name, type, ledger account number, owner SteamID64 or 0 for the city, premises property group, markup, open, roles, members, revision). It is stored create-only at `drn_business/<id>/<revision>.json`. A newer revision that doesn't parse makes that business unavailable; it is never rolled back. `BusinessBook` ([BusinessBook.Server.cs](../Code/Roleplay/Modules/Business/Server/BusinessBook.Server.cs)) is pure: it holds the records, invites, duty, the staffing state and a 100-row in-memory log per business.
- **Roles:** rank 0 is the owner role and holds every `DrnBusinessPermission`. An actor may hire, fire, move and edit only roles and members of a lower rank, and only with the right permission. City-owned businesses that aren't stores (Hospital, EMS, Police, City Hall, city services) are headed by the elected Mayor (`GameManager.CityHead`). The Mayor may also appoint one head per department (not City Hall): a member holding the rank-0 role, stored on the record, kept across Mayors until dismissed (`Rp.CityOffice.Appoint/Dismiss`, served by `CityAppointments`). Only the Mayor sets the head role's wage; the Mayor is never paid a department wage, and nobody withdraws from or deposits into a city-owned account, and no player can own a Government department (`SetOwner` refuses `NotAllowedType`); city money moves only through the budget. `DrnBusinessPermission.Build` (1024) lets a role place and edit props of colleagues inside the business site (`BusinessInteriorAllows`, asked by Safeguard through `DrnSafeguardBridge.GroupAllows`); the rank-0 role always may. Stock is managed on or off duty; selling needs duty.
- **Money:** `IBusinessLedger` ([BusinessLedger.Server.cs](../Code/Roleplay/Modules/Business/Server/BusinessLedger.Server.cs)) posts one `BusinessEntry` at a time. An entry has 2–6 legs across business accounts, player bank or cash, and `Outside` (the wholesale sink or a grant source). The legs sum to 0. It is all-or-nothing and exactly-once by receipt. `BusinessAccounts.Treasury` = 1, and businesses are numbered from 1000. `Profiles` implements it (7c547a7): each entry is one atomic transfer intent v3 in `drn_transfers`, a player's cash and bank legs are one step, and business balances chain from intents alone. A post that throws may have committed; the host keeps that entry and resends it unchanged when the same receipt is retried, so the ledger answers Repeated. `BusinessPayouts` builds every entry; it is pure.
- **Split:** for a sale or service, the sales tax goes to the treasury, then the performer's role cut % of the rest goes to their bank (rounded down), and the remainder goes to the business. For an NPC sale, the base leaves the economy, the tax goes to the treasury, and the markup goes to the business (or the treasury when the city owns the store). The buyer pays cash first, then bank.
- **Pay tick:** every `PayIntervalSeconds` (0 follows the salary interval, 300 when there is none), aligned to the wall clock. City funding is paid first, then each business pays the wages of its on-duty members. A line or wage the account can't cover is skipped whole and logged, and the owner sees a warning. Receipts are fixed per tick (`fund/<tick>/<id>`, `wage/<tick>/<id>/<account>`), so a retry or a restart within the same tick answers Repeated. There is no back pay for ticks missed while the server was down.
- **City budget:** the Mayor's budget is stored at `drn_city_budget/<revision>.json` and applies only while that Mayor is in office. Otherwise `CityBudgetPolicy.DefaultLines` and `SalesTaxPercent` apply. A line targets a business id, or `group:<store|medical|service|government>` (shared evenly by that group's city-fundable businesses).

### Server API for other modules (`DarkRPNext.Businesses`, host only)
| Call | Returns | Notes |
|---|---|---|
| `Register( id, name, type, premises )` | `DrnBusinessRefusal` | Creates a business for a site if missing (Stores' sites, Server's clinics and depots). It keeps an existing record |
| `SetSite( id, position, radius = 0 )` | bool | Where staff go on duty and the City directory shows it. Radius 0 uses `DutyRadius` |
| `SetOwner( id, owner, ownerName )` / `ForPremises( group )` | refusal / id | Property calls this when a premises title is bought (owner) or released (0). Staff, invites and duty are cleared, and the markup is reset. When the owner changes, `DutyChanged` is raised for everyone who was on duty, after the change is saved; a refused or unchanged owner raises nothing |
| `HasPremisesAccess( actor, group )` | bool | Doors: true when the actor holds any role (owner, head, the Mayor for a city department, any member, on duty or not) at the business whose premises is that property group. Server uses it in door rights. |
| `Get( id )`, `TypeOf( id )`, `Staffing( id )`, `OnDutyCount( id )`, `IsOnDuty( actor, id )`, `Can( actor, id, permission )`, `NpcPrice( id, basePrice )`, `SalesTaxPercent`, `Fee( id, serviceId )`, `Services( id )`, `Balance( id )`, `Treasury` | snapshots | Read-only |
| `ChargeService( id, serviceId, performer, customer, receipt )` / `OfType( type )` | refusal / ids | Charge one service at the business's own fee (the caller never names the amount; `NotAllowedType` when the type has no such service; otherwise as `PayService`). `OfType` lists the ids of every business of a type, e.g. `medical.hospital`, for finding which one a job belongs to. |
| `CreditService( id, performer, amount, receipt )` / `JoinOpen( actor, id )` / `OpenRole( id )` | refusal / refusal / role id | `CreditService`: a service paid from outside (an NPC customer), split like `CreditSale`; the performer gets their cut only when on duty with Serve, and it is logged as Service. `JoinOpen`: the actor joins the type's `OpenRole` (mechanic, driver, courier) of a city-owned business without an invite, within seats and the membership cap (`NotAllowedType` once a player owns it). `OpenRole` names the joinable role, or null. |
| `BudgetChanged` (event, `DrnCityBudgetChange`) | host | Raised when the budget in force changes: a Mayor's edit, or a reset to the defaults. Not raised for history rebuilt at load. Government announces it in chat. |
| `PayFee( payer, amount, receipt, fromCash = false )` / `CreditFee( payerAccount, amount, receipt )` / `PayReward( player, amount, receipt )` / `RewardsCap` / `Donate( donor, businessId, amount, receipt, fromCash = false )` | refusal / refusal / refusal / int / refusal | `Donate`: a player gives to an open business account, or with an empty id the treasury, from bank or cash, as kind `Donation` (15); it shows in the business log and the treasury balance. `PayFee`: a city fee (permit) from the player's bank, or carried cash, to the treasury, as entry kind `Fee` (13). `CreditFee`: a fee Banking already took (ATM, transfer) is credited Outside → treasury as `Fee`, the payer as actor, no player leg. `PayReward`: the treasury pays a prize or event reward (kind `Reward`, 12) to a player's bank within today's cap: the `city.rewards` budget line (a daily cap the Mayor sets up to `RewardsDailyCapMax`), else `RewardsDailyCap`. `OverCap` past the cap, `NotEnoughFunds` when the treasury can't cover it. Today's spend is rebuilt from the ledger, so a restart keeps it. |
| `PaySale( id, seller, buyer, amount, receipt )` / `PayService( id, performer, customer, fee, receipt )` | refusal | The performer must be on duty with Sell / Serve. A null performer means the NPC fallback: no cut |
| `PayNpcSale( id, buyer, basePrice, price, receipt )` | refusal | Takes the buyer's money in the same entry |
| `CreditMarkup( id or null, amount, receipt )` | refusal | Markup already taken from the buyer by the shop journal: Outside → business, or the treasury |
| `PayWholesale( id, actor, amount, receipt )` | refusal | Stock permission, on duty. Business → Outside |
| `PayFine( payer, amount, issuer, receipt )` | refusal | Player bank → treasury (Law) |
| `DutyChanged` (id, account, on), `StaffingChanged` (id, staffing) | events | Jobs switches an on-duty member to their role's `JobId` and back to Citizen off duty (Server cad20c7), also when they were fired, quit or lost the role to a new owner. Changing role on duty raises no event: Server moves the member to the new role's job, or to Citizen when that role has none. Stores hands the counter to and from the NPC. Staffing goes Staff → Grace (`GraceSeconds`) → Npc |
| `SetDutyCheck( type, check )` | IDisposable | For example, EMS with a service vehicle may go on duty away from the site |

[StoreBusinessAdapter](../Code/Roleplay/Modules/Stores/Server/StoreBusinessAdapter.Server.cs) implements Stores' `IStoreBusiness` and binds once the records load. A store site id that is a valid id (downtown.gun1) is its business id. After the shop journal records payment, `CreditSale( id, seller, amount, receipt )` uses a separate settlement receipt to split the sale from Outside into tax, the seller's cut and the business share. `StoreSettlementReceipt` converts the v4 purchase GUID to a v8 settlement GUID with `bytes[7] ^= 0xC0` on `Guid.ToByteArray()`. Applying the same mask again recovers the purchase GUID for reconciliation. This mapping applies to new sales only. It does not rewrite earlier journal entries. Check `CanSell` (Sell, on duty, open, `Businesses.LedgerReady`) before charging the buyer; a seller who has since gone off duty or left gets no cut, but the sale is still credited. The adapter also implements `IStoreStaffBusiness` (CanSell, CanStock, CanPrice, CreditSale, PayWholesale). Dev toggles for other dev sessions: `GameManager.DevBusinessState` (Owner, Employee, OnDuty, Markup).

### Client API (`GameManager`, UI Commerce and UI City)
| Request | Answer |
|---|---|
| `RequestMyBusinesses()` (the host also pushes on change) | `LocalBusinesses` (`DrnMyBusiness`: id, role, owner, on duty, permissions), `LocalBusinessInvites`, `LocalBusinessesChanged` |
| `RequestBusinessOverview( id, request )` | `BusinessOverviewReply( request, DrnBusinessOverview, roles, staff )`. `Balance` and `SalesToday` are -1 without ViewAccount |
| `RequestBusinessLog( id, request )` | `BusinessLogReply( request, id, rows )`, newest first. Amounts are 0 without ViewAccount |
| `RequestBusinessDirectory( request )` | `BusinessDirectoryReply( request, rows )` (public: type, owner, staffing, open positions, position) |
| `RequestCityBudget( request )` | `CityBudgetReply( request, DrnCityBudget )` (public; `CanEdit` for the Mayor). Lines are funding (business id or `group:`), `city.rewards` (a daily cap) and public salaries `wage:<department>/<role>` (B-29: the wage per pay at a city department, bounded by `MaxSalary`; every department role is listed). Use `DrnBusinessRules.IsFundingLine`, `TryWageLine` and `DrnCityBudget.LineMax` (salary lines: `SalaryMax`) to tell them apart and bound them. |
| `RequestCityBudgetLog( request )` | `CityBudgetLogReply( request, IReadOnlyList<DrnCityBudgetChange> )` (public, newest first, at most 20: each Mayor change and each no-Mayor default reset with `MayorName ""`, `IsDefault true`; tax and changed lines before → after) |
| `RequestCityPay( request )` | `CityPayReply( request, IReadOnlyList<DrnCityPayRow> )` (public: every role of every city department, head role first, with wage, cut, seats, filled; on the head row `IsHead`, `Head`, `HeadName` name the appointed head or are empty) |
| `RequestBusinessServices( id, request )` | `BusinessServicesReply( request, id, IReadOnlyList<DrnBusinessServiceRow> )` (public: Id, Name, Fee, MinFee, MaxFee) |
| `RequestBusinessSetFee( id, serviceId, fee, request )` | `BusinessResultReply` (Prices; within MinFee..MaxFee) |
| `RequestCityAppoint( id, player, request )`, `RequestCityDismiss( id, request )` | `BusinessResultReply` (Mayor only, through `Rp.CityOffice`; not City Hall) |
| `RequestBusinessJoin( id, request )` | `BusinessResultReply` | Join a city-owned business's open role (action `Join` = 22). |
| `RequestBusinessOpenings( request )` / `RequestBusinessApply( id, role, request )` | `BusinessOpeningsReply` (`DrnBusinessOpeningRow`: business, role, wage, cut, free seats, `Joinable`, contact) / `BusinessResultReply` | Jobs page: every non-head role with free seats at an open business. `Joinable` rows are taken with `RequestBusinessJoin`; others are applied for (`RequestBusinessApply( id, role, request, note = "" )`, note up to 120 characters). An application is recorded and pending for a day (one per business, 5 pending per player, `Busy` within 60 s for the same role), and every online member who may hire into that role is told. |
| `RequestBusinessApplications( business, request )` / `RequestApplicationAnswer( application, accept, request )` / `RequestApplicationWithdraw( application, request )` | `BusinessApplicationsReply` (`DrnBusinessApplicationRow`: id, business, applicant, online, role, applied, note, `DrnApplicationState`) / `BusinessResultReply` | Job applications: empty business for the caller's own, else that business's for a member with Hire. Accept hires into the applied role through Invite then Accept (same seat, rank and cap checks); decline; the applicant withdraws. Kept in memory: pending applications end with a restart. |
| `RequestBusinessContracts( business, request )` / `RequestContractOffer( business, player, title, pay, minutes, request )` / `RequestContractAnswer( contract, accept, request )` / `RequestContractDone( contract, request )` / `RequestContractCancel( contract, request )` | `BusinessContractsReply` (`DrnBusinessContractRow`: id, business, contractor, title, pay, deadline, `DrnContractState`) / `BusinessResultReply` | Contracts (UI-Plan §26): a business offers an online player one paid job (title 1–60 characters, pay, 5 minutes to 7 days to accept). Offering needs Hire and Withdraw; the contractor accepts, declines or cancels; the business (Hire) marks it done, which pays business account → contractor bank as ledger kind `Contract` (14), receipt = contract id, exactly once (contractor online), or cancels it. Caps: 20 open per business, 5 per contractor. Read with an empty business for the caller's own. Kept in memory: open contracts end with a restart. |
| `RequestBusinessFoundOptions( request )` | `BusinessFoundOptionsReply` (`DrnBusinessFoundOptions`: Fee, Founded, Cap, Premises, PremisesName, Types) | What founding takes before RequestBusinessRegister: the registration fee, how many the player founded and may found, the owned building they are looking at that has no business yet ("" when none), and the foundable types (`DrnBusinessFoundType`: Id, Name, Group). |
| `RequestBusinessInvite / AnswerInvite / Fire / Quit / SetRole / EditRole / Duty / Settings / Withdraw / Deposit / Register`, `RequestCityBudgetChange( tax, lines, request )` | `BusinessResultReply( request, DrnBusinessAction, DrnBusinessRefusal, id )` |

`DrnBusinessText.Reason( refusal )` gives the English text for every reason code. The wire format is `DrnBusinessWire`: tab-separated rows, read strictly. Commands: `rp_business_duty <id> <on|off>`, `rp_business_accept <id>` and `rp_business_withdraw <id> <amount>`; admin: `rp_business_reload`, `rp_business_list` and `rp_business_setowner <id> <steamid|0>`. Founding (`RequestBusinessRegister( type, name )`) needs the founder to be aiming at a door of a building they own that isn't already a business. It pays `RegistrationFee` to the treasury with a fixed receipt per founder and building.

### Editor dev session
`GameManager.Business.Dev.cs` answers with a "Dev General Store" and the City Hospital. Use `rp_dev_business <owner|employee|duty|mayor|funded> <0|1>`. Stand-in members are `1000000000000001` (Test Employee) and `1000000000000002` (Test Nurse); you can invite only these two.

### Not yet done
- The business log keeps 100 rows per business in memory since the host started; older money history comes from the ledger (`IBusinessLedger.Recent` on the business account), so the log survives a restart (non-money rows such as hires do not).

## Stores: city stores, NPC handover, store sales

Stores role, 2026-12-18. Module: [Stores](../Code/Roleplay/Modules/Stores). Its [README](../Code/Roleplay/Modules/Stores/README.md) covers the file format, commands and what is still missing. Plan: [Business-Plan.md](Business-Plan.md), section 2.

| API | Side | Purpose |
|---|---|---|
| `DrnStoreSite` (component) | shared, host-spawned | One store counter. Synced `SiteId`, `Kind`, `Title`, `Mode`, `Markup`. Requests name it by `SiteKey` (the object id). |
| `DrnStoreUse` (component, `IPressable`) | shared | Use on a counter or clerk. Calls `GameManager.RequestStoreOpen(site)`. The prompt shows the store name and who serves it; it never shows prices. |
| `DrnStoreRules` | shared, pure | Prices (`Price`, `MarkupShare`; the markup rounds up, as `DrnBusinessRules.WithMarkup` does). Markup bounds 0–200 (Business's owner maximum is configurable), the city +25%, `StaffServeDistance` 600. The handover state machine `Next` for use without Business. Kind → item categories. Refusal text (`NoStaff`, `OutOfStock` added). Row `Pack`/`Unpack` with an optional sixth field, units in stock. |
| `DrnStoreShelf` (component, `IPressable`) | shared, host-spawned | A staffed store's shelf for one product. Synced `Site`, `ProductId`, `ProductName`, `Price`, `Stock`. The look-at prompt is the name, then "$price · n left"; never a floating label. Use opens the store. Tagged `drn_fixture`. |
| `IStoreStaffBusiness` (`StoreBusinessStaff.Current`) | host | Optional seam for staffed stores, implemented by Business's adapter: `CanSell`, `CanStock`, `CanPrice`, `CreditSale`, `CreditSaleOnce` (Credited / Retry / Refused), `PayWholesale`. |
| `StoreStock` | host | A store's stock book: write-once rows `drn_stores/<site>/<seq>.json` keyed by receipt (Restock, Sold, Price), replayed on load. |
| `GameManager.RequestStoreStock / RequestStoreRestock / RequestStorePrice` (business id) | client → host | Structured staff stock for the store screen and the business manager: `StoreStockReply(request, business, DrnStoreStockRow[])` (product, name, base, price, max, stock) and `StoreStaffResult(request, refusal, product)`. Business decides permission; no counter range. |
| `IStoreDirectSale` (`StoreBusinessStaff.DirectSale`) | host | Optional seam for sales that aren't Shop items (the car dealer): `NpcSale` → `Businesses.PayNpcSale`, `StaffSale` → `Businesses.PaySale`, one entry by receipt. A car store sells the store file's `CarPrices` into the buyer's garage through `GameManager.GrantVehicle` with the same receipt, after checking garage room. |
| `rp_store_stock / rp_store_restock / rp_store_price / rp_store_shelf / rp_store_unshelf` | host, store staff | Run a staffed store. Business decides Stock or Prices permission and on duty; the host checks range, price bounds, the business account and the stock book. |
| `GameManager.RequestStoreOpen / RequestStoreReview / ConfirmStorePurchase / CancelStoreReview` | client → host | Open a store, quote one unit (single-use code, 30 s), confirm, cancel. |
| `GameManager.StoreOpened / StoreRefused / StoreReviewReply / StorePurchaseResult` | client events | Private replies for the store screen (UI Commerce). |
| `IStoreBusiness`, `StoreBusiness.Bind` | host | The seam to Business: `Register`, `Owned`, `Markup`, `Staffing`, `CreditMarkup`. Until Business binds, every store is a city store and the markup is a sink. |
| `StoreSites` | host | Reads and writes `darkrp/stores/<map>.json` (sites with their shelves, grace, staff price cap, clerk prefab, counter model). |
| `rp_store_add / rp_store_remove / rp_store_list / rp_store_reload` | host, Admin | Staff site editing. |
| `rp_dev_store [kind]` | editor dev session | Place a test store. Owner, on duty and markup follow Business's `rp_dev_business` toggles (`GameManager.DevBusinessState`). |

An NPC sale uses the shop's approved listing (base price, holding limit), plus the site's markup:
1. It settles with `Accounts.TryPurchase`: one profile journal row, cash first then bank.
2. It publishes `PurchaseEvents` exactly as the Shop does.
3. It credits the markup through `IStoreBusiness.CreditMarkup`, using the settlement receipt derived from the buyer's purchase receipt. The money goes to the business account when the store is owned, or to the treasury when the city owns it. The base part leaves the economy.

Confirmation re-checks the buyer's profile and settings identity, the site's mode, markup and business, the shop approval and compiled registration, purchase admission rules and limits.

A staffed sale (staff on duty) lists only stocked products at the staff price (base to base + `StaffMaxMarkup`%). The nearest on-duty seller Business allows serves and is re-checked at confirmation. After `Accounts.TryPurchase`, the stock book records one unit sold under the buyer's purchase receipt. `CreditSaleOnce` posts tax, the seller's cut and the business share under one derived settlement receipt. Retryable failures reuse that settlement receipt every 10 s for up to 30 attempts including the initial credit, even if the seller leaves. Restock is paid with `PayWholesale` at the base price, then journaled by the same receipt.

## Places and NPC posts

Owned by Places & NPCs: `Modules/Npcs/{Shared,Server}`, `Docs/Places.md` (marker inventory, post file format, built-in posts). `DrnBusinessNpc` (Server, 30919ee) lives in `Modules/Npcs/Shared`.

| Member | Side | Contract |
|---|---|---|
| `DrnNpcPostsSystem` (GameObjectSystem) | host: dedicated, or editor dev session | Keeps one NPC (outfit prefab + `DrnBusinessNpc` + `DrnNpcPost`, tag `drn_npc_post`, NotSaved) at every post of the loaded map. Posts: `darkrp/npcs/<map>.json` on a dedicated host, else `DrnNpcPostRules.BuiltIn( map )`. Malformed file: no posts, logged. Respawns removed NPCs. |
| `DrnNpcPost` (component) | shared, host-spawned | Synced `PostId`, `Kind` (`DrnNpcPostKind`: Greeter 1, Teller 2, JobsClerk 3, GarageAttendant 4, Permits 6; 5 reserved for Services), `DisplayName`, `Business`. Use → `GameManager.RequestNpcPostOpen( GameObject.Id )`. `DeskAtm`: the teller's child `DrnAtm`. |
| `GameManager.RequestNpcPostOpen( post )` | client → host | Host checks caller's live pawn, reach (eye to NPC chest ≤ 160) and line of sight; replies privately. The client then opens City, Jobs or Garage (`DrnMenu.TryOpenPage`), City · Permits for permit desks (`DrnCityPage.OpenPermits`), or, for the teller, `RequestAtmOpen( desk )` (Banking re-checks). Events: `NpcPostOpened( postId, kind )`, `NpcPostRefused( DrnNpcPostRefusal )`. |
| `DrnBusinessNpc` (component, Modules/Npcs/Shared) | host | Stands at its post facing `Yaw`; the nearest living player in front within `GreetDistance` (180, 0 = off) becomes its look target and is greeted once per `RegreetSeconds` (90) with `Greeting` (null = role default, "" = silent, up to 96 characters), sent only to that player as the client event `DrnBusinessNpc.Greeted( npc, line )` for HUD to draw (never the engine subtitle panel); turns back to `Yaw` when they leave. Tagged `drn_fixture` (Physics Safety `ProtectFixtures`). |
| `DrnNpcLabels.For( go )` → `DrnNpcLabel?` (Name, Role); `RoleTitle( role )`; `NpcOf( go )` | client or host | What a player reads on any business NPC (Places, Stores, Services, Medical): Name from `DrnNpcPost.DisplayName`, `DrnServicePost.Title`, `DrnMedicalNpcUse.Title` or the store title, else the role title; Role is the role title or "" when it repeats Name. Null for non-NPCs. `DrnBusinessNpc.Role` is synced from the host. Scoreboard nameplates (B-34). |
| `DrnNpcPostRules` | pure | `BuiltIn`, `Parse( json, out error )`, `Page( kind )`, `InReach`, `ValidId`, names, hints, icons. Testable offline. |
| `DrnPlaces.Posts( scene )` → `DrnPlaceRow`; `DrnPlaces.Atms( scene )` → `DrnAtmPlace` | client or host | NPC posts standing now (id, name, kind, type, business id, staffed by "npc", position) and city ATMs (id, name, position; the teller desk left out) for the City directory; join posts with `BusinessDirectoryReply` by business id. |
| `rp_npcpost_here <kind> <area.name>` | client console | Prints a post line for `darkrp/npcs/<map>.json` at your feet, facing where you look (Places.md §4). Changes nothing. |

## City government

Owned by Government: `Modules/Law`, `Modules/Voting/{Server,Shared}`, `Modules/Custody`, `Api/Laws*`, `Docs/Laws.md` (full action table and settings), `Docs/Voting`, `Docs/Custody`. The budget itself is Business's (`Rp.CityOffice`, `RequestCityBudget*`); Government owns who the Mayor is (Voting's election → `CityHead`).

| Member | Side | Contract |
|---|---|---|
| `GameManager.RequestGovernmentStatus( request )` → `GovernmentStatusReply( request, DrnGovernmentStatus )` | client → host | Mayor and term, emergency (kind, reason, seconds), the reader's custody seconds and reason, `IsMayor`/`IsPolice`/`CanIssuePermits`, fine bounds, `DrnPermitRow` per permit (held, expiry, self-service now), last 8 `DrnCityAnnouncement`. Wire: `DrnGovernmentWire`. |
| `GameManager.RequestGovernmentAction( DrnGovernmentAction, targetConnectionId, text, number, amount, request )` → `GovernmentResultReply( request, action, DrnGovernmentRefusal, message )` | client → host | Announce, Declare/EndEmergency, Issue/Revoke/ApplyPermit, Fine, Arrest, Release, EnactLaw, RepealLaw, OpenPoll. Host resolves the actor from `Rpc.Caller`, checks Mayor / police or City Hall duty (business types from `darkrp/government.json`), range, cooldowns, policy and money. Text: `DrnGovernmentText`. |
| `Rp.Government.HasPermit( connection, id )` | host | Permit held now (gun store licence hook: `"gun"`). Saved in `drn_government/permits.json` (read once from the old `darkrp/government/permits.json`). |
| `Rp.Government.Emergency( scene )`, `CustodySecondsLeft( scene, account )`, `IsPoliceOnDuty( connection )` | host | Read-only; "no" off the host. |
| `DrnGovernmentSystem` | dedicated host | Twice a second: emergency expiry, permit pruning, automatic Mayor nominations (`AutoElection`), custody expiry, exits and keeping detained players in their cell. |
| Custody deputy rule | host | `CustodyParticipantsReady` accepts police on duty (no Moderation needed) besides staff with `drn.custody.*`. Arrests need Detention and Release `CustodyPointMarker`s on the map. |

## Medical: hospital and EMS

Owned by Medical: `Modules/Medical/{Shared,Server}`, `Configuration/MedicalPolicy.Server.cs` (`darkrp/medical.json`), `Docs/Configuration/Medical.md`. Fees are Business services (`Businesses.Fee`); money goes through `Businesses.PayService`. Full client API: `Modules/Medical/README.md`.

| Member | Side | Contract |
|---|---|---|
| `DrnMedicalSystem` (GameObjectSystem) | host: dedicated, or editor dev session | Routes Sandbox's `OnDied`, `OnPlayerRespawning`, `OnPlayerSpawned` and the frame tick to the flow. A downed player becomes a patient at their body; their normal respawn is cancelled for `HoldSeconds` (when EMS can be called) and while an EMS call is open, up to `ReviveWindowSeconds`. |
| `GameManager.MedicalRevivePending( connection )` | host | True while a paid revive is spawning this player at their body (OnPlayerRespawning sets `SpawnLocation`). Another listener must not move that spawn. |
| `GameManager.LocalDowned` / `MedicalDownedChanged` (`DrnDownedState`) | client | Death screen: hold end, window end, call state, responder, NPC ETA, call-out fee, `CanCall`. Requests: `RequestEmsCall`, `RequestEmsCancel`, `RequestMedicalGiveUp` (respawn now). The menu's Call EMS: `RequestEmsCall( request, patient = 0 )` while alive calls for the nearest downed player within `WitnessCallRange`. |
| `GameManager.LocalEmsCalls` / `EmsCallsChanged` (`DrnEmsCall`) | client | Pushed to on-duty EMS staff (Serve) only. `RequestEmsCalls`, `RequestEmsAccept( call, request )`, `RequestEmsRevive( call, request )` (in `ReviveRange` of the body; charges the EMS `callout` fee, paramedic's cut). Directions: `DrnMedicalRules.Directions`; no world markers. |
| `GameManager.LocalMedicalOffer` / `MedicalOfferChanged` (`DrnMedicalOffer`) | client | Care offered by staff. `RequestMedicalOffer( service, patient or 0, request )` (staff on duty: heal/treat at the hospital, revive at the hospital or EMS); `RequestMedicalOfferAnswer( offer, accept, request )`. The host re-checks duty, range, state and money on accept. |
| `GameManager.MedicalTreatmentOpened` (`DrnTreatmentSnapshot`) | client | Use on the NPC doctor (`DrnMedicalNpcUse`, spawned while the hospital's staffing is NPC) → treatment screen. `RequestNpcTreatment( npc, Heal|Treat, request )`: whole fee to the hospital. |
| `GameManager.MedicalResultReply( request, DrnMedicalAction, DrnMedicalRefusal, text )` | client | Every request's answer; `text` is plain English (`DrnMedicalText.Reason` or a detail). |
| `DrnMedicalRules`, `DrnMedicalWire`, `MedicalBook` | pure | `HealthAfter`, `ReviveHealth`, `InRange`, `Bearing`, `Directions`, `ServiceId`; wire pack/unpack (strict); the patient/call/offer state machine (`Died`, `Holds`, `Call`, `Accept`, `ResponderGone`, `Tick`, `Offer`, `TakeOffer`, `GiveUp`, `Respawned`). Testable offline. |
| `IMedicalBackend` | host | `Businesses` on the dedicated host (`MedicalBackend.Server.cs`); in memory in the editor dev session (`rp_dev_medical`). Registers a Business duty check so EMS goes on duty anywhere (`EmsDutyAnywhere`). |

## Services: garage, taxi company, courier company

Owned by Services: `Modules/Services/{Shared,Server,Client}`, `Configuration/ServicesPolicy.Server.cs`, [Configuration/Services.md](Configuration/Services.md). Plan: [Business-Plan.md](Business-Plan.md), section 3. The businesses are Business records (`drn.mechanic`, `drn.taxi`, `drn.courier` and founded ones of types `service.mechanic|taxi|courier`); every payment goes through Business with a receipt fixed per job.

| Member | Side | Contract |
|---|---|---|
| `DrnVehicleCondition` (component) | shared, host-added | Added by `DrnVehicleConditionSystem` to every Sandbox `FourWheelVehicle` (no Sandbox edit). Synced `Condition` and `Fuel` (0–100) and `Limping`. Host: impacts (`FourWheelVehicle.Impacted`) take condition; distance driven with the engine on takes fuel; broken (≤ `BrokenAt`) or empty caps `TopSpeed`/`BoostTopSpeed` at `LimpSpeed` and restores the owner's tuning after. `Repair()`, `Refuel()`, `SetGauges()` (host), `Of( go )`. `Tuning` is set from `darkrp/services.json`. HUD may show the gauges. |
| `DrnServicePost` (component, `IPressable`) | shared, host-spawned | Beside a service NPC (outfit prefab + `DrnBusinessNpc`, tag `drn_service`, NotSaved). Synced `Kind` (`DrnServicePostKind`: Mechanic, Dispatcher, Recipient; Office has no NPC), `Business`, `PostId`, `Title`. Look-at prompt: the name and "Repair or refuel" / "Courier runs" / "Hand over parcel". Use → `GameManager.RequestServiceUse( postId, request )`. |
| `DrnServiceRules` | shared, pure | `Fare`, `CourierPay`, `TopUpPrice` (pro rata to the missing gauge, at least $1, 0 when full), `ImpactDamage`, `FuelUsed`, `MinTravelSeconds`, `Limping`, `Work`. Testable offline. |
| `DrnServiceText`, `DrnServiceWire` | shared, pure | English refusal text; tab/newline wire for `DrnServicesState` (lists capped at 32 places, 16 calls, 16 jobs; control characters dropped). |
| `ServicePosts` | host | `drn_services/posts/<map>.json` posts (`ServicePostSpec`: Id, Kind, Business, Title, Address, Position, Yaw), read once from the old `darkrp/services/<map>.json` when the new file is missing. Kinds: mechanic, dispatcher, recipient, office, van (a parked company car, by the business type: service van, taxi or box truck; one of Vehicles' job cars; no NPC). The first non-recipient, non-van post of a business is its duty site (`Businesses.SetSite`). Mechanic NPC stands while the garage's staffing is Npc; the dispatcher always; a recipient only while a parcel is addressed to them. |
| `ServicesPolicy` / `ServicesConfig` | host | `darkrp/services.json`: switches, wear and fuel, ranges, timers, fare and courier pay rates and bounds. Whole file or nothing. |
| Job cars (`GameManager.SetJobCarBays( module, bays )`, [Vehicles](../Code/Roleplay/Modules/Vehicles/Shared/GameManager.JobCars.cs)) | host, internal | The one way to park a car for a job: Medical, Law and Services name their bays (business, prefab, place, tag, return time) and Vehicles spawns, guards and takes back the cars. Rules: [VehiclePrices.md](Configuration/VehiclePrices.md#job-cars). |
| Taxi duty check | host | `Businesses.SetDutyCheck( "service.taxi", … )`: a driver may go on duty anywhere while in a driver's seat, or beside one of the company's parked taxis (else at the office post). |

### Client API (`GameManager`, `Modules/Services/Shared/GameManager.Services.cs`)
| Member | Answer |
|---|---|
| `LocalServices` (`DrnServicesState`: `Places`, `MyCall`, `Driving`, `OpenCalls`, `MyRepair`, `Working`, `OpenRepairs`, `Parcel`), `LocalServicesChanged` | Pushed by the host on change; `RequestServices()` forces a push. Open calls and jobs are only sent to players on duty with Serve at a matching business. Positions are for the menu and map only. |
| `RequestTaxiCall( business or "", request )`, `RequestTaxiCancel`, `RequestTaxiAccept( call )`, `RequestFareStart`, `RequestFareEnd` | `ServiceResultReply( request, DrnServiceAction, DrnServiceRefusal, detail )`; FareEnd's detail is the fare ("$108"). The other party gets a result with a fresh request id. |
| `RequestRepair( business or "", "repair" or "refuel", request )`, `RequestRepairCancel`, `RequestRepairAccept( job )`, `RequestRepairDo` | Same. With no mechanic on duty the NPC answers at once at the type's base fee (detail "$n"). |
| `RequestCourierTake( business or "", request )`, `RequestCourierCancel`, `RequestCourierHandOver( request )`, `RequestShipmentCollect( request )`, `RequestServiceUse( post, request )` | Same. Deliver is Use on the recipient NPC or Hand over where you stand; a shipment is handed over within HandoverRange of the store door. Collect: store staff on duty carry their store's shipment unpaid. |
| `DarkRPNext.Services.PostShipment( id, storeBusiness, siteId, storeTitle, door, unitsText )` → bool, `CanPostShipment( store, site )` → bool, `ShippingFee( units )` → int? (null also when the map has no courier depot), `ShipmentArrived` (Action<Guid, string, Connection>), `PendingShipments( store )` | host | Stores' wholesale restock as a courier job (U4-09). False or null: restock at once, no fee. Saved in `drn_services/shipments/<map>.json`; couriers take shipments before random parcels and are credited the fee; `ShipmentArrived` fires once per id on handover (courier null when store staff carried it). |
| `ServiceDeskOpened` (`DrnServiceDesk`: Npc, Post, Kind, Business, Title, Vehicle, Condition, Fuel, RepairPrice, RefuelPrice (-1 not offered, 0 not needed), Staffing, OnDuty, PayMin, PayMax) | Sent by the host when Use on a mechanic or dispatcher NPC passes the reach and sight check. `DrnServiceDeskMount` opens `DrnServiceDeskOverlay` (a `CityOverlay` with Theme's sheet); its buttons are the requests above. |

Host checks for every action: live pawn; the service and business on and open; on duty with Serve (`Businesses.IsOnDuty`/`Can`) for drivers, mechanics and couriers; ranges (`GarageRange`, `WorkRange`, `StartRange`, `RideRange`, `DepotRange`, `HandoverRange`, 200 to Use a post); the customer's own or driven vehicle; one call, job or parcel per player; no serving yourself; a parcel not before distance ÷ `MaxCourierSpeed`; the taxi meter counts only while the customer rides within `RideRange` of the driver at a believable speed. Money: fares and repairs `Businesses.PayService( id, performer, customer, amount, receipt )` (a performer no longer on duty gets no cut; the NPC mechanic is performer null at the type's base fee); deliveries `Businesses.CreditService` (NPC recipients, pay from config). Unavailable keeps the job so it can be retried with the same receipt.

Commands: players `rp_services`, `rp_taxi_call|cancel|accept`, `rp_fare_start|end`, `rp_repair`, `rp_refuel`, `rp_repair_cancel|accept|do`, `rp_courier_take|drop`; admins `rp_services_place|remove|list|reload`. Editor dev session: `rp_dev_services driver|mechanic|courier|busy|empty|npcs 0|1`, `rp_dev_vehicle_gauges <condition> <fuel>`.

Screens (`Modules/Services/Client`): `DrnServicesPage` is the M menu's Services rail page (id `services`, found by `DrnMenuPageHost`): Taxi, Garage, Courier and Places cards, on-duty lists, directions as text only. `DrnServiceDeskScreen` is the mechanic's quote and the dispatcher's job board.

### Not yet done
- No posts are surveyed on thieves.rpdowntown3t yet (admins place them with `rp_services_place`).
- The old courier route (`rp start` / `rp deliver`) is closed to players: the host refuses it and points to a dispatcher. Its code is still to be removed.

## Parties and persistent permissions
Owner: Parties. Design and asks: [Parties.md](Parties.md); settings: [Configuration/Parties.md](Configuration/Parties.md).

### Model
- `PartyBook` (`Modules/Parties/Shared/PartyBook.cs`, pure): parties (`drn_parties/party/<id>/<rev>.json`) and per-account grant lists (`drn_parties/grants/<SteamID64>/<rev>.json`), create-only revisions (newest 3 kept), invites in memory with expiry. Shared so the editor dev session runs the same rules on an in-memory store.
- `DrnPartyPermission` flags: Physgun, Tool, Use, Doors, Vehicles. A grant targets a player or the owner's own friends list; party members also give each other the leader's party set (config `MembersGetPermissions`, per member `ShareWithParty`).

### Server API for other modules (`DarkRPNext.DrnParties`, host only)
- `Allows( owner, actor, flag )`, `Given( owner, actor )`, `SameParty( a, b )`, `PartyOf( account )`, `PartyName( account )`, `MembersOf( account )`. False or empty when Parties are off. Grants hold for offline owners; the caller decides whether that counts.
- Consumers: `DrnSafeguardBridge.GroupAllows` (a party Tool grant, for the Safeguard adapter), Property (Doors as co-owner Use/Lock), Vehicles (Vehicles), party chat (`MembersOf`). `DrnPropGrants` (BuildAccess) enforces the Physgun, Tool, Use, Delete and Duplicate grants on props, with or without Safeguard.
- Friendly fire: `DrnPartySystem` (host `IDamageable.IEvents`) cancels member-on-member player damage when `FriendlyFire` is false.

### Client API (`GameManager`, `Modules/Parties/Shared/GameManager.Parties.cs`)
- `LocalPartyState` (party, invites, grants, friends, online players), `LocalParty`, `IsLocalPartyMember( steamId )`, `LocalPartyPins()` (other members' visible pawns and positions, for City map pins), `event LocalPartyChanged`, `event PartyResultReply( request, action, refusal )`; `DrnPartyText.Reason`.
- Requests: `RequestPartyState`, `RequestPartyCreate/Invite/CancelInvite/Answer/Leave/Kick/Promote/Disband/Rename/Permissions/Grant/GrantFriends/Share/Friend`. Console: `rp_party_create`, `rp_party_invite`, `rp_party_accept`, `rp_party_leave`; admin `rp_parties_reload`.
- Page: `Client/Interface/Pages/Party/DrnPartyPage` (rail id `party`). Dev session: `rp_dev_party <member|leader|invite|full> <0|1>`, `rp_dev_party reset`.

## Staff administration (UI-Plan §31)

Owner: Staff Admin. Staff-only tools, never reachable by players: audit log, permission groups, sanctions, offline player
lookup, spectate and free camera, live server settings and settings tools, map management and cleanup, diagnostics overlay.

### Protocol (`Modules/Moderation/Shared/DrnStaffAdmin*.cs`)
- `DrnStaffAdmin : GameObjectSystem` — one host RPC `Request( Guid request, string op, string first, string second, int value )`
  and private replies to the caller only: `Reply` (message + JSON payload), `Grant` (staff camera mode), `Sample` (diagnostics),
  `Changed` (your access changed: read it again). Ops are `DrnStaffOp.*`; payloads are the `DrnStaff*` records in `DrnStaffAdmin.Types.cs`.
- Capabilities `DrnStaffCapability.*`: `drn.admin.view`, `drn.audit.read`, `drn.groups.manage`, `drn.players.lookup`,
  `drn.sanctions.warn|mute|kick|ban`, `drn.spectate`, `drn.freecam`, `drn.diagnostics`, `drn.settings.live`, `drn.map.manage`,
  `drn.map.cleanup` (plus the existing reports, staff message and custody ones). `ForSanction( kind )` maps a sanction to its capability.

### Host (`Modules/Moderation/Server`)
- `StaffAccess.Has` = moderation role file (`ModerationRoles`) **or** the account's staff group (`StaffGroups`). `Rp.Server.HasStaffCapability` goes through it, so groups also grant report and custody capabilities.
- `StaffGroups` (`darkrp/staff-groups.json`): groups with a rank (1–100), capabilities, an optional parent ranked below (inheritance, no loops) and members (one group per SteamID64). Starts with empty Owner 100 / Admin 80 (adds ban) / Moderator 50 (lookup, warn, mute, kick). First owner: host console `rp_staff_assign <steamid64> owner`; also `rp_staff_revoke`, `rp_staff_groups`.
- Rules checked at execution: capability, then hierarchy — staff act only on groups and people ranked below them, never on themselves, and grant only capabilities they hold. When groups change, report choices are invalidated, claims pruned, `Changed` sent to every affected player, and cameras or diagnostics they no longer hold end at once (also rechecked every second).
- Runtime data lives in `drn_staff/` (`StaffStore`): `audit.json` (newest 2,000; read once from the old `darkrp/staff-audit.json` when only that exists, which is left untouched), `sanctions.json` (newest 5,000, never deleted, lifted ones keep who lifted them) and `players.json` (seen players: last name, first/last visit, visits; newest 10,000).
- `StaffAudit`: every change, sanction, camera, map, cleanup, setting and diagnostics action, and every refusal (once a minute per caller and op). Reads by permitted staff are not audited. Sanction actions are `sanction.<kind>` and `sanction.revoke.<kind>`.
- Sanctions (`sanction`, `sanction.revoke`): warn and kick need the player online; mute 1 min–7 days; ban 1 min–365 days or 0 = permanent, also for offline SteamID64s; reason 3–200 characters; one active mute or ban per account. Bans are enforced at join (`DrnStaffAdmin` is a `Component.INetworkListener`; the refusal states the time left); kick and ban go through `GameManager.Kick`. Warn and mute show the player a notice. **`DrnStaffAdmin.IsStaffMuted( Connection )`** (host) is the call text chat and voice use to block a muted player.
- Lookup (`lookup`): a SteamID64 or part of a name (online players and `players.json`, up to 8) → `DrnStaffLookup` with group, sanctions (lift allowed when you outrank them and hold that sanction) and the audit rows about them (if you hold `drn.audit.read`).
- Map change/restart: allowed maps are `darkrp/staff-maps.json` (JSON array, edited in game through `maps.save`: valid `org.map` ids, 1–32) plus the running map; loads `scenes/minimal.scene` with `LaunchArguments.Map` after 10 s. Cleanup uses Sandbox's `CleanupSystem` (whole map, or one player's `Ownable` props).
- Settings: `StaffLiveSettings` adapts Settings' staff whitelist (`RpConfig.LiveSettings` / `TryApplyLive`); `settings.preview` / `settings.status` / `settings.reload` wrap `RpConfig.PreviewText`, `StatusText` + `ModuleList`, and `TryReloadForStaff`, all gated on `drn.settings.live` (reload audited).
- Diagnostics sample: server frame rate, players, objects, props, top prop owners, total network in/out over all connections (`Connection.Stats`), approximate process memory (`PerformanceStats.ApproximateProcessMemoryUsage`) and a `Missing` line naming what game code can't measure.
- Addons (`addons`): answers `Available = false` until Addons offers an addon list API.

### Client (`Client/Interface/Staff`)
- `DrnStaffAdminPage` (one `DrnPage`, tabs only for granted capabilities: Overview, Players, Lookup, Audit, Groups, Settings, Map, Diagnostics, Addons), mounted by Scoreboard's staff desk. `DrnStaffAdminAccess.CanOpen` says whether to show the entry.
- **`DrnStaffSanctions.Can( kind )` / `DrnStaffSanctions.Open( source, target, name, kind, done )`**: the sanction dialog (length chips, reason) for other screens; `target` is a connection id or a SteamID64. Scoreboard's Kick and Ban use it instead of Sandbox's admin kick and permanent ban.
- `DrnStaffCamera` (`ICameraModifier`, blocks own movement through `Local.IPlayerEvents.OnMove`) and `DrnStaffOverlay` (camera label, diagnostics card) exist only after a host grant.
- Editor dev session: `DrnStaffAdminDev` answers every op from memory (you are an Owner); `rp_dev_staff_reset`, `rp_dev_staff_access 0|1`, `rp_dev_staff_state ok|fail|hold`.

## Activities: emotes, AFK, timed events, prize draws, job challenges

Activities role, 2026-12-18 (UI-Plan §28). Module [Activities](../Code/Roleplay/Modules/Activities). Settings: [Activities.md](Configuration/Activities.md) (`darkrp/activities.json`, an off switch per feature and for everything). No Sandbox file, prefab or GameManager RPC file is edited.

### Host
`DrnActivitiesHost` (Shared, `GameObjectSystem`) runs only when `DrnActivitiesHost.Active`: the dedicated host, or the editor host in the dev session. Every 0.25 s it samples each ready player's live pawn (position and eye angles) for AFK, counts job minutes, ends poses that moved, runs the event and draw schedule, retries unpaid rewards and sends each player an owner-only snapshot when it changes. Clients reach it only through static RPCs (`[Rpc.Host]`: `RequestEmote`, `StopEmote`, `EnterDraw`, `RegisterEvent`, `CancelEvent`, `RequestSnapshot`), each checked against `Rpc.Caller`'s own ready session and paced per connection. The backend hooks are `static partial` methods: [DrnActivitiesHost.Server.cs](../Code/Roleplay/Modules/Activities/Server/DrnActivitiesHost.Server.cs) (policy file, `GameManager.ActivitiesReady`, `Rp.Jobs.TryGetCurrent`, ledger, `drn_activities/state.json` (read once from `darkrp/activities-state.json`), courier deliveries through `Rp.Server.TryObserveDeliveries`) and [DrnActivitiesHost.Dev.cs](../Code/Roleplay/Modules/Activities/Shared/DrnActivitiesHost.Dev.cs) (`#if !SERVER`, inert outside the dev session).

| Entry point | Side | Use |
|---|---|---|
| `DrnActivitiesHost.Record( connection, metric, amount = 1 )`, `Record( steamId64, metric, amount )` | Host | Count progress toward the player's challenges and running events. Metrics are lower-case ids (`DrnActivityMetrics`: `job_minutes` and `delivery` are counted by Activities; `sale`, `service`, `fare`, `repair`, `treatment`, `revive`, `arrest` are for their owners to report). Ignored when off, away or not ready. Amount 1–1000. |
| `DrnActivitiesHost.Rules`, `Active` | Host | The rules in force; whether host logic runs here. |
| `rp_activities_status`, `rp_activities_reload` | Host console (admin) | What is happening; reread the policy (an invalid file changes nothing). |

### Money
A reward is one `IBusinessLedger` entry of kind `Reward` (12): `Outside → PlayerBank` (`PaySource` "server", default) or `Treasury → PlayerBank` ("city"), business "", actor 0 ([GameManager.Activities.Server.cs](../Code/Roleplay/Modules/Activities/Server/GameManager.Activities.Server.cs)). Receipts are SHA-256 of fixed keys (`challenge/<id>@<period>/<account>`, `event/<id>/<start>/goal/<account>`, `event/<id>/<start>/top/<place>`, `draw/<id>/<opens>/<winner>`), so a retry, a reconnect or a restart answers Repeated and never pays twice. Unpaid rewards are kept (saved on the dedicated host) and retried every 15 s while the player is online and ready; Refused is dropped, logged and told to the player. `BusinessEntryKind.Reward` is Business 9e3fa12. Treasury rewards are not a budget line, so the Mayor's budget does not cap them.

### Client API (read-only, for HUD, Scoreboard and pages)
[DrnActivities](../Code/Roleplay/Modules/Activities/Shared/DrnActivities.cs): `Available`, `EmotesOn`, `AfkOn`, `EventsOn`, `DrawsOn`, `ChallengesOn` (false when the server has the feature off, so it is never shown as usable), `Emotes`, `Away`, `AfkWarning`, `AfkSecondsLeft`, `AfkAction` ("away", "kick" or ""), `Event`, `NextEvent` (`DrnEventView`), `Draw`, `NextDraw` (`DrnDrawView`, with `CanEnter` and an English `Refusal`), `Challenges` (`DrnChallengeView`), `SecondsUntil( unix )`, `IsAway( connectionId )` (every client, for the scoreboard), `EmoteOf( pawnId, kind )`, `Revision` (include in BuildHash) and `Changed`. Requests: `RequestEmote( id )`, `StopEmote()`, `EnterDraw()`, `RegisterEvent( view )`, `CancelEvent( view )`; `EventPending( view )` and `DrawPending` are true while the host hasn't answered, so screens show them apart from a confirmed registration or entry. `DrnEventView` carries registration and attendance (`Registration`, `Registered`, `CanRegister`, `CanCancel`, `Refusal`, `Registrations`, `MaxRegistrations`, `AttendedSeconds`, `AttendanceSeconds`, `Attended`, `AttendanceReward`). Private toasts go through Sandbox's `Notices`, which HUD's `DrnNotices` draws; city-wide news (event starts, registration openings, endings, draw results) goes through `DrnCommsHost.PostEvent`, with a toast only when that reaches nobody.

### Emotes
[DrnEmotes](../Code/Roleplay/Modules/Activities/Shared/DrnEmotes.cs) lists twelve emotes, each one parameter of Sandbox's citizen animgraph: `sit` 4–7 (the four ground poses), `duck`, `holdtype` 5 (fists up) and `face_override` 1–6. [DrnEmotePresenter](../Code/Roleplay/Modules/Activities/Client/DrnEmotePresenter.cs) (client system) sets the parameter on every emoting pawn's renderer in `FinishUpdate`, after the controller and weapons, and resets it when the emote ends; the local player sees their pose in third person and stands up by moving or jumping. The wheel ([DrnEmoteWheel](../Code/Roleplay/Modules/Activities/Client/DrnEmoteWheel.razor), on the HUD canvas like the builder wheel) opens while `DrnControl.Emotes` is held (Settings 1649eed, default I) or with `rp_emotes`; it reads the mouse direction and blocks look input while open.

### Pages
[DrnActivitiesCard](../Code/Roleplay/Modules/Activities/Client/DrnActivitiesCard.razor) (Theme components only) shows the running or next event, the open or next draw with Enter, and the player's challenges, and renders nothing when none is on (`DrnActivitiesCard.Shown`). For UI Home to place on Home.

### Editor dev session
Default rules; the editor player is ready; rewards are logged, not written; nothing is saved. `rp_dev_activities job <id> | record <metric> [n] | idle <seconds> | now (an event and a one-entry draw start this minute) | on|off [emotes|afk|events|draws|challenges] | reset | status`.

### Not yet done
- HUD indicators (HUD), the away badge (Scoreboard), the card on Home (UI Home), and metric reports from Services, Medical, Stores and Law.
- Returning an away player to Citizen needs a Server job API; today Away only marks them.

## Communication: messages, letters, channels, boards, event messages (UI-Plan §27)
Owner: Communication. Design and full API: [Communication.md](Communication.md); settings: [Configuration/Communication.md](Configuration/Communication.md).

| Entry point | Side | Use |
|---|---|---|
| `DrnCommsHost.PostEvent( icon, title, body, audience = null )` | Host | Save an event message for online players (all when null) and toast it. Returns the count. |
| `DrnCommsHost.SayFor( connection, DrnChannel, businessId, text )` | Host | The chat handler's `/p` and `/b` prefixes. Same checks and limits as the page. |
| `DrnCommsHost.Spoke( connection, range )` | Host | After a nearby chat line is relayed: players in range see the speech indicator. |
| `DrnCommsHost.Refresh()` | Host | Push fresh channel lists after party, business or job membership changes. |
| `DrnComms` (`Unread`, `LettersWaiting`, `Lines`, `Board`, `JustSpoke( connectionId )`, `IsBlocked`, `IsMuted`, `Revision`, `Changed`, `LineArrived`, `Result`) | Client | Messages page, HUD badges, speech indicator. Requests: `SendMessage`, `PostLetter`, `HandLetter`, `CollectLetters`, `Say`, `PinNotice`, `RemoveNotice`, `SetBlocked`, `SetMuted`, `MarkRead`, `Delete`, `ClearRead`. |
| `DrnMailbox`, `DrnBulletinBoard` (`BoardId`, `Preview`, `PreviewLines`, `Count`) | Scene components | Real objects pressed with Use; spawned from `Sites` or placed on a map or NPC desk. |
| `rp_comms_reload`, `rp_comms_status`, `rp_comms_event` | Host console (admin) | Reread the policy; status; send an event message. |

Storage: `drn_comms/accounts/<SteamID64>.json`, `drn_comms/boards/<id>.json`, written before shown ([CommsBook](../Code/Roleplay/Modules/Communication/Shared/CommsBook.cs), pure and testable). Dev session: `rp_dev_comms`.

## Server APIs: page request/reply APIs (Server APIs role)

Client-facing reads and actions that page owners asked Server for, each in new files inside the module it serves. Every request carries only ids, numbers and a request id; the host resolves the actor from `Rpc.Caller`, works only on a dedicated host with a ready profile, paces each player (per-API interval), and replies with `Rpc.FilterInclude( caller )` to the caller alone. Each has an editor dev-session stand-in (`*.Dev.cs`, inert unless `DrnDevSession.Active`) answering through the same RPC and codec.

| Row | Client API (`GameManager`) | Reply | Host | Notes |
|---|---|---|---|---|
| U4-07 receipts | `RequestMyReceipts( page, request )` | `MyReceiptsReply( request, DrnReceiptsStatus, page, more, IReadOnlyList<DrnReceipt> )` | [Receipts.Requests](../Code/Roleplay/Modules/Commerce/Server/GameManager.Receipts.Requests.Server.cs), journal read [ProfileJournal.Receipts](../Code/Roleplay/Core/Server/Accounts/ProfileJournal.Receipts.Server.cs), [session guard](../Code/Roleplay/Modules/Characters/Server/Profiles.Receipts.Server.cs) | Own account only, newest first, 20 per page, pages 0–24, 1 request/s. Kinds: shop purchase (item name + product id), store purchase, service, property, payment sent/received, cash given/received, business payment, business income; the other party is a character name (online), "Offline player", a business name or "City". Salary credits, ATM cash moves and item debits are not receipts. Read-only replay, like `RecentActivity`; busy journal → `Unavailable`. Dev: `rp_dev_receipts full|empty|busy|unavailable`. |
| U4-02 job detail | `RequestJobDetail( jobId, request )` | `JobDetailReply( request, DrnJobDetailStatus, DrnJobDetail )` | [JobDetail.Requests](../Code/Roleplay/Modules/Jobs/Server/GameManager.JobDetail.Requests.Server.cs) | Category (Citizen, BuiltIn, City, Addon), brief, seats, salary, eligibility for the caller in `ApplyJob`'s order (Current, BusinessDuty, NotAlive, RejoinWait, Full, Requirement + rule id, Cooldown), remaining and full switch cooldown, return delay, required uniform (preset + hue), job loadout prefabs. Applies nothing; joining still goes through `RequestJob`. 2 requests/s. Dev: each test job shows one state. |
| R-35 uniform lock | `RequestCurrentUniformRequired( request )` | `CurrentUniformRequiredReply( request, known, required, preset )` | [UniformRequired.Requests](../Code/Roleplay/Modules/Characters/Server/GameManager.UniformRequired.Requests.Server.cs) | `RequiredUniform( caller )`: a city job on duty or a brief with `UniformRequired`. `known` false = busy or not ready (keep the last state). The host still refuses other tints. Dev: holding `dev.medic` locks preset 1. |
| U4-11 property access | `RequestMyPropertyAccess( request )`, `RequestPropertyAccessChange( property, account, DrnAccessRight, allow, request )` | `MyPropertyAccessReply( request, DrnPropertyAccessStatus, IReadOnlyList<DrnPropertyAccess> )`, `PropertyAccessChangeReply( request, property, account, DrnPropertyAccessResult )` | [PropertyAccessPage.Requests](../Code/Roleplay/Modules/Property/Server/GameManager.PropertyAccessPage.Requests.Server.cs) | No aiming: each bound group's door object goes through the same `PropertyTitleLookup` calls as `rp_access_list`/`rp_access` (`Lookup`, `CanListAccess`, `Check(Grant) == Owner`, `CanGrant`, `SetCoOwner`). Owner only; `ShowAccessList` off → `Disabled`; a new grant needs the recipient online; revoking always works. Up to 16 properties × 32 holders. 2 requests/s. Dev: the dev apartment with two test holders. |
| U6-10 kill feed | — (broadcast) | `EliminationReply( DrnElimination )` | [Elimination](../Code/Roleplay/Modules/Combat/Shared/GameManager.Elimination.cs) (`DrnEliminationSystem` on `Global.IPlayerEvents.OnPlayerDied`) | One reliable host broadcast per player death, never per NPC death (business NPCs left out). Victim and killer names (character name when set), Steam ids (0 unless a player), `ByNpc`, `Suicide`, weapon name, kill icon texture path, damage tags, increasing `Serial`. At most 20 a second. Sandbox's `Feed` stays unmounted and untouched. Dev session: broadcast from the editor host. |
| U4-05 shop quantity | `RequestShopReviewQuantity( productId, quantity, request )` (plain `RequestShopReview` too) | `ShopQuantityReply( request, code, quantity, max, total )`, then the usual `ShopReviewReply`; result via `PurchaseResultReply` | [ShopQuantity.Requests](../Code/Roleplay/Modules/Commerce/Server/GameManager.ShopQuantity.Requests.Server.cs) on Server's hooks `ShopQuoteIssued` / `ShopQuoteCompleted` (726d816d) | Stackable items only (consumables, materials, `*.ammo*`), up to 99, bounded by the stack limit, free room and funds; others stay at 1. Extra units are bought one at a time after Server's first unit, each with its own receipt, checks and `PurchaseEvents`; the result says "Bought k of n" when it stops early. Dev: the dev shop's consumables stack. |
| U4-03 job notices | — (host only) | `JobNoticeReply( DrnJobNotice )`: `Kind` (Demoted, LeftJob, AgendaChanged, Alert), `Title`, `Text`, `JobId` | [JobNotice.Server](../Code/Roleplay/Modules/Jobs/Server/GameManager.JobNotice.Server.cs): `JobNoticeLeft( owner, previousJobId, reason )`, `JobNoticeAgendasLoaded( agendas )`, `SendJobAlert( jobId, title, text )`, from Server's hooks `JobReturnedToCitizen` and `JobAgendasApproved` (dc088f89); `SendJobAlert` for Government's alerts | Demoted (with reason) or LeftJob (empty reason, e.g. AFK) to the player only; AgendaChanged to the current holders of a job whose approved English agenda changed on reload (the first load only records texts; text up to 160 characters); Alert to one job's holders or everyone. Title up to 64, text up to 240. Dev: `rp_dev_job_notice demoted|left|agenda|alert|city`. |
| P-07 door refusal | — (host only) | `DoorRefusalReply( DrnDoorRefusal reason, string text )`: JobOnly, Locked, Lockdown, Sealed | [DoorRefusal](../Code/Roleplay/Modules/Property/Shared/GameManager.DoorRefusal.cs): `GameManager.SendDoorRefusal( caller, door, reason )`, called by the door module where it refuses; [host text](../Code/Roleplay/Modules/Downtown/GameManager.DoorRefusal.Server.cs) | Tells a refused player why, since doors have no text channel. JobOnly names the jobs listed for the door key or group, like DrnJobDoors ("Police only.", "Police or Medic only."); the other reasons use fixed text. Up to 96 characters, at most one every 1.5 s per player. Decides nothing. Dev: `rp_dev_door_refusal job|locked|lockdown|sealed`. |
