# Parties shot list
Commit the code is at: HEAD (Parties d360153, ad9df9b, d1f835b, dfdc94d, forced states 733f142; rail entry Client UI e15e370; party card HUD 33051b2; roster tag Scoreboard ed3c3c1)
UI-Matrix rows: none yet. Asked QA v2 to add `Party page (members, invites, permissions grid, friends)` under "M-menu rail pages" and `Party card on the HUD; party tag on the roster` under "HUD and world".

Everything runs in the editor dev session from an in-memory party; nothing is saved. The dev party "Dev Crew" has you, Test Mate (online) and Test Builder (offline). "Night Shift" (Test Rival) can invite you. Your saved grants start with Test Builder (Physgun, Doors) and Friends (Use), and Test Rival on your friends list.
Toggles: `rp_dev_party <member|leader|invite|full|off> <0|1>`. Each toggle rebuilds the dev parties and pushes the state; `rp_dev_party reset` rebuilds without changing toggles.

## Setup (once)
- Shots P01 and P02 come first, **before** `rp_dev_session 1` (nothing answers then).
- run_csharp, open the page: `DarkRPNext.Client.CityHelp.ShowPage( "party" );`
- console, after P02: `rp_dev_session 1`, then the toggles listed per shot.
- Afterwards: `rp_dev_page_state party off`, `rp_dev_party off 0`, `full 0`, `member 1`, `leader 1`, `invite 1`.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| P01 | Party · loading | dev session off; open the page | "Loading…" centred in the page body, header "Party", Refresh button only. |
| P02 | Party · error with Retry | same, wait 7 s | "Party info didn't load", "The server didn't answer. Try again." and a Retry button, centred. |
| P03 | Party · parties off (empty) | `rp_dev_session 1`, `rp_dev_party off 1`, press Retry or Refresh | "Parties are off" state with its one line. Nothing else on the page. |
| P04 | Party · not in a party | `off 0`, `member 0`, `invite 0` | Cards in this order: "Start a party" (name field + Create, Create disabled while the field is empty); Permissions grid (header Physgun, Tools, Use, Doors, Vehicles; rows Friends, Test Builder); Friends (Test Rival, Offline badge). Check marks line up under their column names; the "My party" row and "Share with my party" are absent. |
| P05 | Party · invite received | `invite 1` (member 0) | "Invites" card on top: "Night Shift", "From Test Rival · 1 member · N s left", Decline and Join. |
| P06 | Party · leader | `member 1`, `leader 1`, `invite 0` | Header subtitle "Dev Crew · 3 of 6 members · 2 online". Members card: you first with a star and "(you)", Test Mate (Online badge), Test Builder (Offline badge, muted). Make leader and Kick only on the other two. "Invite players" card lists Test Rival with Invite. Permissions grid gains "My party" (Physgun, Tools, Use checked); "Share with my party" toggle is on. |
| P07 | Party · member (not leader) | `leader 0` | Test Mate has the star. No Make leader, Kick, Disband or "Invite players". The "My party" cells are greyed (not editable); Leave is present. |
| P08 | Party · full | `leader 1`, `full 1` | "Invite players" subtitle "The party is full.", Invite buttons disabled. |
| P09 | Party · leave confirm | P06, press Leave | The card's header actions become "Leave? The longest member becomes leader." + Cancel + Leave (danger). Nothing else moves. |
| P10 | Party · a check toggled | P06, click Test Builder's Tools cell | The cell turns checked. The row, its height and the other cells keep their exact size and place (selection never resizes). |
| P11 | Party · client refusal line | P06, click Test Builder's Physgun (Doors is then the only mark left), then click Doors | A warning line at the top: "Use the × to remove a player. A row needs at least one permission." The mark stays. |
| P12 | Party · scrolled to bottom | P06, scroll the page body to the end | The Friends card ends above the bottom edge with the page's end space. Nothing is clipped. |
| P13 | HUD · party card | P06, close the menu | HUD's party card (left, a quarter down): group icon + "Dev Crew", rows leader first with a star, online dot, Test Builder muted. Clear of the vitals card. |
| P14 | HUD · no party | `member 0` | No party card. |
| P15 | Roster · own party tag | P06, open the scoreboard as in Scoreboard's own list | Your own row shows the group icon (party tag). The other dev members are stand-in accounts with no roster row, so only your row has it. |
| P16 | Party · forced loading (dev session) | P06, then `rp_dev_page_state party loading` | The populated page is replaced by "Loading…" centred in the body, header "Party" and Refresh only. It stays there (a forced load sends nothing and never times out). |
| P17 | Party · forced error with Retry | `rp_dev_page_state party error` | "Party info didn't load", "The server didn't answer. Try again." and Retry, centred. Pressing Retry keeps the error (the force is still on). |
| P18 | Party · Retry after the force ends | `rp_dev_page_state party off`, then press Retry | The page reloads by itself when the force ends and comes back to the P06 layout; Retry or Refresh then answer within a second. |

Default sizes and looks for every shot (1920×1080, 1024×768, 2560×1080, 130%, Gray or Golden Dawn, high contrast). P01, P02, P03, P14, P15 and P18 need 1920×1080 only.

## Buttons to click (through their handlers)
- Refresh (header), Retry (P02), Retry with the force on (P17) and off (P18).
- Create (type "Test Party" first, with `member 0`, `invite 0`); then Disband → Cancel, then Disband → Disband.
- Join and Decline (P05; Join with `member 0`).
- Invite (Test Rival, P06), then Cancel on the sent invite.
- Make leader (Test Mate), then `rp_dev_party reset`; Kick (Test Builder), then reset.
- Leave → Cancel, then Leave → Leave.
- Grid: each "My party" cell, each Friends cell, each Test Builder cell, the × on Test Builder, then "Add a player" → Test Mate (a new row with the party's default marks).
- "Share with my party" toggle off and on.
- Friends: Remove (Test Rival), then the add button for Test Rival.
Every click must answer within a second, with a result line or the change itself. A "No answer from the server" line is a fail.

## Not seen here (needs real keys, focus or a second player)
- The Party key (Settings · Controls "Party", Off by default) opening the rail: needs real keys.
- Invites and accepting between two real players, online dots changing on join/leave, and leader handover when a real leader disconnects: needs a second player (Coordinator's local run).
- Server refusals (party full on accept, expired invite, rate limit): need a dedicated host. The same rules are covered offline by the Parties checks.
- The party mark on the look-at nameplate (Scoreboard's DrnNameplate): dev members have no pawns, so it needs a second player.
- Physgun and tool grants on a real prop, door access for party members, vehicle driving for party members, friendly fire off: need a dedicated host and a second player.
