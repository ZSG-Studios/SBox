# DarkRP Next · Engineering plan

Build a modular C# city roleplay framework for s&box. A community owner should be able to host it with a server bundle, configure a city, add Workshop content and upgrade without editing framework source. Players join dedicated servers. Use the existing Sandbox base, original game rules and original presentation.

## Working agreement

The coordinator maintains the shared contract and release checks in Docs/Team/Board.md. Server, Settings and Protection each maintain their own short handoff. Read the relevant project skill and handoff before resuming a task. Promote work from planned to implemented to verified only with named evidence. Parallel work has one owner per file. Keep full logs in local scratch, link the shortest reproducer from the handoff.

## Delivery order

1. Establish dedicated startup, profiles, configuration, server boundaries, prop ownership and a courier job. Two players must be able to join, complete a delivery, see only their own reward and reconnect after a restart. Reject duplicate completion and reconcile pending operations after disconnect.
2. Build the content registry, event and policy APIs. Test an independent job pack, a noticeboard with a scripted interaction and a source module adding a business. Require packaged verification on a clean client before declaring Workshop support.
3. Add shops, inventory, properties and vehicles. Test simultaneous purchases, shared access, missing content, permissions and recovery.
4. Add civic and staff services, then the remaining optional systems in the coverage table. Ship every supported gameplay module enabled by default. Allow operators to disable each optional feature or default item by ID.
5. Test authoring, localization, admin UI, updates, rollback and dedicated multiplayer. Qualify 64 players through measurement. Keep standalone export as a separate release milestone.

## Boundaries and hosting

Use Code/Roleplay with Api, Core, Configuration and Modules. Group each feature under Server, Shared and Client as needed. Keep private implementations in *.Server.cs and route shared RPC declarations through guarded SERVER dispatch. Client naming is organizational. Initialize presentation on clients. Keep private data out of GameResources, Razor, ordinary scripts and replicated settings. Check the client artifact for implementation markers.

Use a local dedicated .sbproj bundle for server code. Operators can read what they host. Public Workshop packages strip server implementation. Align release IDs for the server, game and ParentPackage of every addon. Develop against local.darkrp_next, verify public packages separately against the Steam release. Disable player hosting and migration. Keep native GameManager as lifecycle owner. Check profile readiness on every spawn, including forced spawns, and discard stale async results.

Use one server-side writer per installation. Persist one profile per Steam account, integer balances, purchases, property grants, moderation and transaction receipts. Keep jobs and spawned builds temporary. Record durable transactions before acknowledging success. Recover validated snapshots and journal entries, reject corrupt data and preserve upgrade backups. Use FileSystem.Data. Keep Sandbox world restore separate from player persistence.

Resolve actors from the connection. Recheck permissions, eligibility, reach, inventory and capacity at execution. Send public state through host-controlled sync and personal state through targeted owner replies. Refresh on reconnect. Replace broad permission replication with local capabilities and authorized staff queries. Run mandatory policies deterministically before changes. Send local scene events after commit.

## Coverage and acceptance

| Owner area | Capabilities | Acceptance scenario |
| --- | --- | --- |
| Characters and Players | Identity, appearance, RP names, session, spawn and death lifecycle | Late join, interrupted load, respawn, restart |
| Jobs and Teams | Roles, caps, applications, cooldown, agendas, team access and demotion | Two players seek the last opening |
| Economy and Taxation | Salaries, transfers, collectible currency, receipts and configurable taxes | Retry a transfer and reconcile both balances |
| Commerce, Inventory and Production | Stores, vendors, shipments, carrying, drops, processing and rewards | One purchase produces one entitlement |
| Property and Vehicles | Door groups, titles, sales, shared access, locks, vehicles and passengers | Revoke shared access while both players are online |
| Building and PropProtection | Permitted objects, quotas, costs, owner labels, sharing and cleanup | Check mixed ownership, concurrent duplication and disconnect grace |
| Government, Law and Custody | Elections, announcements, emergency states, laws, permits, reports, detention and release | Custody timer and civic authority survive relevant lifecycle events |
| Voting and Contracts | Proposals, consent, elections, demotion, tasks and payouts | Handle ties, expiry, one ballot per voter and repeat completion |
| Communication and Media | Proximity voice, private and team chat, letters, notices and bulletin boards | Only intended recipients receive a message |
| Needs, Medical and Social | Food, hunger, rest, treatment, emotes, tips and donations | Toggle a module without breaking player profiles |
| Events and Activity | Timed world activities, prize draws, AFK policy and role release | Verify cancellation, inactivity and cooldowns |
| MapManagement | Spawn and custody points, properties, vendors and map overrides | Bind loaded maps and remove stale bindings on transitions |
| Administration, Spectating and Logging | Groups, targeted permissions, reports, timed sanctions, staff messaging, assistance, observation, maps and audit history | Verify revocation, role hierarchy, persistence and filtered staff views |

## Prop protection

Build one reusable policy around native Ownable, LimitsSystem, spawning, undo and cleanup. Distinguish world, server, property, group, individual, shared, disconnected and unowned objects. Use stable accounts for attribution. Provide revocable per-action grants, temporary shares, trusted builders, group grants, logged staff override and reassignment. Check root and connected targets for use, move, edit, freeze, link, copy, damage, removal and vehicle access. Apply model lists, tool permissions, size and frequency budgets before object creation. Reserve batch limits, release on failure and reconcile on removal. Freeze disconnected builds, restore eligible owners on reconnect and clean up after grace. Preserve property records and protected objects.

Notes (Coordinator ruling, 2026-12-18): **Use** is an engine path (the player controller presses the target's IPressable) with no Sandbox code to hook, so anyone may press a player's buttons and props, as in DarkRP; ownership does not gate use. **Damage** to props is also engine-side and cannot be vetoed per attacker, so players' builds are unbreakable by default (`PropsTakeDamage` = false, `DrnPropDamage`), owner included; props tagged `drn_breakable` stay breakable. Vehicle access is the Vehicles module's (garage driver seat and `DrnOwnedCarGuard`).

## Operator configuration and developer API

Generate example settings, schemas and a module list. Support defaults, addon definitions, operator overrides and map overrides in that order. Require explicit replacement IDs. Keep settings, protection, administration, content, maps, addons and localization separate from backups, data and logs. Validate a complete candidate before swapping on reload. Restart for structural changes. Expose validate, reload, diff, module/addon lists and status to authorized staff.

Use DarkRPNext.Api.Rp with feature groups such as Jobs, Props, Property, Economy, Commands, Settings, Events and Ui. Reserve Rp.Server for trusted compiled modules. Standardize Get, TryGet, GetAll, Can, Request and Register. Use typed results, past-tense events, namespaced lowercase content IDs, drn.* claims and localization keys. Document public APIs and maintain major-version compatibility.

Register GameResource types with short lowercase extensions. Discover content after mounts, validate versions, duplicate IDs and dependency cycles, then freeze the active catalog. Preserve orphaned saved definitions. Workshop addons ship assets, ActionGraph and .csx. Keep source and settings in published packs public. Scripts can add restrictions and contribute declarative HUD elements and tabs. Compiled source extensions use the game build. Test hotload without duplicate callbacks.

## Reference baseline

Reviewed DarkRP 5abcf7ab, DarkRPModification 7c318f1 and Falco's Prop Protection 76f137bc for broad capabilities. Use native s&box equivalents for engine-specific compatibility work. Verify against the local engine cccd21f6 and [current docs](https://sbox.game/llms.txt), especially [server compilation](https://sbox.game/dev/doc/networking/dedicated-servers/serverside-code) and [Workshop addons](https://sbox.game/dev/doc/getting-started/project-types/addon-project).
