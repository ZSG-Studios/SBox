# DarkRP Next · Admin logging

User decision (2026-12-23): "we should be logging extensively for everything to help admins do their jobs and deal with rule breakers." Owner: Admin Logging chat.

## What is logged
| Category | Events |
|---|---|
| Sessions | joins, leaves, character name set and changed | |
| Chat and messages | local and slash chat, private messages, letters and postcards, team, party and business channels, board posts, block/unblock, city notices | |
| Combat | deaths with killer and weapon, damage runs, respawns | |
| Police and government | government actions and their refusals, the city record (warrants, arrests, fines, permits, emergencies), job and custody changes, the Mayor changing, ballots and demotion votes, petitions, standing for Mayor | |
| Building | spawns, undo, tool use with the aimed object, what a sign says when placed, edited or pasted, vehicles out and stored, physgun pickups of others' things and of players (checked twice a second), building refusals, sandbox admin actions, prop cleanups (whole map or one player's objects), prop access shared and revoked, getting into, driving and leaving a vehicle (with whose car) | tool refusals that don't go through the building-refusal message |
| Property | buy and sell with the property group, access grants, builder rights, shared vehicles, lock and unlock, keypad, broken windows, taking a vehicle share back | lockpicking (the game has none) |
| Money and items | every profile journal entry (pay, wages, shop, business, item moves), cars bought at the lot, transfers, item drops, store staff sales, world cash and item pickups (with whose drop it was) | |
| Jobs and commands | job changes, business, service and medical actions, store and service edits, report filing, claiming and resolving, addon commands, chat slash commands, noclip and god mode switched on or off (seen twice a second) | `rp_` console commands that only show something (they change nothing and would bury the rest) |
| Suspicious | refusals (passenger seat, bank, business, government, service, store, medical, job, item drop, party, purchase, payment, property, report), rate limits (reads, reports, elections, builder grants, medical, staff requests), log flood | the short pauses between other requests, which drop a repeat without saying anything |
| Staff | every staff audit row and staff message | |

A staff change to a city object's material (C card or Material tool) is a Staff entry: who, the object, where, before and after. Sandbox's inspector material and breakable toggles are logged with the action and the object, without the old and new value (through our access hook in `Ownable.cs`).

Server console commands (settings reloads, chat pauses) are not logged: only whoever runs the server can type them, and they are in the server's own console.

A report in the staff queue has a Log button beside the reporter and the reported player (with `drn.logs.read`); it opens the Logs tab on that account.

## Using the Logs tab

- **And this player:** a second name or SteamID64 shows only what happened between the two.
- **Live:** the last ten minutes, read again every 3 seconds while no entry is open. Repeating one search is noted in the log once a minute.
- **An opened entry:** shows each side's job, health, armor and weapon at the time, and can be copied, added to an evidence list (copy all at once), or used to copy a SteamID or highlight that player.

## Settings (`darkrp/logging.json` on the server)

Besides retention, size, the join notice and damage logging:

```json
{
  "StaffOnlyCategories": ["Money"],
  "Webhooks": [ { "Url": "https://discord.com/api/webhooks/...", "Categories": ["Combat", "Suspicious"] } ]
}
```

- `StaffOnlyCategories`: searching these also needs `drn.audit.read`.
- `Webhooks`: new entries are posted to Discord, at most one post per channel every 3 seconds. Off by default. A channel with no `Categories` gets sessions, combat, police and government, property and jobs; money (balances), commands, building and suspicious (which show what staff do) only when named. Never chat, private messages, votes, staff entries, reports, staff-only categories or command arguments. Player names and SteamIDs are posted, so tell players. Keep the address secret.
- A name in `StaffOnlyCategories` that is not a category (Session, Chat, Message, Combat, Police, Building, Property, Money, Job, Command, Suspicious, Staff), or a file that can't be read, keeps every category to staff until fixed. Changes apply within a minute.
- Backups of the data folder include the log and this file, so protect them like the server itself.

## Two-player proof still needed (L-02 to L-05)
`ServerTests/AdminLogHost` shows every clause offline, law, tool use, physgun pickup and rate limit included: it runs the
whole log module and reads each entry back from the saved files, and tries to alter the log through chat, names and
the search request. `ServerTests/AdminLogSites/CheckLogSites.ps1` runs all 50 hook calls inside the owners' methods.
Neither can show that the game raises the events.

`Tools/Multiplayer/Scenarios/79-logs.ps1` asserts an entry for each clause. **Own** clauses it performs itself; **earlier**
ones it looks for among everything this run logged, and fails when the named scenario ran and left none, or asks a
person when no scenario does it. Not run yet.

| Row | Own | Earlier (scenario) | By hand |
|---|---|---|---|
| L-02 | join, leave, local, party, business and private chat, job change | letter and board post (`71-mail`), command (`45-government`) | character name, if the request is refused |
| L-03 | death, kill by another player, damage | arrest or warrant (`42-custody`, `43-police`), demotion or vote (`45-government`, `67-election`) | a law |
| L-04 | spawn, removal (undo) | property purchase (`30-property`), lock or door (`30-property`) | tool use or duplication, physgun pickup |
| L-05 | bank credit, refused search, rate limit | transfer (`20-money`), purchase (`74-items`, `20-money`), item movement (`74-items`, `63-loadouts`) | |

The hook implementations that name other features' types are in `Code/Roleplay/Core/Server/ActivityLog/`, not in the Logging module, so that the module does not depend on the features that write to it (CheckArchitecture).
