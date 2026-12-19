# Government shot list
Commit the code is at: HEAD (Government 0c1a320e and later)
UI-Matrix rows: none of Government's own. Government sends data; these states are drawn by HUD (emergency banner, wanted card, custody card), Scoreboard (wanted marks, warrant actions) and UI City (City page: Government, Permits, demotion vote). Their own lists hold the layout rules; this list only says how to put each state on screen.

All states come from the editor dev session's in-memory government (`Modules/Law/Shared/GameManager.Government.Dev.cs`). Every toggle pushes a fresh status at once.

## Setup (once)
- Play mode, console: `rp_dev_session 1`.
- `rp_dev_gov` with no arguments prints the current toggles.

## Shots
Default size only (`rp_dev_viewport 1920 1080`); the owners' lists cover the other sizes and looks.

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | HUD · emergency banner | `rp_dev_gov emergency 1` | Banner top centre: "Lockdown", time left counting down, reason "Armed robbery downtown". Gone after `rp_dev_gov emergency 0`. |
| 02 | HUD · wanted card | `rp_dev_gov wanted 1` | "You are wanted" card, about 30:00 counting down, reason "Running a red light", issued by "Officer Dev". Gone after `rp_dev_gov wanted 0`. |
| 03 | Arrest · moved into a cell + custody card | `rp_dev_gov custody 1` | Chat "You were taken into custody by Officer Dev for 90s: Speeding."; the player now stands at the first Detention marker (a cell on thieves.rpdowntown3t; if the map has none, the console says so and the player stays put); custody card with about 90 s counting down and reason "Speeding". |
| 03b | Custody · scoreboard and City page while detained | during 03: open the scoreboard, then M · city | Own row and the City page show the custody time and reason; no police actions offered to self. |
| 03c | Release · moved to the Release point | `rp_dev_gov custody 0`, or wait out the 90 s | Chat "You were released from custody."; the player stands at the first Release marker outside the cells; the custody card is gone. |
| 04 | Scoreboard · wanted list | open the scoreboard | The sample wanted players (Dev Robber, Dev Driver) show the wanted mark; the local player too while 02 is on. |
| 05 | Scoreboard · police warrant actions | `rp_dev_gov police 1`, open a player card | Issue warrant / Revoke warrant visible; Arrest and Release visible for police only. |
| 06 | City page · Mayor tools | `rp_dev_gov mayor 1`, open M, rail "city" | Mayor actions enabled (announce, emergency, laws, poll). |
| 07 | City page · demotion vote running | `rp_dev_gov demote 1`, open M, rail "city", tab Government (UI City 672de5cc; their shot ui-city.md 29) | One card: "Dev Driver" as Taxi driver, reason "Ran a red light with passengers", "Started by" Dev Citizen, about 60 s counting down, 2 yes and 1 no against 3 needed, Yes and No buttons. With `rp_dev_gov demote 0` the card reads "No vote running". |
| 08 | City page · demotion vote after voting | in 07, press Yes (or console `rp_demote_vote yes`) | Yes count 3; the card reads "You voted yes" and the buttons are gone; a second `rp_demote_vote yes` answers "You have already voted." |
| 09 | City page · permits, apply (P-17, B-50) | `rp_dev_city permits` | Four permits: Gun licence $500 (police), Business licence $250 held, Event permit $100 60 min, Construction permit $150 120 min. Apply on Event permit, or console `rp_permit_apply event`: it shows as held at once; applying again shows the refusal "They already hold that permit." (the host and dev share one text) |
| 10 | City page · announcements (P-17) | `rp_dev_gov mayor 1`, then console `rp_announce "Road works on the main avenue"`, then `rp_dev_city notices` | The new line "Mayor Dev · Road works on the main avenue" sits above "Welcome to the city. Elections every half hour." Without `rp_dev_gov mayor 1` the announce answers "Only the elected Mayor can do that." |
| 11 | Events tab · city events (C-08) | `rp_dev_gov mayor 1`, then `rp_announce "Road works"`, `rp_emergency lockdown 5 "drill"`, `rp_emergency_end`; open M, Messages, tab Events | Three event rows, newest first: "Emergency over", "Lockdown declared" (Mayor Dev declared a lockdown for 5 min: drill) and "Mayor Dev" (Road works), with a toast for each. The HUD emergency banner shows between the second and third command (no second "Lockdown declared" job banner). |
| 12 | City page · elections (P-17, P-19) | `rp_dev_city_election nominations`, then `voting`, then `term`, then `off` (UI City's command; their list holds the layout) | Each phase shows on City · Overview; `off` returns to the live dev state. |

## Buttons to click (through their handlers)
- 07/08: Yes and No; a second press must show the refusal text, never a second ballot.
- 05: Issue warrant with an empty reason must show "Check the details and try again."
- 09: Apply on a permit already held must show the refusal, never a second charge.

## Not seen here (needs a dedicated server or a second player)
- The dev path (03, 03c) moves the local player on their own client, exactly as the host asks a client to on a dedicated server, but the host-side checks (police on duty, range, free cell, capacity, arrival within 48 units, weapons held back) only run on a dedicated server.
- Real warrants, arrests, handcuffs and baton, curfew fines, lockdown doors and spawn block, jail placement and release moves, and real demotion votes and ReturnToCitizen: Coordinator's local run (LocalRun rows 68–80 and later).
- Rows not reachable here at all (each has a LocalRun row): handcuffs and baton in hand (R-49; the dev player gets no police loadout), cell capacity (R-50), custody respawn in the cell (R-72), the reconnect timer (P-18), release recovery (R-78), the city-owned Police Department and City Hall and fines to the treasury (B-25, B-26), the gun store licence refusal (B-50).
