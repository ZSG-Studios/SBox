# Where module switches apply

On the dedicated host, run `rp_settings_status` to see the active values. All [module switches](settings.example.json) default to true. A map can override each independently. Use `rp_settings_preview` before `rp_settings_reload`, then check status and [doctor](SettingsDoctor.md). The table lists required switches. Session, permission, content, timing and capacity checks still apply.

**Food, water and stamina are on by default.** There is no `Modules.Needs` switch: turn them off in their own [policy](NeedsPolicy.md) (`{ "Enabled": false }`, or one need at a time). Settings status, preview, doctor and reload do not read `darkrp/needs.json`.

## Turning a feature off

Every optional system is on by default and can be turned off without removing anything. Records stay on disk, so turning it back on restores them.

| Feature | Off switch | Where |
| --- | --- | --- |
| Jobs, economy, characters, building, shop, inventory, property, voting, law, moderation, vehicles, job spawns, custody, appearance, bank, item drops, processing, garage passes and tints | `Modules.<name>: false` | `darkrp/settings.json` or a map file ([switches](README.md)) |
| Communication (messages, letters, channels, boards, events) | `Modules.Communication: false`, or `Enabled` and one flag per part | [`darkrp/communication.json`](Communication.md) |
| Food, water, stamina | `Enabled`, or `FoodEnabled`, `WaterEnabled`, `StaminaEnabled` | [`darkrp/needs.json`](NeedsPolicy.md) |
| Prop safety | `Enabled` | [`darkrp/physics-safety.json`](PhysicsSafety.md) |
| Parties and saved permissions | `Enabled` | [`darkrp/parties.json`](Parties.md) |
| Businesses | `Enabled` | [`darkrp/business.json`](Business.md) |
| Hospital, EMS, revives, NPC doctor | `Enabled` | [`darkrp/medical.json`](Medical.md) |
| Mechanic, taxi, courier companies | `Enabled`, or `MechanicEnabled`, `TaxiEnabled`, `CourierEnabled` | [`darkrp/services.json`](Services.md) |
| Emotes, AFK, challenges, events, draws | `Enabled`, or `Enabled` inside each part | [`darkrp/activities.json`](Activities.md) |
| Stores on a map | `Enabled` | `darkrp/stores/<map>.json` (Stores README) |
| NPC posts on a map | `{ "Posts": [] }` | `darkrp/npcs/<map>.json` ([places](../Places.md)) |
| One building tool, or for some jobs | `Tools.<tool>` | [`darkrp/building-tools.json`](BuildingTools.md) |
| Who may place turrets | `WhoMayPlace` (default: admins only) | [`darkrp/turrets.json`](Turrets.md) |
| Wiring | `MaxWireLinks: 0` | `darkrp/settings.json` ([building limits](BuildingLimits.md)) |

**Single items by ID.** Built-in jobs: [`darkrp/builtin-jobs.json`](BuiltinJobs.md). Vehicles: [`DisabledVehicles`](README.md#disabled-vehicles). Products and cars at stores on one map: `DisabledProducts` in `darkrp/stores/<map>.json`. Shop products: leave them out of [`shop-prices.json`](ShopApprovals.md). Addon jobs, products and vehicles join only through their approval files. Weapons a job gives: [`job-loadouts.json`](JobLoadouts.md). Processing recipes: [`processing-recipes.json`](ProcessingRecipes.md).

## Profiles, jobs and money

| Request | Required modules | Enforcement point and exceptions |
| --- | --- | --- |
| Join, `rp status`, `rp help` | Characters | [OpenProfile and RunRoleplay](../../Code/Roleplay/Core/Server/GameManager.Roleplay.Server.cs) close the profile and kick on unavailable character settings. Disabling Characters can prevent joins. Status and help run before Jobs. |
| `rp citizen`, `rp courier`, `rp cancel`, `rp_job`, `rp_agenda` | Characters, Jobs | HandleCommand checks Jobs before role changes and route cancellation. Courier selection also checks the [built-in policy](BuiltinJobs.md). Addon jobs check admission separately. Agenda lookup requires the [current session job](../../Code/Roleplay/Modules/Jobs/Server/GameManager.CurrentJob.Server.cs). |
| `rp start`, `rp deliver`, `rp_salary` | Characters, Jobs, Economy | Courier start and completion require Courier availability and membership before the Economy check. Salary preview requires the current job and published catalog. Returning to Citizen and cancelling a route do not require Economy. |
| New guest driver passes | GarageGuestGrants, Vehicles, Characters, Economy, Commerce, PropProtection | [Host grant checks](../../Code/Roleplay/Modules/Vehicles/Server/GameManager.GarageGuest.Server.cs) require the owner and an eligible driver seat. Session-long grants also require GarageSessionPasses. Ten-minute grants require GarageTenMinutePasses. Two-minute grants need neither duration switch. Turning off GarageGuestGrants blocks all new grants and replacements without spending the grant budget. Existing passes keep their expiry and can still be returned or revoked. |
| New light clothing tints | Characters, Appearance | [Wardrobe checks](../../Code/Roleplay/Modules/Characters/Server/GameManager.Appearance.Server.cs) are independent of Jobs. Disabling Appearance leaves the current outfit in place. Restoring the original tint remains available during cooldown or disablement. |
| New full-strength clothing tints | Characters, Appearance, FullStrengthTints | [Light-only policy](README.md#light-tints-only) leaves already applied tints and original restoration unchanged. |
| New plum, amber and rose tints | Characters, Appearance, ExtendedTints | [Original palette](README.md#original-palette) excludes both strengths of these three colors. FullStrengthTints independently controls strength. |
| Job-specific spawn selection | Characters, Jobs, JobSpawns | [TryJobSpawnLocation](../../Code/Roleplay/Core/Server/GameManager.SpawnPlacement.Server.cs) checks the switch before and after candidate discovery. [Spawn selection](../../Code/GameLoop/GameManager.cs) falls back to normal placement when unavailable. A reload never teleports players. |
| `rp_pay`, `rp_pay_confirm` | Characters, Economy | [CanRequestPayment](../../Code/Roleplay/Core/Server/GameManager.Payments.Server.cs) checks both requests. Commerce and Inventory are independent. |
| `rp_inventory` | Characters, Inventory | ShowInventoryPage checks the caller and both switches. Closing Commerce leaves inventory readable. |
| `rp_shop`, `rp_vendor`, `rp_vendor_near`, `rp_buy`, `rp_buy_confirm` | Characters, Economy, Commerce, Inventory | [ShopStartup.Available](../../Code/Roleplay/Modules/Commerce/Server/ShopStartup.Server.cs) gates listings. CanRequestPurchase checks quotes and confirmations. Nearby browsing also requires the aimed map marker. |
| `rp_vehicles` | Characters, Vehicles, Commerce, Economy | ShowVehiclePage checks Characters before replying. Disabling Inventory alone leaves vehicle pages available. |

## Local interfaces and server actions

Opening `rp_help`, `rp_menu`, `rp_notices`, `rp_report` or `rp_staff` can show a local interface even while a service is disabled. Opening a form grants no access. The host checks the submitted action.

| Request | Required modules | Enforcement point and exceptions |
| --- | --- | --- |
| Native proximity chat and `rp_read` | Characters, Communication | OnChatMessage suppresses denied dedicated player messages. ShowNoticeboard rechecks after admission. Native `/team` also requires Jobs. Local notices and system notifications are separate. |
| `rp_laws`, host `rp_law_enact` | Characters, Law | [Law handlers](../../Code/Roleplay/Modules/Law/Server/GameManager.Laws.Server.cs) also gate snapshots. Host `rp_law_repeal` needs Law but can run with Characters off. |
| `rp_ballot`, `rp_vote`, `rp_candidate`, host `rp_poll_open` and `rp_election_open` | Characters, Voting | VotingEnabled gates opening and participation. When the host processes disabled voting, it clears the poll, nominations and office holder. Re-enabling does not restore cleared state. |
| Report submission, `rp_reports`, `rp_resolve`, staff message delivery | Characters, Moderation | ActiveReporter checks both. StaffAccess.Has checks Moderation and the exact role grant independently of Characters. Report submission has its own policy. |
| Manual custody authority | Characters, Moderation, Custody | [CustodyParticipantsReady](../../Code/Roleplay/Modules/Custody/Server/GameManager.CustodyAuthority.Server.cs) requires distinct current participants and the requested grant. No custody command or movement is active. Automatic expiry and recovery are separate. |

## Ownership and building

| Request | Required modules | Enforcement point and exceptions |
| --- | --- | --- |
| `rp_property`, `rp_access`, `rp_access_confirm` | Characters, Property | [TryAimAtProperty](../../Code/Roleplay/Core/Server/GameManager.Property.Server.cs) runs for inspection, preparing access and confirming it, including revocation. The [holding cap](PropertyPrices.md#holding-limit) applies to new acquisitions. Inspection needs no title. Access changes require an existing title. |
| `rp_builder` grant, `rp_builder_confirm` | Characters, Building, PropProtection | [BuilderGrantsEnabled](../../Code/Roleplay/Core/Server/GameManager.Builders.Server.cs) also requires positive MaxPropRecipients. An authenticated owner with a ready session can still revoke or clear existing builder grants without passing the new-grant check. |
| Covered placement | Building | BuildingModels.Snapshot checks Building and the current actor. PropProtection controls protection checks and the additional MaxProps cap. Native limits remain separate. Turning Building off blocks new placement across [all eight dedicated tools](BuildingModels.md#dedicated-construction-tools). Authorized settings edits can still work at capacity. A button model swap requires Building. Removal, undo, revocation and cleanup retain their own checks. |

## Host maintenance

- Host authorization still applies to every [policy command](OperatorCommands.md). Refreshing a catalog or policy can succeed while player access is disabled. Check both the refresh result and the effective switches.
- `rp_builtin_jobs_reload` can [withdraw Courier](BuiltinJobs.md#what-changes-for-players) while Jobs is off. Restoring Courier leaves module switches and admission checks in force.
- `rp_jobs_refresh` can refresh definitions while Jobs is off. `rp_agendas_reload` and `rp_salaries_reload` require [ActiveJobIds](../../Code/Roleplay/Core/Server/JobCatalogStartup.Server.cs), which needs Characters, Jobs and a current published catalog. Reloading salary data can succeed with Economy off even though players cannot view salary previews.
- `rp_property_refresh` rebuilds bindings. The host-only [rp_property_recover](../../Code/Roleplay/Api/Property.Server.cs) attempts title recovery. These maintenance operations have separate checks from player access and do not grant a title.
- `rp_staff_reload` can replace assignments while Moderation is off. Remove unwanted grants and confirm a successful reload before restoring access. Switching Moderation off alone preserves the file.
