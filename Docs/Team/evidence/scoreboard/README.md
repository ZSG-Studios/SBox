# Scoreboard evidence (Steam sbox-dev 26.12.18, `minimal`, `rp_dev_session 1`, 2026-12-18 10:51–11:05)

Snapshot at 21e0e81, plus my committed fixes 1f50b86, 096c86c and 3320bcf copied in from HEAD. Launched with `Tools/EditorSnapshot.ps1 -Role scoreboard -Launch` (minimised, never focused) and driven only through sbox-cli. No real key or mouse input was used.
- The roster was opened with `rp_roster`. Rows, tabs and buttons were clicked by sending `onclick` to the panel through `run_csharp`.
- Scrolling used the list's `OnMouseWheel`.
- Sample players come from `rp_roster_preview N`.
- Interface scale, palette and high contrast were overridden in memory on `DrnThemeSheet`/`DrnTheme`. Nothing was saved.

Sizes come from `rp_dev_viewport`. The console reported these layouts:
- 1920×1080: layout 1920×1080, drawn at 1502×845.
- 1024×768: layout 1440×1080, drawn at 1127×845.
- 2560×1080: layout 2560×1080, drawn at 1566×661.

1920×1080 also covers 1280×720.

| Shot | Size | Shows |
|---|---|---|
| 01-roster-60-1920x1080 | 1920×1080 | 60 players: header count, tabs, search, sortable columns, job groups with colour stripe and count, the detail card for you |
| 02-roster-60-bottom-1920x1080 | 1920×1080 | Scrolled to the end: last row flush with the list bottom, nothing below |
| 03-roster-selected-staff-actions-1920x1080 | 1920×1080 | Row picked: same size, accent border plus chevron; the card shows that player with staff Kick/Ban |
| 04-roster-ban-confirm-1920x1080 | 1920×1080 | Ban pressed: becomes "Confirm ban" in place; Kick keeps its size (fixed in 3320bcf) |
| 05-roster-no-match-1920x1080 | 1920×1080 | Search "zzzz": "0 of 60 players", empty state with Show everyone; the card falls back to you (fixed in 096c86c) |
| 06-roster-1-player-1920x1080 | 1920×1080 | Only you |
| 07-roster-10-players-1920x1080 | 1920×1080 | 10 players in three job groups |
| 08-roster-60-1024x768 | 1024×768 | Card and list fit side by side; long names truncate |
| 09-roster-60-2560x1080 | 2560×1080 | Centred at its max width |
| 10-roster-60-scale130-gray-1920x1080 | 1920×1080 | 130% interface scale, Gray palette |
| 11-roster-60-scale130-gray-1024x768 | 1024×768 | 130% and Gray at 4:3: still fits |
| 12-roster-60-high-contrast-1920x1080 | 1920×1080 | High contrast: row, tab and button borders drawn |
| 13-roster-staff-tab-1920x1080 | 1920×1080 | Staff tab: "8 of 60 players", only staff |
| 14-roster-60-bottom-2560x1080 | 2560×1080 | Scrolled to the end at 21:9 |
| 20-reports-loading-1920x1080 | 1920×1080 | M menu → Reports: loading state |
| 21-reports-after-load-1920x1080 | 1920×1080 | After 6 s with no answer from the dev session: "Reports unavailable" with Retry |
| 22-reports-ready-forced-1920x1080 | 1920×1080 | Ready state **forced in memory** with sample counts (the dev session doesn't answer report requests): three stats, three cards, one primary |
| 23-report-form-1920x1080 | 1920×1080 | Old ReportPanel form. **Superseded by 32** (the form is now a section of the Reports page)
| 24-staff-composer-1920x1080 | 1920×1080 | Old StaffComposer. **Superseded by 35** (Message staff in Private updates)
| 25-staff-update-badge-1920x1080 | 1920×1080 | One staff update delivered in memory: the notice card, top right |
| 26-staff-update-badge-3-1920x1080 | crop | Three updates: count 3 |
| 27-staff-desk-open-1920x1080 | 1920×1080 | Old staff desk. **Superseded by 33–35** (the desk is split into the queue, Player actions and Private updates)
| 28-staff-desk-staff-section-1920x1080 | 1920×1080 | Old desk Staff section. **Superseded by 33**

Found and fixed during the check:
- s&box's stylesheet parser keeps SCSS arithmetic (`$drn-tile-size * 5`) as an invalid value. The card collapsed to a sliver and the search box to "…". Wrapping it in `calc( … )` works (1f50b86).
- The card kept showing a player the search had filtered out (096c86c).
- Ban → Confirm + ✕ squeezed Kick and wrapped "Confirm"; it now arms in place (3320bcf).

Not seen:
- A live Tab hold, which needs focus.
- Nameplates, which need a second player.
- Real Profile, Mute and Copy for another player: preview rows have no live connection, so those buttons hide.
- Real report data from a dedicated server.
- The player directory inside the desk.

## Reports page and staff sections (sbox-dev snapshot at db92179, 2026-12-18 afternoon)

The dev session never answers report requests. Populated states are **forced in memory**: fields are set by reflection, and case text in the server's real English format is fed through `TakeReply`. Layout is real; data is sample. `rp_dev_viewport 1920 1080` draws at 1502×845.

| Shot | Size | Shows |
|---|---|---|
| 30-reports-error-1920 | 1920×1080 | No reply: "Reports unavailable" with Retry |
| 31-reports-mine-1920 | 1920×1080 | My reports populated: three stats, Open/Needs details/Resolved/Withdrawn filters, chosen report with progress and Withdraw, Report a player + Message staff |
| 32-report-form-1920 | 1920×1080 | Report form: player picker with search, five reasons as selectable rows, optional note, Cancel + Send report |
| 33-staff-queue-1920 | 1920×1080 | Reports queue: Staff badge, five stats ("12 min" oldest), Available for reviews card, Unclaimed/Mine/Needs help/Invited, chosen case (offline reporter and reported with Steam IDs, reason, history row, Handled/Duplicate/No action, Ask reporter/Renew/Release) |
| 34-staff-players-1920 | 1920×1080 | Player actions: searchable list, chosen player with Profile/Copy ID/Report and Kick/Ban, Recent report activity below (page scrolls to it) |
| 35-staff-updates-1920 | 1920×1080 | Private updates: alert toggles (same-width buttons), empty Updates ("Nothing new"), Message staff |
| 36-queue-after-clicks | 1920×1080 | Clicked Needs help, Invited, Pause, Unclaimed: the toggle reads "Paused · Turn on" and the list is loading |
| 37-queue-list-noreply | 1920×1080 | 10 s after Mine with no reply: "No reply from the server." (found here; fixed in db92179) |
| 38-form-sending | 1920×1080 | Send report pressed: "Sending…", Send disabled |
| 39-form-noreply | 1920×1080 | 10 s later: "No reply from the server. Try again.", Send enabled again |
| 4x-{mine,form,queue,players,updates}-1024x768 | 1024×768 | All five at 4:3: chips on one line, nothing clipped |
| 4x-{mine,form,queue,players,updates}-2560x1080 | 2560×1080 | All five at 21:9, centred at max width |
| 5x-{queue,form,mine}-1024x768-130-gray | 1024×768 | 130% interface scale, Gray palette |
| 5x-{queue,updates}-1920-hc | 1920×1080 | High contrast: card, row, tab and button borders drawn |

Found and fixed during this check: filter chips wrapped in 2:3 columns, so lists and details now share each row equally (57a2404). Also fixed: a loud "Staff · resolve" badge, "12 min…" cut off, a reviews row outside any card, "Player 7656…" wrapping over two lines, History on its own line, and mismatched on/off buttons (57a2404, fd55934). Lists stayed on Loading… forever with no reply (db92179). Preview roster rows had no Steam ID, so the report form hid them (57a2404).

Not seen:
- Real server replies (dev session).
- Invitations with real data.
- Ban/Kick on a real second player.
- Updates arriving from another staff member.
- Typing into the text boxes (needs focus).

## Round 3 re-shoots (sbox-dev snapshot at 8f14969, 2026-12-18 14:25)

| Shot | Size | Shows |
|---|---|---|
| 60-roster-title-1920 | 1920×1080 | Roster header reads "DarkRP Next" in the editor, where the lobby name is "Sandbox" (615a53c); 61 players |
| 61-queue-claim-line-1920 | 1920×1080 | Case notes joined with " · ": "Claim remaining: 412s · Renewal available" (8144b11) |
| 62-mine-1920-hc | 1920×1080 | High contrast: My reports (sample data) |
| 62-form-1920-hc | 1920×1080 | High contrast: report form |
| 62-players-1920-hc | 1920×1080 | High contrast: Player actions |
