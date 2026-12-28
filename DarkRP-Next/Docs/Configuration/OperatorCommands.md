# Dedicated host command matrix

Setting up a new city? Follow the [first-install checklist](FirstInstall.md) before adding optional policies. Use the [offline policy checks](#offline-policy-checks) to review private copies before applying edits.

Paths are relative to server `FileSystem.Data`. Replace `<id>` with the [normalized launch map ID](README.md#map-selection-and-overrides). Run the apply commands in the table from the active dedicated host console and check its log. Use a separate client console for the [player checks](#player-checks). See [module checks and host exceptions](ModuleChecks.md#host-maintenance) before reopening player access. Use the apply method for each file. Gestures and the Courier indicator require a fresh scene after their first load; needs and food approvals reload live with `rp_needs_reload`. A new map also requires scene initialization. The three opening and enactment commands below **start gameplay** when accepted. They are not previews.

| File | Initial state without file | Apply changes | Failure or removal |
| --- | --- | --- | --- |
| `darkrp/settings.json` | Creates [defaults](settings.example.json) on first load | `rp_settings_reload` | Initial failure blocks consumers. Same-map failure retains prior settings. Restore a deleted file. |
| `darkrp/maps/<id>.json` | Inherits operator settings | `rp_settings_reload` | Removal restores inheritance. Invalid edits retain same-map values. A changed map cannot reuse them. |
| `darkrp/character-names.json` | Naming and [operator resets](#reset-a-session-name) disabled | [Preview with `rp_settings_doctor names`](SettingsDoctor.md#check-character-name-rules). Use a fresh scene to load changes. | A failed replacement retains the previous policy. Use `{}` for defaults. |
| `darkrp/building-models.json` | No extra [model restrictions](BuildingModels.md) | `rp_building_models_reload` | Invalid first load pauses covered creation. Later failures retain prior rules. |
| `darkrp/building-burst.json` | [50 roots per account in 5 s](BuildingBurst.md) | `rp_building_burst_reload` | Invalid initial input pauses [covered creation](BuildingBurst.md#count-the-operation), including timed spawns. Later failures retain limits. Use `{}` for defaults. |
| `darkrp/builtin-jobs.json` | [Courier enabled](BuiltinJobs.md), Citizen mandatory, [operator demotion](BuiltinJobs.md#operator-return-to-citizen) off | `rp_builtin_jobs_reload` | First error blocks Courier and operator demotion. Later errors retain the last success, including any demotion opt-in. Reload `{}` to restore defaults. |
| `darkrp/courier-guide.json` | [`ShowDestination`](courier-guide.schema.json) defaults to `true` | The [host](../../Code/Roleplay/Core/Server/GameManager.CourierGuide.Server.cs) reads once on the first active route. Start a fresh scene after editing. | Invalid or unreadable input hides the private indicator for that scene. Use [`false`](courier-guide.disabled.json) to hide it deliberately. An absent file or `{}` restores the default on a fresh load. |
| `darkrp/job-approvals.json` | No [addon admissions](README.md#optional-addon-job-approvals) | `rp_jobs_refresh` | Failed refresh retains metadata and approvals together. |
| `darkrp/job-switch.json` | [No additional cooldown](JobSwitch.md) | `rp_job_switch_reload` | First error leaves zero delay. Invalid edits keep the prior delay. Use `{}` to reset. |
| `darkrp/job-agenda-approvals.json` | No [reviewed agendas](JobAgendaApprovals.md) | `rp_agendas_reload` with Characters, Jobs and a refreshed catalog | Failed reload keeps prior reviews. `rp_agenda` requires current matching wording. Use `{}` to revoke all. |
| `darkrp/salaries.json` | No [salary quotes](Salaries.md), 300 s interval | `rp_salaries_reload` with tax, Characters, Jobs and a refreshed catalog | First error blocks previews. Later failures retain both values. Use `{}` to clear salaries. |
| `darkrp/salary-tax.json` | [Zero salary tax](SalaryTax.md) | `rp_salaries_reload` with salaries | Removing a loaded file retains the pair. Use `{}` to reset tax to zero. |
| `darkrp/needs.json` | [Food, water and stamina](NeedsPolicy.md) on with their defaults | `rp_needs_reload` (host or admin; [with food approvals](#apply-needs-and-food-together)) | A bad file changes nothing; the active policies stay. Use `{}` to reset to defaults and `{ "Enabled": false }` to turn survival off. |
| `darkrp/food-approvals.json` | No [food values](FoodApprovals.md) | `rp_needs_reload` ([with Needs](#apply-needs-and-food-together)) | A bad file also blocks the Needs candidate and changes nothing. Use `{}` to clear approvals. Shop prices are separate. |
| `darkrp/shop-prices.json` | The [shop](ShopApprovals.md) sells only the built-in food and drink at Survival's prices. Any price file replaces them. | `rp_shop_refresh` | Rejection can keep prior shop prices active and closes vendor pages until a successful refresh. Check [recovery steps](ShopApprovals.md#recover-or-withdraw-approvals). |
| `darkrp/property-prices/<id>.json` | [Doors](PropertyPrices.md) can bind without prices | `rp_property_refresh` | Missing file clears prices on success. Invalid edits can retain bindings on the same map instance. Sales are inactive. |
| `darkrp/vehicle-prices.json` | No [vehicle listings](VehiclePrices.md) | `rp_vehicles_refresh` | Failed refresh or detected catalog change pauses listings until successful refresh. |
| `darkrp/physics-safety.json` | All [prop safety](PhysicsSafety.md) on | `rp_physics_reload`. Check with `rp_physics_status [props]`. | An invalid file keeps the active rules (the defaults on first load). Use `{}` to restore the defaults. |
| `darkrp/medical.json` | [Hospital, EMS and revives](Medical.md) with their defaults | `rp_medical_reload` | An invalid file is refused whole; the last good settings stay. Fees are business services in `darkrp/business.json`. |
| `darkrp/parties.json` | [Parties](Parties.md) with their defaults | `rp_parties_reload` | See [Parties](Parties.md). |
| `darkrp/job-loadouts.json` | No [job loadouts](JobLoadouts.md) | `rp_job_loadouts_reload` | An invalid file is refused whole; the last good loadouts stay (none on first load). |
| `darkrp/job-doors.json` | No [job doors](JobDoors.md): every door unrestricted | `rp_job_doors_reload` | An invalid file is refused whole; the last good list stays (none on first load). |
| `darkrp/changes.json` | No ["What's changed" notice](README.md#whats-changed-notice) | None: read on each player's request | An invalid file shows no notice and logs a warning. |
| `darkrp/processing-recipes.json` | The built-in [processing recipes](ProcessingRecipes.md) (sandwich, burger at a stove) | `rp_processing_recipes_reload` | An invalid file is refused whole; the last good list stays (the built-in recipes on first load). |
| `darkrp/roleplay-chat.json` | [Proximity](RoleplayChat.md#native-chat-integration) within 600 units, [team](../TeamChat.md) scene-wide for the same job, shared 1 s cooldown | `rp_chat_reload` | First error uses defaults. Later errors retain prior limits. |
| `darkrp/chat-timeouts.json` | [Public chat timeouts](RoleplayChat.md#public-chat-timeouts) default empty | [Preview with `rp_chat_timeout_preview`](RoleplayChat.md#preview-file-timeouts), then apply with `rp_chat_reload` | Failed reload retains the last valid file list. [Temporary host pauses](RoleplayChat.md#temporary-host-pauses) use `rp_chat_pause` and `rp_chat_resume` independently. [Review one account](RoleplayChat.md#review-one-account) with `rp_chat_timeout_status <SteamID64>`. [Numbered pauses](RoleplayChat.md#numbered-pauses) support `rp_chat_status_number <number>` and `rp_chat_extend_number <number> <minutes>`. |
| `darkrp/gestures.json` | [Disabled](gestures.example.json), 5 s cooldown, 160 units | The [host](../../Code/Roleplay/Modules/Characters/Server/GameManager.Gestures.Server.cs) reads once on the first eligible gesture request. Start a fresh scene after editing. | Invalid input leaves gestures disabled. An absent file or `{}` uses defaults on a fresh load. |
| `darkrp/moderation-roles.json` | No [grants](ModerationRoles.md) | [Preview changes](ModerationRoles.md#preview-assignment-changes) with `rp_staff_preview`, `rp_staff_preview_capability <capability>` or `rp_staff_preview_member <SteamID64>`. Apply with `rp_staff_reload`. [Check active switches and online coverage](SettingsDoctor.md#check-active-moderation-switches) with `rp_settings_doctor moderation` and `rp_staff_coverage`. | On reload a missing file clears grants. An invalid file retains grants. |
| `darkrp/report-policy.json` | [Reports](ReportPolicy.md) enabled, 30 s, 3 per sender, 128 total | `rp_reports_reload` | First error leaves reports enabled. Later errors retain prior policy. |
| `darkrp/staff-messages.json` | [Staff messages](StaffMessages.md) disabled | [Preview with `rp_settings_doctor staff-messages`](SettingsDoctor.md#check-staff-messages-before-reload) before `rp_staff_messages_reload`. | First error leaves messaging disabled. Later errors can retain enabled delivery. |
| `darkrp/proposal-approvals.json` | No [approved polls](README.md#civic-proposal-approvals) | `rp_poll_open <proposal-id>` | Missing or stale approval blocks opening. |
| `darkrp/election-policy.json` | [Elections](ElectionPolicy.md) enabled | `rp_election_open` | Failed read blocks nominations. Editing this file leaves current deadlines intact. Disabling Voting clears the office on update. |
| `darkrp/law-policy.json` | [Limits](LawPolicy.md) of 12 laws, 256 text units, 60 s | `rp_law_enact <template-id>` | Invalid limits block enactment. Existing laws remain. |
| `darkrp/law-template-approvals.json` | No [approved templates](LawTemplateApprovals.md) | `rp_law_enact <template-id>` | Missing or changed approval blocks enactment. Use `rp_law_repeal <template-id>` with Law enabled to remove an active law. |

For [title recovery](PropertyPrices.md#recover-title-history) after a storage failure, run `rp_property_recover` separately. It rereads history without creating missing titles.

Use [`rp_settings_preview`](SettingsDoctor.md#preview-versus-active-settings) to check proposed restrictions and changes before applying them. Use `rp_settings_status` afterward to confirm active values. Run [`rp_settings_doctor`](SettingsDoctor.md) to find missing prerequisites for enabled features. For example, Vehicles needs Commerce even when Inventory is off. Disabled features produce no dependency warning of their own. These commands cover the main settings file and selected map override. Follow the apply column for separate policies. See [diagnosis and rollback](README.md#diagnose-a-rejected-load) for load warnings and recovery. Presets are examples to merge, not additional files the host reads.

Job switch timing, chat, reports and staff messages load on their first eligible request unless the host already attempted a load. After correcting a failure, use the specific command above. For optional policies that retain a previous file on deletion, reload `{}` to restore defaults. This enables reports and elections, disables staff messages and removes extra building restrictions. Use `{}` to clear approval or price lists and confirm the operation succeeded. The poll and law commands check fresh approvals on each attempt.

The first Courier availability check loads the policy unless the host already attempted it. A successful disable with `rp_builtin_jobs_reload` blocks new Courier work immediately. The host retries busy accounts and cancels the route without payment when the return to Citizen succeeds. Re-enabling leaves the [job switch cooldown](JobSwitch.md) intact.

[Custody duration](CustodyPolicy.md) has no runtime command. Internal preflight checks this file separately from settings. A failed read blocks the attempt even when the previous duration remains stored.

Dedicated acceptance is pending for mixed paste rollback and staff composer privacy. See [building checks](../Property/BuildingModels.md) and [staff delivery](../StaffMessages.md).

### Apply Needs and food together

Review [both files offline](NeedsPolicy.md#check-needs-and-food-together) before replacing either one. The [dedicated host](../../Code/Roleplay/Core/Server/GameManager.Needs.Server.cs) attempts one [paired load](../../Code/Roleplay/Configuration/NeedsSetup.Server.cs) on the first eligible join per scene. Each absent file starts with its own defaults. An invalid file rejects the pair even if tracking is disabled. After an edit, run `rp_needs_reload` (host or admin) on the dedicated host: it rereads needs, food approvals and consumables together and applies them live; a bad file changes nothing. `rp_settings_reload` and `rp_shop_refresh` do not reread these files.

For tracking without inventory debits, set `Enabled` to `true` and leave `AllowV4FoodDebits` absent or false. A private `rp needs` fullness reply confirms tracking only. Even an eligible preview leaves inventory unchanged. Both flags must be true before the host can offer consumption, and the player must still confirm it.

**Before opting into v4, stop all writers and verify a matched full backup of server DATA**, including profiles, journals, receipts and configuration. Older readers reject v4 debit rows. Turning the switch off leaves those rows in place. Keep a compatible reader or restore the entire matched pre-upgrade backup, losing subsequent changes. See [backup and rollback](NeedsPolicy.md#back-up-before-allowing-version-4-debits) and the [Orchard Tray apple walkthrough](../Addons/Products.md#optional-food-inventory-example) for the separate shop and food approvals.

## Inspect a city event

After `rp_event_start`, run `rp_event_status` in the dedicated host console before using `rp_event_draw` or `rp_event_stop`. The summary shows seconds left, current attendance and waitlist counts against their capacities, willing attendees and draw state. A draw can be disabled, below its minimum, ready or complete. A capacity of zero means attendance is disabled.

Status skips stale sessions without removing them or promoting anyone. It reads the running event without loading the policy or notifying players. An expired event shows zero seconds until normal event cleanup clears it. An idle scene has no event.

## Review temporary chat pauses

Run `rp_chat_check_resume <number>` before `rp_chat_resume_number <number>` to see whether a file timeout would remain. Enter the digits without `#`. The preview works offline and leaves both restrictions unchanged.

Use `rp_chat_check_duration <number> <minutes>` to preview a new remaining duration without changing the pause or notifying the player. Enter the pause number without `#`. Shortening works offline. Extensions require a current active player and respect `MaxChatPauseMinutes`. A later file timeout still applies.

Run `rp_chat_pause_expiring [page]` for the earliest temporary deadlines or `rp_chat_pause_list [page]` for [pause number order](RoleplayChat.md#numbered-pauses). Both commands omit account IDs and leave deadlines unchanged.

Use `rp_chat_pause_history [page] [number]` in the dedicated host console to review the last 32 successful temporary pause changes, newest first, eight per page starting at 1. Each row shows the UTC action time, action, pause number and temporary deadline. Shortening and extending show the replacement number. Resuming shows the retired number and removed deadline. File timeouts remain independent. History omits accounts and messages and clears when the scene manager retires.

For example, `rp_chat_pause_history 1 27` shows the first page of retained changes for pause #27, including earlier and later numbers from the same pause. Use digits without a leading zero or `#`. Expired and resumed pauses remain reviewable while the requested number is in history. A missing number returns no matches. Check the active list before editing a pause.

## Inspect garage assignments

Run `rp_garage_list_owner_shared <SteamID64> [page]` in the dedicated host console to review one owner's live driver passes before reassignment. Each page shows up to eight matching vehicles, including parked cars and passes suspended by guest locks. Guest identities and return references stay private. Use `rp_garage_check_reassign` to check reassignment eligibility.

Use `rp_garage_inspect <vehicleId>` in the dedicated host console with the exact 32 lowercase hexadecimal digits from `rp_garage_list`. A single row shows the vehicle ID, approved model (`-` if unavailable) and assignment state. Assigned vehicles also show driver seat restrictions and any current session or timed pass. A lock can suspend a pass while its time continues to run. If the vehicle is unavailable, refresh the list and verify the ID.

Run `rp_garage_list_locked [page] [owner SteamID64]` in the dedicated host console to inspect current owner locks on active and parked vehicles, eight per page starting at 1. For one owner, use `rp_garage_list_locked 1 <SteamID64>` and repeat the same exact account on later pages. Invalid accounts are rejected. **Retained pass** means the lock suspends a current driver pass. **No current grant** means unlocking alone gives no guest access. The list excludes permanent owner-only seats and leaves locks, passes and occupants unchanged.

Run `rp_garage_list_owner_parked <SteamID64> [page]` in the dedicated host console to review one owner's parked vehicles. Pages start at 1 and contain up to eight matching roots. Unavailable approval counts and the first affected page refer only to that owner's parked vehicles. Reuse the same account wherever the console shows `<SteamID64>`.

Run `rp_garage_list_owner <SteamID64> [page]` to check one owner's assignments. For multiple vehicles, each page shows totals across all pages. Unavailable counts are included in their active or parked totals. A parked car still occupies a slot after approval is withdrawn. Inactive cars without a parking record count separately.

Use `rp_garage_list_owner_model <SteamID64> <modelId> [page]` to find duplicate assignments before reassignment. Both the exact individual account and the approved model must match. Enter the same account on subsequent pages where the console shows `<SteamID64>`.

Run `rp_garage_list_model <modelId> [page]` with an exact approved model ID to list up to eight assigned scene vehicles per page. The first page is 1. This read includes parked vehicles and leaves ownership and guest access unchanged.

For a [scene garage assignment](VehiclePrices.md#check-and-release-a-garage-assignment), run `rp_garage_check_unbind <original SteamID64> <root GUID>` to preview release. Only `rp_garage_unbind` with the same arguments rechecks and releases the active, empty vehicle.

## Return a player to Citizen

Use the dedicated host console in the active game scene. The [built-in policy](BuiltinJobs.md#operator-return-to-citizen) defaults to `AllowOperatorDemotion = false`. After an intentional opt-in and successful `rp_builtin_jobs_reload`, check `rp_settings_doctor`. Both `Modules.Jobs` and `Modules.Characters` must be enabled.

Use the player's exact decimal Steam account ID without leading zeros and the canonical ID of their current job, such as `drn.courier`. Keep the account private. Citizen is the destination, so `drn.citizen` is invalid as the expected job.

1. Run `rp_job_check_demote <account> <expectedJobId>`. Look for `Eligible for return to Citizen.` This checks eligibility without changing the role or reserving the result.
2. Only if the return is intended, run `rp_job_demote <account> <expectedJobId>` with the same arguments. The host repeats the checks. Success logs `Returned to Citizen.` and privately informs the player.

If you see `Job demotion unavailable.`, confirm the role and that exactly one active player matches the account. The player must be alive with a ready profile and no active delivery. Wait for any pending profile or salary operation to finish before checking again. A changed role requires a fresh review.

## Reset a session name

Use the dedicated host console only. Both commands require `Modules.Characters` and an active player with a ready profile. Set both `Enabled` and `AllowOperatorReset` to `true` in the character name policy to opt in. The [default example](character-names.example.json) leaves both off.

1. Run `rp_character_name_check <account>` for one active account. The response omits the account and name.
2. If a reset is intended, run `rp_character_name_reset <account> "<expected current RP name>"` with the exact current name. A changed name invalidates the request. Keep the command input private.

The reset clears only the session RP name and privately notifies the affected player. The Steam name and existing rename cooldown stay unchanged.

## Offline policy checks

Run these read-only scripts from the project root in PowerShell 7 with the [shared helper and dependencies](README.md#offline-script-dependencies). Use local copies. For example, `& ./Docs/Configuration/Compare-Settings.ps1 -Base ./Docs/Configuration/Presets/small-city.json` compares Small city to the shipped defaults.

| Script and walkthrough | Required inputs | Optional inputs | Outside this check |
| --- | --- | --- | --- |
| [Preview-FirstInstall.ps1](Preview-FirstInstall.ps1) · [Fresh city](FirstInstall.md#rehearse-a-fresh-city-offline) | None | `-Base` settings file, `-Map` override file | Loaded map, staff assignments, job eligibility and server DATA |
| [Compare-JobSpawnScene.ps1](Compare-JobSpawnScene.ps1) · [Job spawn upgrades](README.md#compare-job-spawns-across-map-versions) | `-Before` `-Candidate` local .scene files | None | Map identity, job availability and placement |
| [Inspect-JobSpawnScene.ps1](Inspect-JobSpawnScene.ps1) · [Job spawn inventory](README.md#inspect-job-spawn-markers-offline) | `-Scene` local .scene paths | None | Map mounts, job approval, physical clearance and spawn selection |
| [Compare-CustodyScene.ps1](Compare-CustodyScene.ps1) · [Map changes](CustodyPolicy.md#compare-two-authored-scenes) | `-Before` `-Candidate` local .scene files | None | Mounted content, transforms and placement |
| [Inspect-CustodyScene.ps1](Inspect-CustodyScene.ps1) · [Custody inventory](CustodyPolicy.md#inspect-serialized-scenes-offline) | `-Scene` local .scene paths | None | Mounted content, live placement, movement and authorization |
| [Compare-Settings.ps1](Compare-Settings.ps1) · [Presets](Presets/README.md#compare-private-copies-offline) | `-Base` settings file | `-Map` override file, `-All` for unchanged values | Launch map discovery and active settings |
| [Test-NeedsSetup.ps1](Test-NeedsSetup.ps1) · [Needs and food](NeedsPolicy.md#check-needs-and-food-together) | `-Needs` `-FoodApprovals` complete policy files | `-Project` local addon .sbproj files (PowerShell 7.4+ on Windows) | Mounted products, runtime state and item use |
| [Compare-NeedsPolicy.ps1](Compare-NeedsPolicy.ps1) · [Needs policy](NeedsPolicy.md#private-offline-preflight) | `-Before` `-Candidate` complete policy files | None | Active settings, hunger sessions and gameplay |
| [Compare-BuildingBurst.ps1](Compare-BuildingBurst.ps1) · [Building burst](BuildingBurst.md) | `-Before` `-Candidate` separate burst policy files | None | Main settings, live account usage and available capacity |
| [Compare-BuildingModels.ps1](Compare-BuildingModels.ps1) · [Model filter](BuildingModels.md) | `-Before` `-Candidate` model policy files, `-ModelPaths` canonical .vmdl paths | None | Asset availability, native placement rules, burst limits and quotas |
| [Test-JobSetup.ps1](Test-JobSetup.ps1) · [Combined job setup](README.md#check-a-complete-job-setup-offline) | `-BuiltinJobs` `-Approvals` `-AgendaApprovals` `-Salaries` `-Tax` `-Definitions` (.drnjob) `-Briefs` (.drnbrief) | None | Compiled jobs, module state, occupancy and player eligibility |
| [Compare-JobApprovals.ps1](Compare-JobApprovals.ps1) · [Jobs](README.md#compare-private-job-approvals-offline) | `-Before` `-Candidate` `-Definitions` (.drnjob) | None | Compiled jobs, occupancy and admission |
| [Compare-JobAgendaApprovals.ps1](Compare-JobAgendaApprovals.ps1) · [Agendas](JobAgendaApprovals.md#compare-local-reviews-before-reloading) | `-Before` `-Candidate` `-Briefs` (.drnbrief) | None | Active jobs and the host’s retained reviews |
| [Compare-LawTemplateApprovals.ps1](Compare-LawTemplateApprovals.ps1) · [Law reviews](LawTemplateApprovals.md#compare-reviews-offline) | `-Before` `-Candidate` `-Suggestions` (.drnlaw) | None | Mounted suggestions, configured law limits and enactment |
| [Compare-ProposalApprovals.ps1](Compare-ProposalApprovals.ps1) · [Proposal reviews](README.md#compare-proposal-reviews-offline) | `-Before` `-Candidate` `-Proposals` (.drnpoll) | None | Mounted polls, voter eligibility and ballot state |
| [Preview-Clinic.ps1](Preview-Clinic.ps1) · [Clinics](README.md#clinic-sites) | `-Path` to a local clinic policy | None | Map availability, safe placement and treatment eligibility |
| [Preview-CityEvent.ps1](Preview-CityEvent.ps1) · [City events](README.md#city-event-promotions) | `-Path` to a local event policy | None | Live attendance, promotions or draw consent |
| [Preview-Activity.ps1](Preview-Activity.ps1) · [Private reminders](README.md#private-activity-reminders) | `-Path` to a local activity policy | None | Live movement, reminder delivery and job changes |
| [Preview-RoleplayChat.ps1](Preview-RoleplayChat.ps1) · [Chat](RoleplayChat.md#preview-an-opt-in-whisper-range) | `-Path` to a local chat policy | None | Host state, player positions and recipients |
| [Preview-Salary.ps1](Preview-Salary.ps1) · [Salary](Salaries.md#preview-one-interval-offline) | `-Salaries` and `-Tax` files, `-JobId` | `-ActiveJobIds` supplied list | Actual job eligibility, balances and payments |
| [Compare-VehiclePrices.ps1](Compare-VehiclePrices.ps1) · [Vehicles](VehiclePrices.md#compare-local-copies-offline) | `-Before` `-Candidate` `-Definitions` (.drnveh) | None | Model loading and listing availability |
| [Compare-PropertyPrices.ps1](Compare-PropertyPrices.ps1) · [Property](PropertyPrices.md#compare-private-copies-offline) | `-MapId` `-Before` `-Candidate` `-Definitions` (.drnprop) | None | Loaded map, scene markers and ownership |
| [Compare-FoodApprovals.ps1](Compare-FoodApprovals.ps1) · [Food](FoodApprovals.md#compare-two-approval-files-offline) | `-Before` `-Candidate` `-Definitions` (.drngood) | None | Pack discovery and item use. |

`-Before` and `-Candidate` name complete previous and proposed policy files. Pass the proposed local asset paths as an array to `-Definitions`, `-Briefs`, `-Suggestions` or `-Proposals`. Use `@()` for an intentionally empty list. Check every reported mismatch, including unchanged rules.

For building burst, compare the [default example](building-burst.example.json) with the [small policy](building-burst.small.json). Expect `MaxRoots` to change from 50 to 8 and `WindowSeconds` from 5 to 10. Both files must exist. Omitted fields use defaults independently in each file. Use `{}` to model a reset.

```powershell
$d = './Docs/Configuration'
& "$d/Compare-BuildingBurst.ps1" -Before "$d/building-burst.example.json" -Candidate "$d/building-burst.small.json"
```

For the model filter, pass an array of resource paths. `Blocked` overrides membership in `Allowed`. With no `Allowed` field, an unblocked path is `Unrestricted`. An empty `Allowed` array denies every path. `Changed` compares the reasons, so a move from `Unrestricted` to `Listed` keeps both permission columns true. Those columns describe this filter alone.

```powershell
$d = './Docs/Configuration'
$paths = @('models/construction/wheels/wheel_race.vmdl','models/construction/wheels/wheel_smooth_24.vmdl','models/example/bench.vmdl')
& "$d/Compare-BuildingModels.ps1" -Before "$d/building-models.blocked.json" -Candidate "$d/building-models.example.json" -ModelPaths $paths
```

No script queries the host or applies a policy. Place reviewed files at the paths in the [host matrix](#dedicated-host-command-matrix) and follow the listed apply method. Neither Needs nor food approvals has a live reload command.

## Player checks

Use the player console in a play scene. Opening a panel does not confirm a connection, job approval or successful request.

| Local command | What to check |
| --- | --- |
| `rp_help` | Open the city guide and search by topic or command. Selecting a result opens a topic. Use **J** for Jobs or **N** for Notices. The spaced `rp help` requests basic command help from the host. |
| `rp_menu` | The Jobs picker needs the current scene’s game manager. It can show Citizen and Courier even when Courier is disabled. With no active connection, choosing **Status** should leave the picker open with connection guidance and send nothing. |
| `rp_notices` | Browse public mounted notices offline without aiming at a board. **Read nearby board** requires a live session. Offline, expect connection guidance and no request. |

After connecting or reconnecting, reopen the relevant panel. Wait for a ready profile and enabled Characters. Space host requests at least 0.25 seconds apart. Check private replies (**P**).

- **Needs.** Run `rp needs` for private fullness or `Needs are disabled.` With tracking enabled and an eligible held apple, pass the action as one argument with `rp "food orchardtray.apple"` for a preview only. Neither command confirms consent to v4 debits. See [paired policy checks](#apply-needs-and-food-together).
- **Jobs.** `rp status` and `rp help` work with Jobs disabled. Built-in job changes and route actions require Jobs and a living, spawned player. To start or deliver, the player must be a Courier with Courier and Economy enabled. After reconnecting, request fresh status before retrying. For addon openings use `rp_job` with Jobs enabled. The host applies [addon approvals](README.md#optional-addon-job-approvals) with `rp_jobs_refresh` separately from built-in availability.
- **Courier destination.** With an active route, run `rp status` and check private replies (**P**) for `Drop at` coordinates. `ShowDestination` controls only the private indicator for the route holder. Hiding it leaves the console coordinates, Courier access, delivery checks and payment unchanged. `rp_builtin_jobs_reload` does not reload this indicator setting.
- **Gestures.** With Characters and Communication enabled, set [`Enabled`](gestures.schema.json) to `true` in the gesture policy. As a living player, try `rp "gesture wave"`, `rp "gesture nod"` or `rp "gesture cheer"`. Allow `CooldownSeconds` (1–60) between gestures. Other eligible living players within `Range` (1–480 world units, including the boundary) receive private text. `Gesture performed.` can appear even when nobody is in range.
- **Notices.** With Communication enabled, a living player can aim directly at a [marked board](../NoticeboardInteraction.md) within 110 units of the eyes and run `rp_read` without arguments, or keep aiming and choose **Read nearby board**. The marked collision target must be the first visible hit on the single loaded launch map. The host rechecks the board and reading rules before sending a private notice. Local browsing does not verify map placement.
