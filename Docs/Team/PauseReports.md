# Pause reports (2026-12-18)

Each role's status at the pause, as reported to the Coordinator, plus the Coordinator's rulings on the plan gaps they raised. Release Audit reads this into Status.md. Owner: Coordinator.

## Rulings on gaps raised
- **Police job:** yes. Server v2 adds `drn.police` (no job salary, wages from the Police Department; reached only by going on duty), and Business links it to the Chief and Officer roles.
- **Government premises:** never for sale. Property (Server v2) and Downtown refuse a sale of any title tied to a city department.
- **Activities rewards from the treasury:** Business adds a rewards budget line with a daily cap, configurable, default modest. The Mayor can change it inside the bounds.
- **Driveable ambulance and service van:** Settings (Vehicles) makes them vehicles, using Assets' models. Medical and Services use them.
- **`Assets/UI/weapons`:** owned by Assets, which made the icons. The rest of `Assets/UI` keeps its owner.
- **Breakable glass with wrench repair, and roll-up shutters:** in Downtown's scope, after the window and door rebuild.
- **Which building is which:** Downtown decides during the scouting pass and records it in `Docs/Places.md` with Places & NPCs. No user decision needed.
- **Dev switch to turn Building off:** Protection adds one (dev session only).
- **Material swatch placeholders and per-tool settings completeness:** UI Tools owns both. Every allowed tool's settings are checked; swatches without a colour texture use a glyph.
- **Q Utilities undo list, Dupes rename, Party key and new Controls rows:** QA adds UI-Matrix rows.
- **CityHelp retirement (Ph11):** one row per remaining CityHelp area, owned by Client UI with matching QA retirements.
- **Business log from the ledger:** Business reads money history from `IBusinessLedger.Recent`.
- **ATM and transfer fees:** go to the city treasury (Business adds `BusinessEntryKind.Fee`/`PayFee`, Banking routes them).
- **Uncertain bank writes:** Banking saves pending ones so they survive a restart.
- **Cash drop model:** Assets makes a cash bundle model; Banking uses it.
- **Job equipment slot in the dev session:** Server v2 adds a dev job gear item so the Job slot can be seen.
- **Right-click menus on item tiles:** not wanted; the buttons cover the actions.
- **Inventory capacity:** Server v2 sends capacity, and UI Inventory shows it (UI-Plan §10).
- **Status effects from other modules:** Survival turns `DrnSurvival.Effects` into a shared `DrnStatusEffects` source that Medical and others can add to; HUD draws all of them.
- **Tooltips and colour picker:** Theme owns `DrnTooltip` and `DrnColorPicker` as shared components.
- **Theme gallery check:** through the Screen Check runner (Theme writes `screenchecks/theme.md`).
- **Forcing loading and error states in the dev session:** every page owner adds a dev way to force them (UI Commerce first, for Business and the ATM).
- **Vehicles driven into fixture NPCs:** Physics Safety ghosts them.
- **`.shader_c` restore after editor turns:** Shaders v2 runs the watcher; the old Shaders session is retired.
- **NPC outfits:** Assets owns every outfit prefab, including resident.
- **Calling EMS by phone:** there is no phone. The menu's Call EMS button, the death card and witness calls cover the plan's "phone" route. A phone is out of scope unless the user asks for one.
- **Medical UI-Matrix rows:** QA adds the treatment screen, the downed card and the offer card.
- **Store trades in the UI:** UI Commerce adds an "Offer to player" button on the staff store screen, which calls Stores' trade. The 60 s offer time and the 200-unit trade distance become config keys (Stores and Settings).
- **Store addon API:** Stores builds `DrnStoresApi.RegisterSite/UnregisterSite`, then Addons wraps it as `Rp.Stores`.
- **Car lot display:** Stores builds the display cars and bollards, using Assets' props.
- **Help facts:** UI Home owns Help's text. Each module owner tells UI Home when a default or rule changes, and Release Audit's hourly sweep flags Help sections whose module changed.
- **UI-Plan additions** (Release Audit adds them as rows): favourites saved per account, the uniform-locked Character state, and City news, Call EMS and the Activities card on Home.
- **City map:** UI City builds a drawn top-down map tab in City, alongside the Places list. It shows Places pins, the player's position and facing, and an EMS call pin for paramedics. The plan's "directory and map" stays. Assets renders the map's overview image if one isn't shipped.
- **HUD left column:** HUD turns the objective, Activities chips, party card and vitals into one shared left-stack container, so they never overlap at 130% or 4:3.
- **Emergency banner:** HUD draws a top banner for Government's emergency states. Government sends the state.
- **Sanctions:** Staff Admin builds a sanctions service and UI: warn, mute, kick, and ban with a duration, each checked against rank and audited. Scoreboard's Kick and Ban buttons call it.
- **Offline player lookup:** Staff Admin adds lookup by SteamID with history and sanctions.
- **Editing the map list in game:** Staff Admin adds it.
- **Diagnostics:** Staff Admin adds network in and out and memory figures where the engine exposes them, and says plainly what it can't show.
- **Staff desk tab row:** Scoreboard adds the optional Switcher parameter, so there's one tab row.
- **Read-only report lookups:** Server v2 gives them a looser rate limit.
- **Detained players' weapons:** Server v2 holsters and blocks weapon use while a player is in custody. Their items are kept and come back on release.
- **Warrants and wanted list:** Government builds them (issued by police or the Mayor, with expiry and audit); Scoreboard and HUD show them.
- **Emergency effects:** Government adds configurable rules per emergency state, such as a curfew (outdoors fines) and a lockdown (doors of city buildings locked, spawning limited). Off by default per server config.
- **Police equipment:** Government adds handcuffs (arrest by use, in range, police on duty only) and a non-lethal baton. Assets supplies models from Facepunch or cloud assets. Arrests no longer need the menu.
- **Jail capacity:** cells hold two each (configurable), and Downtown adds more cells if the survey finds space.
- **Event registration, attendance and contracts (UI-Plan §26):** Activities owns registration and attendance for events. Business owns contracts, as a business-to-player job agreement.
- **Civic contract tests:** QA makes `Contracts/Civic/Custody.cs` run on Windows PowerShell 5.1.
- **QA split:** QA v2 keeps the core suites (Client, Gameplay, Commerce, Banking, Configuration, Settings, DevSession, Property, Protection, BuildAccess, Addons, Contracts) and `Docs/QA` (UI-Matrix, LocalRun). A new **QA Modules** session owns the module suites: `ServerTests/{Business,Stores,Medical,Services,Government,Places}`, plus new ones for Parties, Activities, Staff Admin, Physics Safety, Survival and Communication.
- **PowerShell 7:** not required. The contract suites are ported to Windows PowerShell 5.1, so any server owner can run them with what Windows ships.
- **Startup lobby (hosting risk, H1-02/H1-05):** upstream Sandbox's `GameManager.OnHostInitialize` creates a public 32-player "Sandbox" lobby that survives the host leaving. Sandbox Core adds patch 0002: a host-start lobby hook that lets DarkRP Next supply or veto the lobby config. It changes nothing on its own, and is re-applied by the update script. Platform & Release adds DarkRP's handler, which applies Plan.md's policy: only the guarded startup lobby, no player hosting or migration, and the lobby is destroyed when the host leaves. Platform & Release also ports the hosting contract (`hosting.mjs`) to PowerShell and adds it to PreReport, because node isn't installed.
- **Addon replacement IDs and content list:** Addons adds explicit "replaces <id>" declarations, approved by the operator, and a staff addon and content list API and command. Staff Admin shows it.
- **Runtime data out of `darkrp/`:** Activities (activities-state), Staff Admin (staff-audit), Stores (shelves and stock) and Services (posts) move their runtime data to `drn_*` folders, with a read-once migration.
- **Disable built-ins by ID:** Stores adds a disabled-products list and Settings adds a disabled-vehicles list.
- **Staff settings tools:** Staff Admin wires preview, status, reload, the module list and live settings, with rank checks and audit.
- **Party chat:** Communication owns it, as the party channel. Server v2's stopgap is retired when it lands.
- **Chat wiring (`/p`, `/b` and the speech pulse in `GameManager.Chat.Server.cs`):** Server v2 adds a chat channel hook that Communication registers into. Server keeps the chat file; Communication owns the channel logic.
- **Multiline text field:** Theme adds a `DrnTextArea`, used for letters, notices and the Mayor's announcements.
- **Event messages:** Government (elections, emergencies, laws) and Activities (events, draws) post through `DrnCommsHost.PostEvent`.
- **Old postcards:** Communication moves them onto letters and retires the old ones.
- **Recipients only:** a LocalRun row checks that only the intended recipients receive a message.
- **D-73 live backups:** yes. Ops builds online backups that flush the journals and copy a consistent snapshot while the server runs, with no pause command.
- **D-78 transfer cost independent of history:** accepted (see Rulings.md, "Transfer history cost"). Server v2 builds it from Ops' prototype c0a8eb5.
- **P-01 Codex Board.md:** retired. Status.md is the only tracker; Release Audit puts a pointer at the top of Board.md.
- **U4-09 (UI-Plan §23 extra economy):**
  - **Shipments:** built. Stores' wholesale stock arrives as a shipment crate, delivered by the courier company or collected at the depot, and Services and Stores share the work.
  - **Collectible currency and production:** stay hidden and disabled, as §23 allows ("keep unavailable economic systems disabled until their own gameplay requirements are satisfied"). They are out of scope until the user asks for them.
- **QA Modules:** started at resume, as ruled above.
- **Finding party members:** the nameplate mark, HUD card and roster, plus party-member pins on the City map.
- **Scoreboard UI-Matrix rows (police, party, Away, the Staff admin tab):** QA adds them.
- **Keys tool:** Downtown makes the Keys tool its own weapon prefab, so Sandbox's Re-equip Last restores it cleanly. Server v2's guard keeps tolerating non-prefab tools.
- **Dedicated staging:** StageDedicated.ps1 stages into `%TEMP%/drn-platform/`, never `.drn-data/`.
- **Public release IDs:** stay `local.*`. Choosing a public org is a "decide" row for the user, needed only before publishing.
- **Return to Citizen:** Server v2 adds a return-to-Citizen API, which Activities uses for AFK.
- **Activities metrics:** Services (repairs, fares) and the courier deliveries call Activities' metric hook.
- **Sandbox Core paths:** Sandbox Core owns `Tools/Update-Sandbox.ps1` and `Tools/SandboxCore/**`; recorded in CLAUDE.md.
- **Upstream updates after a Steam s&box update:** PreReport records the installed Sandbox upstream package hash and warns when it changes. Sandbox Core then runs `Update-Sandbox -Mode Apply` (with its patches) the same day, and reports to the Coordinator.
- **Seeing the tool gun on a granted prop:** a Screen Check shot if the dev session can grant, otherwise a LocalRun row with a second player.
- **Job loadouts:** Server v2 adds a per-job loadout model (weapons and items given on duty, taken back off duty, never droppable), configured by server owners. Police is the first user.
- **Custody spawn:** Government gets a `TryCustodySpawn` hook from Server v2, so a detained player who respawns goes back to their cell.
- **Service van and ambulance placement:** Services places the service van at the garage and courier depot, and Medical places the ambulance at the EMS station, once Downtown has surveyed the sites. They become drivable per the earlier ruling.
- **Service places on a map:** the City map tab (UI City) shows them.
- **Founding service businesses:** Business checks its founding flow for garage, taxi and courier types, and QA Modules tests it.
- **Service fees:** set on Business's page. Services needs no page of its own.
- **Prop protection gaps:** Protection's Plan.md audit confirms or clears staff ownership transfer, releasing the batch-limit reservation on failure, and freezing a player's props on disconnect with a restore on reconnect. Each one confirmed becomes a row.
- **Prop cap regression (H2-01):** priority 1 at resume. Since the upstream reset 54b4c49, `RpConfig.MaxProps` isn't enforced. Protection sets Sandbox's public `LimitsSystem.MaxPropsPerPlayer` from config (the stricter of MaxProps and `sandbox.limit.props`) on host start and on every settings reload, from our side with no Sandbox edit. QA pins it, and `BuildingLimits.md` stays true.
- **Grants reaching the tool gun (H2-04):** closed by the `OnAccessDenied` listener calling `PropProtection.GrantsAccess`. Priority 1 at resume, together with H2-01.
- **Red suites on HEAD (ca2fbe7):** fixed first at resume.
  - **DevSession:** fails in UI City's `Pages/City` dev files. UI City puts the City page Dev hooks under `#if !SERVER`.
  - **Configuration:** fails at `NeedsChecks.cs:195` (move percents outside 25–100). QA v2 re-pins it, because Survival e7eaa05 split the range check across lines.

## Reports
### Business
- **Committed:**
  - 9a2f95d, 91b7ec3, 3db6bc8, 085bf68;
  - a264915: ChargeService, OfType, CreditService, open roles and JoinOpen, openings and apply reads, BudgetChanged, refuel;
  - 64bd9f5, 7df7019, da7c204, 5ecd176, 9e3fa12, 1742289.
- **Not seen:** nothing seen in the editor or a live run. The offline harness (about 95 checks) passes.
- **Open:**
  - QA's permanent checks for the gaps;
  - the log reading the ledger;
  - live two-player checks.

### UI Tools v2
- **Seen** (04e54c2): material grid, tool sheet toggles and pickers on Builder, Slider and Light; rope end to end, except the physical click.
- **Not seen:** 69a81f4, the C card city handling (1eb1194, c0a0fd0, 55d5579), 24705f1, 35a8db3.
- **Open:**
  - UI-Matrix sizes, scale and themes for the tool sheet, wheel, pick layer and C card;
  - the rope click local-run row;
  - swatch placeholders;
  - the DrnSelect and DrnToggle swap;
  - checking every allowed tool's settings.

### UI Spawn v2
- **Committed, not seen:** bf08b4f (undo list), 92b52aa, 6226e91, d3a0ab3, f474aeb, ba426f1, 278255d, 64f66c3 (shot list).
- **Open:** the Q polish pass after shots.
- **Needs the local run:** limit line and locks, Building-off locks, the Z key, a real dupe copy.

### Assets v2
- **Committed, not seen:**
  - store props 7de1a0b and 66379a6;
  - 11 NPC outfits (bbe9ca0, f0dfcd1, f4915f5, f90d309);
  - window materials c4b7d6e, 1bb8870 and 6d66ad4;
  - ambulance and van c8826f0;
  - icons de19685;
  - buggy eb25451.
- **Never compiled:** the ATM (baf64fc).
- **Open:** editor load check #4, the live failed-compile scan, glass tuning.

### Client UI v2
- **Committed, not seen:** bddce7a, 23c4bb4, 57dbf63, e14e995, 8399d52, e15e370, f07e352, 6e84ce1, 619439d, 6001af5, 7386d00, e47c8e1, 0cdc0dd, 8c2fb4d (about 4,250 dead lines), 6319b70, 937b016.
- **Open:**
  - CityHelp retirement, about 14,450 lines left;
  - the Client suite blocked at FinderChecks.cs:57;
  - DowntownServices points still waiting on Places.

### Downtown
- **Done:** 476b255, d08787e (seen), e64a023, 106ee2b, 1a5100c, c754ee5 (DXRP-Openings.md).
- **Not seen:** fadf3f2, 2633410, the custody markers and cell locks.
- **Open:**
  - the door and window rebuild on map parts (needs the #2c inventory and the glass verdict);
  - scouting real sites for Stores, Banking, Places (6 posts), Medical and Communication;
  - the window re-shoot;
  - the door013 revision jump.

### Banking v2
- **Committed:** 5b0192b, 31c9eec, c4e3901, 1009ecd, bfccd97, 1140909; docs 41a2cd3, 1c26530, f9ad651, db4200b.
- **Not seen:** the ATM, cash on death, cash and bank on the HUD, the teller desk ATM, line of sight, the retry and the drop log.
- **Open:**
  - ATM sites, waiting on Downtown;
  - editor turn #5;
  - QA's two ledger checks;
  - teller range 160 against ATM range 96, accepted.

### UI Commerce v2
- **Committed, not seen:**
  - Business page: 86ac7ed, 5bb38d2, aba4cb0, 0facc15, bdfd099, 82d4fc5, 5717f9f;
  - store counter: 373ea79;
  - ATM: ebfa7f7, 6f52d44, a20608f;
  - Jobs openings: 32596e4;
  - shot list: 971ba07.
- **Open:** shots, then the UI-Matrix rows; Shop and Jobs re-shoots; second-player checks.

### Theme v2
- **Committed, not seen:** b6848f5, 4b6a6c0, a877b09, 275ff85, 7af4d17, 7517c6e, 31d8a0f, ba57dbc, 5446169, 101b606.
- **Unverified in the engine:** the `onrightclick` event name, Escape closing a popup first, overlay order over the Q menu, the viewport fix.
- **Open:** a gallery check at every size and theme; controller navigation in popups; tooltips and a colour picker.

### Physics Safety v2
- **Committed:** f5ab8ea, 6ed9cf0, 915692b, c2871c1.
- **Not seen:** every `rp_dev_physics` case. The main risk is whether ghosted props draw see-through.
- **Open:**
  - two-player physgun, prop-kill, surf and climb;
  - reloading settings on a dedicated host;
  - the client-held throw clamp;
  - vehicles driven into fixture NPCs.

### UI Inventory v2
- **Committed, not seen:** 3214ae1, 5c70a8a, 5e4d98b, f17f665, aac0fe1, 3070891, c54d503, ab8a616, 14d0784, 94cb85e. The main risk is CSS aspect-ratio.
- **Open:** shots; real keys and mouse drag; dropped-item pickup; QA's 9-point list.

### Places & NPCs
- **Committed, not seen:** 8c8b806, 045d522, 4500de3, 0a7b163, 0e8e29e, a3878c3. Built-in posts: greeter, job centre, garage, teller, City Hall desk.
- **Open:**
  - final positions, which wait on Downtown;
  - removing the legacy greeter, DowntownServices and the courier indicator once the NPCs are seen;
  - QA's Places suite update to 5 posts;
  - Architecture kind 6.

### Survival v2
- **Committed:** 123813a, e7eaa05, 72b1ef8.
- **Not seen:** the vitals states and chips, consuming items, the dev commands.
- **Open:** sprint and jump drain with real keys; reload on a dedicated host; reconnect memory is lost on restart (documented).

### Screen Check
- **Committed:** b2ad102.
- **Shot lists in:** 11 of 15. Missing: HUD v2, Scoreboard v3, Parties, Medical.
- **Not done:** no shots yet.

### Shaders v2
- **Committed:** 512f92a (drn_glass plus a test material).
- **Not seen:** no render yet.
- **Open:** the glass side-by-side turn, then commit drn_glass.shader_c. Void panes need a backing whichever glass wins.

### Medical
- **Committed, not seen:** 619f62b, a5b39a8, aa6160f, 8a80598, 2622abf, ba1f442, a0d174a, 4d47608, plus partner work across Business, Server, HUD, Commerce, Home, City, QA (dd07274, 64 checks), Settings and Assets.
- **Open:**
  - the Screen Check list;
  - UI-Matrix rows;
  - doctor post and EMS station sites (wait on Downtown);
  - placing the static ambulance;
  - QA's MedicalPolicy.Parse checks.

### Stores
- **Committed, not seen:** Business-Plan §2 steps 1–5:
  - a4d5f83, b53d414, 902bfb7, fc530ff, 5149efc, 82863a5, 8458493;
  - car dealer: dc5ae26, 9a3addc, 14e95a1, c025a97;
  - aa8638d, 9a8822f, 6ffa7aa, e3c95c0, f376fe5.
- **Checked offline:** QA's Stores suite passes 91 checks.
- **Open:**
  - default downtown sites (need a re-scout);
  - car lot display;
  - the addon API;
  - a dev car store and trade path;
  - Architecture rows;
  - QA for the stock RPCs.

### Addons v2
- **Committed:**
  - 7254079, efcb85b, 5493531, 968ceee, 2b318f5, f48167b;
  - 891175f, 41b72d3, fe0ad98, 41a3c78, 8ac80f9, 42bd445;
  - 56d0c1f, 92ced5a, 6a34142, c14ed8f, 03408a3, dabfa3d.
- **Not seen:** greeter, noticeboard, vehicle prefab, startup re-shoot, ballot states, the examples.
- **Open:**
  - the whole Plan.md developer API scope: Rp conventions, registry checks, Workshop support and hotload, the three proof addons, packaging with Platform & Release;
  - removing the old greeter;
  - QA's F-key stubs and the leftover VendorBinding lines in the check scripts.

### UI Home v2
- **Committed, not seen:**
  - Character: c83f970, 2a86942;
  - Home: 13f7faf, 3aa6cc6, 1ed5512, d376e6c, b8b2c7c, 68626f8, de569b6;
  - Help: 2d59655, 7d79d68, d69f4bd, 25738bd, fef1014, de21833;
  - shot list: dc27502.
- **Open:**
  - the uniform-locked state (waits on Server v2);
  - accepted Apply and rename on a dedicated server;
  - Help facts for the new modules.

### HUD v2
- **Committed, not seen:**
  - hotbar: 0b81aab, a687f97, b031caf;
  - 2ecd722, b2186f4, 7e42308, 8b58052;
  - cards: custody 48f725d and dbc7760; NPC notice bc7a930; medical 5753013, 2be79a9 and 570e66e;
  - survival: 4021e97, aaf6368;
  - objective 4c54115, party 33051b2, AFK 3a2b36a;
  - shot list: c604bb4.
- **Open:**
  - removing the courier indicator;
  - dev commands for the limp ride and Activities states;
  - real-key checks.

### UI City v2
- **Committed, not seen:** 37597dc, 85e6069, 0280b12, 79c270a, bacd93e, 4aa7ece, 61655f5, 64383d8, 3e1d370, 10657a8.
- **Open:**
  - the Property page for building groups (blocked on Downtown's groups and Server's door-rights API);
  - the Notices split;
  - second-player checks;
  - confirming the permit desk switch.

### Staff Admin
- **Committed, not seen:**
  - 82e2d48: groups, audit log, spectate and free cam, live settings, maps, diagnostics, page;
  - 0c95a0c, 7854122;
  - bd9970e: the staff camera blocks;
  - the shot list, renamed to `staff-admin.md`.
- **Open:**
  - the Switcher parameter;
  - the looser rate limit for report lookups;
  - UI-Matrix rows and QA contract tests;
  - dedicated-server and two-player checks.

### Government
- **Committed, not seen:** cf203bb, 42ec14e, eea3c06, 77e8123, 26adc9f, 0614f5e, 37bacea.
- **Checked offline:** QA Government suite 436aa3c, 83 of 83; LocalRun rows 68–80.
- **Not seen:** elections, Mayor actions, fines, the arrest-to-release flow, permits, persistence.
- **Open:** the police job and its JobId; the police desk NPC; the custody contract test.

### Activities
- **Committed:** 1b16448, 70c6606, 36842c2, dbced29 (14-shot list).
- **Payouts:** live since 9e3fa12.
- **Fixed on HEAD:** PreReport is clean for Activities (1e0e017 adds its Architecture section).

### QA v2
- **Committed:**
  - 6539ebc, fa17d7e, 61e756e, fb6483d, ec93704;
  - suites: 52726dc, 74f7fa8, dd07274, 436aa3c, a1734a8;
  - 62a5472, 917a341, 849dd6d, 52e57c4.
- **Results on HEAD:** 12 of 14 suites pass. The two that fail are Configuration and DevSession, both broken by Activities.
- **Can't run here:** the contract suites that need PowerShell 7, and the Downtown contract.
- **Backlog:** requested tests for about 15 roles (see qa-v2-handover.md).

### Parties
- **Committed, not seen:** d360153, ad9df9b, 3765d85, 4ef88c6, d1f835b, dfdc94d.
- **Checked offline:** about 35 rule checks pass.
- **Open:**
  - door rights and party chat;
  - a permanent QA suite;
  - Sandbox's tool gun, after the hook and its listener.

### Scoreboard v3
- **Committed, not seen:** e772a66 plus its follow-ups, 7e97d20, 12c75d5, 3373d6c, 34d4754, ed3c3c1, f25c80f, 3cfef2a, 2b1d851.
- **Open:** shots; second-player and dedicated checks; one Staff admin tab row.

### Settings v2
- **Committed:**
  - Garage: 6f22dcb … 3b93f5b, **seen** in 58d1da6;
  - 5a2df00, 89af084, a895a91, 903814e, 1649eed, 85a1832, a2abda1, 71304e3, 1314373, 0f9f03b.
- **Operator configuration audit:** 2 items met, 4 partial; the gaps are in the rulings above.
- **Not seen:** engine-key rebinding, the drop key, live settings, UniformRequired.

### Server v2
- **Editor turn #2b done.** Evidence in `Docs/Team/evidence/server/` (c51e0fd). **Seen:**
  - the starting loadout: physgun and toolgun only, on first spawn and on a forced respawn, with no camera, crowbar or pistol;
  - an owned pistol kept across a respawn;
  - item drop and pickup;
  - the drop key refused for the physgun and dropping the held pistol.
- **Fixed after the turn, not re-seen:** the guard now ignores non-prefab tools (Keys).
- **Not seen:** a dedicated server, a natural death, a second player, the real G key.
- **Next:** the police job.

### Platform & Release
- **Gap list:** platform-release-gaps.md, in the notes folder.
- **Open:**
  - the client artifact check;
  - the stale hosting contract (node isn't installed);
  - whether the upstream lobby caps a dedicated server at 32 (a LocalRun row);
  - release IDs;
  - StageDedicated gaps.

### Sandbox Core v2
- **Committed:**
  - a1618a1: one-command upstream update;
  - eedd662, 937355e;
  - c9b26e0: patch 0001, `OnAccessDenied`.
- **Check:** 0 files edited, 0 missing, 0 added beyond upstream plus one patch.
- **Not run yet:** PreReport -Tests, a full update rehearsal with the patch, and a stale-patch stop test.
- **Open:** Protection's listener; QA tests for the hook; `Source` left out.
- **Server v2, full pause status:**
  - **Committed:** 74ed911, fdf0f3a, b2dff90, c51e0fd, c47eb55, 98663d1, b3b4acd, 5291ce5, b4043b0.
  - **Queue at resume:**
    - the police job;
    - applying UniformRequired;
    - party door rights;
    - the transfer verifier;
    - retiring the old courier route and AFK reminder;
    - TryReturnToCitizen;
    - the custody spawn hook;
    - job loadouts.

### Services
- **Committed, not seen:** all of Business-Plan §3 Services: d3097fa, 3191d46, b9e149d, 1ae4b51, f473605, 809ff29, 56712ec, ef1d75f, 91341ef, 59b0130.
- **Checked offline:** the Services suite passes.
- **Open:**
  - shots;
  - LocalRun rows 81–83;
  - service posts on the map;
  - retiring the old courier route (with Server v2 and HUD).

### Protection v2
- **Committed, not seen:**
  - b6d7d94;
  - 20b3667, db55dd4, 443b727, 337980e;
  - f7f6755, afc6b5d;
  - ecf9cec, 369aed6, d9d5fc4.
- **Checked offline:** Protection passes 363 checks and BuildAccess 100.
- **Open:** the `OnAccessDenied` listener (about 20 lines) and the Plan.md prop-protection audit.

### Communication
- **Committed, not seen:** 53e50a7:
  - private messages, with an inbox, block and mute;
  - letters and mailboxes;
  - party, business and job channels;
  - bulletin boards;
  - event messages;
  - the speech indicator API;
  - the Messages page.
- **Compiles:** client and server, 0 errors.
- **Waiting on:**
  - Client UI: the rail entry;
  - Settings: a Messages key;
  - HUD: badges and the board preview;
  - Scoreboard: the speech mark;
  - Assets: models;
  - QA Modules: a suite;
  - Places: sites;
  - Server v2: the chat hook.

## Rulings after the resume (2026-12-19)
- **Running beside the user's editor:** user, "Yes, run alongside". See CLAUDE.md and 8a0459e.
- **U4-05 shop quantities:** add a quantity to the quote for stackable items (food, drink, ammo, materials), within the stock limit and the player's capacity. Single-unit items (weapons, gear, vehicles) stay at 1. Built by Server APIs.
- **Taking load off Server:** a new Server APIs role builds the client-facing request APIs as new files: U4-02 job detail, U4-07 receipts, U4-05 quantity, R-35 uniform flag, U4-11 property access list, U6-10 kill broadcast. Server v2 keeps D-78, then R-13 (fees in CompletePayment), H1-02 (dev CreateLobby), R-49 and R-71.
- **C-01 and C-03 chat filters:** `Modules/Communication/Server/GameManager.Chat.Server.cs` is already Communication's path, so Communication adds the mute, block and spoke filters itself.
- **Two-player and dedicated checks:** the released s&box can't join a dedicated server running an unpublished game. Platform & Release looks for a local way first (a local package, LAN or offline join, a second client against an editor-hosted session). Publishing even an unlisted build is the user's call, never done without asking.
- **Retired sessions deleted:** at the user's word ("cleanup old chats delete them if not needed"), the retired old UI Home, Survival, Sandbox Core and Shaders sessions.
- **U3-23 wiring:** allowed (user, "Start the swarm" on the plan with wiring allowed). Sandbox's signal wiring between buttons, thrusters and similar parts is shown again. Protection allows wiring only between props the player may edit; UI Tools shows it in the Q menu and helper card.
