# Scoreboard shot list
Commit the code is at: HEAD (Scoreboard v3 latest: 63ee02bd demotion, d8a83fe NPC plates, c2e1628 Switcher, e769be3 sanctions; earlier: Scoreboard v3: e772a66 redesign, 7e97d20 police, 3373d6c/ed3c3c1 Theme components, 34d4754 business labels, f25c80f party and Staff admin tab, and the Away mark after it)
UI-Matrix rows: `Scoreboard`, `Reports page (My reports, report form, staff Reports queue, Player actions, Private updates)`, `Kill feed (DrnEliminations)`, `Nameplates`

The roster is `Client/Interface/Scoreboard/DrnScoreboard` (toggle: console `rp_roster`). Reports is the M-menu rail entry `reports`
(`Modules/Moderation/Client/DrnReportsPage`); in the dev session `DrnReportsDev` answers every report request in memory, so
the whole flow runs without a dedicated server. Nothing is saved.

## Setup (once)
- console: `rp_dev_session 1`, `rp_roster_preview 10`, `rp_dev_reports_reset`
- The dev player counts as staff (Admin) in the dev session; staff-only parts (card staff block, queue tabs) show for you.
- Open Reports: open M, rail "Reports", or run_csharp `DarkRPNext.Client.DrnMenu.TryOpenPage( "reports" )` (internal static; reflection if needed).
- Afterwards: `rp_roster_preview 0`, `rp_dev_gov police 0`, `rp_dev_party off 1` (or `rp_dev_party reset`), `rp_dev_reports_reset`.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Roster · one player | `rp_roster_preview 0`, `rp_roster` | Header = server title ("DarkRP Next" in the editor), subtitle "1 player online · 1 staff" (or 0 staff), close button. Tabs Everyone / Staff / Friends with counts, search right. One group with your row; card on the right with your name, "You" badge. Centred, Theme gaps only, no old text. |
| 02 | Roster · 10 players in groups | `rp_roster_preview 10` | Groups Citizen, Courier, "Hospital · Doctor", Other players, each with a coloured stripe, uppercase title and count. Columns Player · Job · K / D · Ping line up across groups. Rows equal height; ping shows a signal icon and number. |
| 03 | Roster · 60 players, scrolled to the end | `rp_roster_preview 60`, scroll the list to the bottom | Last row fully visible above the frame edge; header and column row stay put; card unaffected. |
| 04 | Roster · row picked | click any sample row | Row keeps its exact size; accent border and a check mark on the right; card shows that player: avatar, name, job with dot, Ping/Kills/Deaths cells, Steam profile, Copy Steam ID, Report player; Staff block with Kick + Ban side by side and "Reports queue". |
| 05 | Roster · sanction dialog | in 04 (staff block shows Warn, Staff mute, Kick, Ban as Staff Admin grants them; the dev session is Owner), click Ban | Staff Admin's sanction dialog: "{name}", reason field, length choice, Cancel + Ban. Cancel. Repeat for Warn: dialog without a length. Buttons the viewer lacks are hidden (`rp_dev_staff_access 0` hides the whole block except for Admins). |
| 06 | Roster · right-click menu | right-click a sample row | DrnMenuPopup at the pointer: name heading, Steam profile, Copy Steam ID, Report player, divider, Warn, Staff mute, Kick, Ban (Kick and Ban red); each opens the sanction dialog. Tell Theme v2 whether it opened at all (first real use). Esc closes. |
| 07 | Roster · no match | type "zzz" in search | Empty state in the list; tabs and card stay. |
| 08 | Roster · Staff tab | click Staff | Only staff rows; count matches the tab. |
| 09 | Roster · group collapsed | click a group head (e.g. Citizen) | Group shows head only with chevron turned; other groups unchanged. |
| 10 | Roster · police block | `rp_dev_gov police 1`, close and reopen the roster (`rp_roster` twice), pick a sample row | Card adds "Police": Reason field, "$" Fine field with a range hint and Fine button, Arrest + Release side by side. Type nothing, click Arrest → warning line "Give a reason (3–120 characters)." Type "test reason", click Arrest → "Arresting…" then the dev answer line (NotOnline). Then `rp_dev_gov police 0`. |
| 11 | Roster · party tag | `rp_dev_party member 1`, reopen the roster | Your own row has a green group icon (tooltip "Party: Dev Crew"); your card has a "Party" badge. (Members are stand-in accounts, so only your row shows it.) |
| 12 | Roster · Away mark | `rp_dev_activities on afk`, `rp_dev_activities idle 900` (600 only warns), `rp_dev_activities status` to confirm, reopen the roster | Your row has a muted bedtime icon (tooltip "Away"), card shows an "Away" badge. Then `rp_dev_activities status` / move to clear. |
| 13 | Roster · wanted and warrants | `rp_roster_preview 10`, open the roster; then `rp_dev_gov police 1` (or `mayor 1`), reopen, pick "Jamie Carter" | Rows Jamie Carter and Taylor Reed (dev warrants) carry a red police mark (tooltip "Wanted: reason · by … · … left"); card shows a red "Wanted" badge and that line; Police block has "Revoke warrant" (wanted) or "Issue warrant" (others). Revoke → "Revoking warrant…" then the mark goes. Mayor sees only the warrant row (no Fine, Arrest, Release). Then `rp_dev_gov police 0`, `rp_dev_gov mayor 0`. |
| 14 | Roster · demotion vote | `rp_roster_preview 10`, pick a Courier or "Hospital · Doctor" sample row | Card shows "Start demotion vote" (not on Citizen rows or your own). Click → reason field + Cancel / Start vote; Start with "abc" → warning "Give a reason (5–120 characters)."; a real reason → "Starting the vote…" then the host line. With `rp_dev_gov demote 1` the answer is Busy and the button is hidden once a vote runs. |
| 20 | Reports · My reports populated | open Reports | DrnPage "Reports", subtitle "Private to you and staff."; staff section tabs My reports · Reports queue · Player actions · Private updates (+ Staff admin if Staff Admin's access says Open); one seeded open report; DrnPager hidden (one page). |
| 21 | Reports · report form | click Report a player (or right-click a roster row → Report player) | Player list (sample players), reason choices, note, Send. From the roster the target is preselected. |
| 22 | Reports · sent | pick a player and reason, Send | Status "Report received. ID …"; the report appears under My reports. |
| 23 | Reports · Withdraw | pick your report, Withdraw | Report moves to Withdrawn tab. |
| 24 | Reports · queue populated | tab Reports queue | Stats row (Open, Unclaimed, Need help, Oldest, My claims); "Available for reviews" with a DrnToggle (on, no extra caption); Reports list rows show "Sample player N" and "name · reason", not bare IDs. |
| 25 | Reports · case claimed | pick an unclaimed row, Claim | Case shows "Report · Claimed by you", From/About, Reason, "Claim remaining: …s"; buttons Renew, Ask reporter, Handled. |
| 26 | Reports · ask and answer | Ask reporter (text), then My reports → Needs details → Answer, back to the queue case | Case shows the clarification line. Renew, then Handled → "Report resolved". |
| 27 | Reports · reviews paused | click the reviews toggle | Toggle off; caption "Paused …" or nothing; toggle again → on. |
| 28 | Reports · Player actions | tab Player actions | Player list with Report; Warn, Staff mute, Kick, Ban (Kick and Ban red); each opens the sanction dialog (Cancel). History pager is DrnPager in "Page N" mode, hidden on page 1 with nothing more. |
| 29 | Reports · Private updates | tab Private updates | Alerts card: "New reports" and "Answers to my questions", each with a DrnToggle (no "Turn on/off" buttons); Updates list (empty state when none). |
| 30 | Reports · Staff admin tab (R-44, R-40) | open Reports, click Staff admin (the dev Owner has drn.admin.view) | ONE header: Staff Admin's DrnPage, with my section tabs (My reports · Reports queue · Player actions · Private updates · Staff admin) in its toolbar directly above Staff Admin's own tabs. No second "Reports" header, no wrapper gap. |
| 31 | Reports · self-hosted notice | only in a listen (non-dedicated) host without the dev session | "Reports need a dedicated server. This game is hosted on your own machine." Skip if not reachable; mark not seen. |
| 40 | Kill feed · a death | `kill` in the console (self) | Feed top right: one row "You" + cause, Theme card, fades after ~7 s. Business NPCs (clerks, doctors, tellers) never appear. |
| 41 | NPC nameplate · up close | walk (or `run_csharp` move the camera) to within ~10 m of a business NPC (the greeter, a bank teller or a store clerk placed by Places' posts) with clear sight | Card plate above the head: storefront icon, the NPC's name (e.g. "Downtown Guns"), and the role under it ("Clerk") unless it repeats the name. Gone beyond ~15 m (600 units) or behind a wall. No roster row, no kill-feed entry. |
| 50 | Staff composer · Updates empty | `rp_staff` | Modal on a scrim: header "Staff messages", Updates tab selected, DrnEmptyState "No updates" / "Updates stay for one minute." |
| 51 | Staff composer · Write | in 50 click Write, type ~40 characters | Draft field with counter, Check limits, Send (primary). |
| 52 | Staff composer · over limit | in 51 paste past the limit | Counter in warning colour, Send disabled. |
| 53 | Staff composer · sent | in 51 click Send (dev session Owner is staff) | Status "Sending…" then "Sent to staff"; Updates tab badge shows 1. |
| 54 | Staff composer · Updates populated | after 53 click Updates | The sent update listed; scroll to the bottom after sending several. |
| 55 | Staff inbox badge | after 53 close the composer (within one minute) | Top-right card under the HUD cards: mail icon, pending text, "Read it in Reports"; count when 2 or more. |

## Buttons to click (through their handlers)
- Roster: close, tabs, search clear, column sort (Player, Job, Ping; click twice for descending), group heads, Steam profile, Copy Steam ID (notice), Report player (closes the roster, M → Reports form), Kick and Ban → Cancel on sample rows, Reports queue (closes, M → queue), police Fine/Arrest/Release (dev answers), right-click menu items.
- Reports: every section tab, Report a player, Send, Withdraw, Claim, Renew, Ask reporter, Answer, Handled, Invitation Accept/Decline (Invited tab), History, reviews toggle, both alert toggles, pager arrows where shown, Reload.

## Not seen here (needs real keys, focus or a second player)
- Holding the roster key (O / Tab hold) and typing in fields while the editor lacks focus: needs focus.
- Nameplates (business · role line, party mark, up close only): need a second player's pawn.
- Mute/Unmute, Steam profile overlay, Kick/Ban on a real connection; real host report replies (dedicated server); police actions against a real target (range, cooldown, custody).
- Kill feed between two players and NPC kills.
