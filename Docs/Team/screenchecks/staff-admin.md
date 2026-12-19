# Staff Admin shot list
Commit the code is at: HEAD (Staff Admin 82e2d48 and later; last change 28076049)
UI-Matrix rows (proposed to QA v2; add them if missing): `Staff admin · Overview`, `Staff admin · Players`, `Staff admin · Audit`,
`Staff admin · Groups`, `Staff admin · Settings`, `Staff admin · Map`, `Staff admin · Diagnostics`, `Staff admin · Staff only (player view)`,
`Staff overlay · camera label`, `Staff overlay · diagnostics card`.

The page is `Client/Interface/Staff/DrnStaffAdminPage`. Players reach it nowhere; staff open it from the staff desk (Scoreboard's
"Staff admin" section in M → Reports, on main since c2e1628). For every shot below, use the dev probe, which shows the
page full screen: `rp_dev_staff_page 1`. The dev session makes you an Owner (rank 100) with sample groups, players, audit rows,
settings and maps (`DrnStaffAdminDev`); nothing is saved and no map or prop is really changed.

## Setup (once)
- console: `rp_dev_session 1`, `rp_dev_staff_reset`, `rp_dev_staff_state ok`, `rp_dev_staff_access 1`, `rp_dev_staff_page 1`
- Switch tabs with `rp_dev_staff_tab <overview|players|lookup|audit|groups|settings|map|diagnostics|addons>` (or click the tab).
- Afterwards: `rp_dev_staff_page 0`, `rp_dev_staff_state ok`, `rp_dev_staff_access 1`; end the camera with the Players tab's Stop.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Overview · populated | `rp_dev_staff_tab overview` | Header "Staff admin", subtitle "Owner · rank 100"; tab row; 4 stats (Players 4, Staff online 3, Props 37, Uptime); "You" card listing every permission; "Server" card (thieves.rpdowntown3t, Groups 3, Audit records); "Recent staff actions" with one Refused row. Content centred at the page width, Theme gaps only. |
| 02 | Overview · loading | `rp_dev_staff_state hold`, then click Reload (header) | Inline spinner "Loading…" centred in the body, header and tabs still shown. |
| 03 | Overview · error with Retry | keep `hold` ~6 s after 02 (timeout) **or** `rp_dev_staff_state fail` + Reload | Inline error "Staff admin couldn't load" + detail ("No reply from the server." / "Sample failure…") and a Retry button. Then `rp_dev_staff_state ok`, click Retry → 01 again. |
| 04 | Staff only (player view) | `rp_dev_staff_access 0` (page reloads by itself) | Lock icon, "Staff only", no tabs, nothing staff-specific. Then `rp_dev_staff_access 1`. |
| 05 | Players · populated | `rp_dev_staff_tab players` | Left: search + 4 rows (you, Sample admin rank 80, Sample player 1/2) with prop count and ping. Right: "Camera" card (Your own view; Spectate disabled until a row is picked; Free camera), "Props" card ("Pick a player"). Selected row keeps its size, check mark at the right. |
| 06 | Players · search empty | type "zzz" in search | "No players match" empty state inside the list. |
| 07 | Players · spectating + overlay | pick "Sample player 1", click Spectate | Notice "Spectating Sample player 1." (green); camera orbits your own player (dev); overlay card top centre "Spectating …" / "Staff admin page · Stop to return"; Camera card shows Stop. Click Stop → overlay gone. |
| 08 | Players · free camera | click Free camera | Overlay "Free camera"; Camera card subtitle explains mouse/WASD/Run. Click Stop. |
| 09 | Players · remove props confirm | pick "Sample player 2", click "Remove their props" | DrnConfirm card centred over a scrim: "Remove Sample player 2's props?", "22 props will be deleted…", Cancel + red Remove. Remove → green notice. |
| 10 | Audit · populated | `rp_dev_staff_tab audit` | Filter field; rows newest first "Actor · action · target" with date and detail; Refused rows show a block icon and "Refused"; DrnPager hidden while ≤25 rows. |
| 11 | Audit · empty filter | type "zzz" | "No records match". |
| 12 | Audit · scrolled to bottom | after several actions (07–09) scroll the body to the end | Last row fully visible above the page end space, nothing clipped. |
| 13 | Groups · populated | `rp_dev_staff_tab groups` | Header action "New group"; list Owner (lock icon, rank 100), Admin 80 inherits moderator, Moderator 50; right side "Pick a group". |
| 14 | Groups · Owner view only | click Owner | Card subtitle "Ranked at or above you: view only"; fields disabled; Save disabled; no Delete; members list shows you without a remove button. |
| 15 | Groups · Admin editing | click Admin | Name, Rank (hint "1–99, below yours"), "Inherits from" chips (None, Moderator), permission rows with check marks, Moderator's marked "Inherited"; Members card: Sample admin with remove button, SteamID64 field, online players to add, "Add to group". |
| 16 | Groups · save / refuse | toggle "Change live settings" on Admin, Save → green "Admin saved."; set Rank 120, Save → amber "A group's rank must stay below yours." | Notice line above the content; layout doesn't move. |
| 17 | Groups · delete refused + confirm | pick Moderator, Delete → confirm → amber "Admin inherits it. Change that first." | DrnConfirm shown first; refusal shown after. |
| 18 | Groups · new group | header "New group", name "Helpers", rank 10, tick "Spectate players", Save | "Helpers created."; it appears in the list and stays selected. |
| 19 | Groups · add / remove member | on Helpers pick "Sample player 1" → Add to group; then its remove button → confirm | "Sample player 1 is now in Helpers." then "… left Helpers."; Members card count updates. |
| 20 | Settings · populated | `rp_dev_staff_tab settings` | Card "Live settings": number rows (Props per player, Vote length, Cash dropped on death) with range hint and Save (disabled until changed); toggles Building, Voting. Labels and controls line up in one column. |
| 21 | Settings · save + out of range | set Props per player 60 → Save → "Setting saved."; set 5000 → Save → "Props per player: use 0–1,000." | No layout shift. Toggle Voting off → "Setting saved." and shows Off. |
| 22 | Map · populated | `rp_dev_staff_tab map` | "Map" card: three maps, running one marked "Running now" and checked; Restart and Change map (disabled on the running map); "Cleanup" card with red "Clean up the map". |
| 23 | Map · change confirm | pick facepunch.flatgrass → Change map | DrnConfirm "Change to facepunch.flatgrass?" "Everyone reloads in 10 seconds…"; confirm → notice "(Dev session: nothing reloads.)". |
| 24 | Map · cleanup confirm | Clean up the map | DrnConfirm; confirm → notice. |
| 25 | Diagnostics · off | `rp_dev_staff_tab diagnostics` | Card with "Show overlay" toggle Off; no stats. |
| 26 | Diagnostics · on + overlay | toggle On | Within ~1 s: 4 stats on the page and the overlay card top left (frame rates, players, objects, props, top 3 prop owners). Toggle Off → both gone. |
| 27 | Diagnostics · network and memory | with the overlay on | Overlay and page also show "Network in … KB/s · out … KB/s" and "Server memory 1,536 MB", then a muted line "Not shown: CPU use, GPU, disk …". |
| 28 | Players · Sanctions card | `rp_dev_staff_tab players`, pick Sample player 2 | "Sanctions" card under Camera/Props: Warn, Mute (grey), Kick, Ban (red). Picking yourself disables them. |
| 29 | Sanction dialog · mute | Mute → dialog | Card over a scrim: "Mute Sample player 2?", one muted line, Length chips (15 min, **1 hour**, 1 day, 7 days), Reason field, Cancel + Mute (disabled until 3+ characters). |
| 30 | Sanction dialog · refused | type "ok" then Mute stays disabled; type "spam in chat", Mute → "Sample player 2 is muted for 1 hour."; Mute again → dialog shows red "They're already muted. Lift that mute first." | Refusal stays inside the dialog under the reason; nothing else moves. |
| 31 | Sanction dialog · ban | Ban on Sample player 1 | Chips 1 hour … 30 days, Permanent; red Ban button. Confirm with a reason → notice "… is banned for 1 day." |
| 32 | Lookup · empty | `rp_dev_staff_tab lookup` | Search field + "Look up" (disabled), empty state "Find a player". |
| 33 | Lookup · populated | type "sample", Look up | List of matches (online and offline, SteamID64 · last seen); first selected; side: details card (seen, visits, group), Sanctions card, "Staff actions about them". |
| 34 | Lookup · offline banned | pick "Banned sample" | Sanctions: Ban "Prop killing…" reading "until <date> (<time> left)", Active badge, Lift button; actions show only Mute and Ban (offline). Lift → confirm (not red) → "… is no longer banned." |
| 35 | Lookup · nobody | search "zzzz" | Muted line "Nobody by that name or SteamID64 has been seen on this server." |
| 36 | Map list · edit | `rp_dev_staff_tab map` | "Map list" card: maps with remove buttons, org.map field + Add, Undo and Save list (disabled until changed). Add "facepunch.test" → Save list → "Map list saved."; add "bad" → amber "Map ids look like org.map…". |
| 37 | Settings · tools | `rp_dev_staff_tab settings` | "Settings files" card above Live settings: Preview, Status, Reload. Status → text block with modules on/off; Preview → its text; Reload → confirm → "Settings reloaded…". |
| 38 | Addons · populated | `rp_dev_staff_tab addons` | List of sample addon content rows, each with title, kind and a one-line detail (Taxi driver "drn.taxi_driver · From the sample_jobs pack", Burger "drn.burger · From a compiled server module"); both have a "Loaded" badge; "Rejected vehicle catalogue" has a "Rejected" badge and "Rejected: sample vehicle id …". No staff action buttons. |
| 39 | Audit · sanctions | `rp_dev_staff_tab audit` after 30–34 | Rows read "You · muted · Sample player 2 (…)", "… · lifted a ban …". |

## Buttons to click (through their handlers)
None is destructive in the dev session: map change, restart, cleanup and prop removal only answer and audit (nothing reloads or is deleted), and groups and settings live in memory. Use the probe (`rp_dev_session 1`) only, never a real server.
Reload, every tab, Spectate, Free camera, Stop, Remove their props (+ Cancel and Remove), audit filter, DrnPager (needs >25 rows:
repeat 07/08 a few times), group rows, New group, Save, Delete (+ Cancel), permission rows, inherit chips, remove member (+ confirm),
Add to group, setting Save, setting toggles, map rows, Restart, Change map, Clean up the map (+ confirms), diagnostics toggle, Retry,
Warn, Mute, Kick, Ban (dialog: length chips, reason, Cancel, send), Look up, lookup rows, Lift (+ confirm), map list remove, Add, Undo,
Save list, Preview, Status, Reload (+ confirm). Kick and Ban in the dev session remove nobody.

## Not seen here (needs a dedicated server, real keys, focus or a second player)
- Spectating another real player; free camera flight with WASD/mouse (needs focus); weapon fire blocked while the camera runs.
- Real prop removal counts, real map change/restart, live settings written to `darkrp/settings.json`.
- Groups, audit, sanctions and seen players persisted across a restart (`darkrp/staff-groups.json`, `drn_staff/audit.json` with the one-time copy from `darkrp/staff-audit.json`, `drn_staff/sanctions.json`, `drn_staff/players.json`).
- A real kick or ban removing a second player; a banned account refused at join with the time left; a muted player's notice on join.
- Real network and memory figures on a dedicated server.
- Another staff member losing access: their camera and overlay end within 1 s and their page reloads without the tab.
- A staff-muted player's voice silenced for everyone, and voice beyond the server's VoiceRange not heard (f1331977, f82d3b25): needs two players talking.
