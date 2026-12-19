# UI Spawn shot list
Commit the code is at: HEAD (UI Spawn dev commands and later)
UI-Matrix rows: `Q menu`, `Build: builder access (trusted builder card)` (only its placement in Utilities · My builds; the card's own states are Protection's)
Status rows covered: U3-02 (10b), U3-03 (15, 18), U3-04 (16, 17), U3-05 (20–22), U3-14 (02–09), U3-18 (11–13), U5-47 (Q part: all of the above)

The Q menu is `Client/Interface/Spawn/DrnSpawnCatalogue`, a `SpawnMenuHost` mode on Sandbox's HUD screen (not an M-menu overlay).
Everything in the Q menu changed since the 8a7da9f/e921bfd shots, so every state below needs every size and look; 15 is the regression pass.

## Setup (once)
- Scene and session as before: editor play mode, hosting, `rp_dev_session 1`.
- Everything is driven with console commands (`console_command`), no keys, no reflection. They work only in the dev session:
  | command | does |
  |---|---|
  | `rp_dev_spawn_open <props\|entities\|tools\|dupes\|utilities> [filter] [search]` | opens Q pinned open at that section, chip and search text (`rp_dev_spawn_open utilities building`, `rp_dev_spawn_open props all crate`) |
  | `rp_dev_spawn_close` | unpins and closes Q |
  | `rp_dev_spawn_place N` | places the first N visible Props/Entities tiles (one undo entry and one Recent entry each) |
  | `rp_dev_spawn_point N` | shows tile N (from 0) in the details pane, as if pointed at |
  | `rp_dev_spawn_favorite N` | stars the first N visible tiles |
  | `rp_dev_spawn_limits off\|half\|full` | client-only preview of building limits (Sandbox enforces them only in multiplayer) |
  | `rp_dev_spawn_building_off 1\|0` | client-only preview of Building off |
  | `rp_dev_spawn_dupe save\|rename\|delete` | save: stores the props within 6 m of you as a saved copy with its picture; rename/delete: opens those on the newest copy |
  | `rp_dev_spawn_confirm undoall\|cleanup` | opens the Utilities confirm card |
- Turn previews off after their shots: `rp_dev_spawn_limits off`, `rp_dev_spawn_building_off 0`.
- Scroll a pane: call `OnMouseWheel( new Vector2( 0, 1 ) )` on the pane's `.drn-scroll-body` a few times and wait ~8 s (Docs/Client.md).

## Shots
Shoot in this order: it builds the state each later shot needs.
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Utilities · Undo · loading | `rp_dev_spawn_open utilities` right after a fresh play start | One muted line "Loading your undo history…" at the top of the pane; chips "Undo" and "My builds" above it. Usually gone in under a second: fine to mark not seen |
| 02 | Utilities · Undo · empty | `rp_dev_spawn_open utilities` before placing anything | Toolbar: search + "Undo all" (disabled). One line "Nothing to undo. Things you spawn or build show here, newest first." Undo chip shows 0 |
| 16 | Props · Favorites · empty, Recent · empty | `rp_dev_spawn_open props favorites`, then `rp_dev_spawn_open props recent` (fresh editor profile, or skip if earlier runs left entries) | One plain empty line each, no tiles |
| 03 | Utilities · Undo · populated | `rp_dev_spawn_open props all`, `rp_dev_spawn_place 4`, then `rp_dev_spawn_open utilities` | Hint line ("Newest first. Z undoes the newest; …"), then one row per entry, newest first: square thumbnail (the prop's picture or the builder shape's preview), name, "Spawned · just now", ghost "Undo" button at the right. Rows the same height; nothing outlined; Undo chip count = rows |
| 04 | Utilities · Undo · one undone | click the "Undo" button on the second row | That row leaves; the prop disappears from the world; the other rows keep their size and order; Sandbox's "Undo …" notice shows |
| 05 | Utilities · Undo · search | `rp_dev_spawn_open utilities undo <part of a row's name>`, then `rp_dev_spawn_open utilities undo zzqx` | Only matching rows; then one line `Nothing matches "zzqx".` |
| 06 | Utilities · Undo · scrolled to the bottom | `rp_dev_spawn_open props all`, `rp_dev_spawn_place 25`, `rp_dev_spawn_open utilities`, scroll the pane to the end | Last row fully visible above the end spacing; one thin scrollbar; toolbar and chips stay fixed |
| 07 | Utilities · Undo all · confirm | `rp_dev_spawn_confirm undoall` (or click "Undo all") | Theme's DrnConfirm card centred over a scrim that covers the Q menu: "Undo everything in this list?", "Removes N entries …", Cancel + red "Undo all". Cancel → nothing removed. **Don't confirm yet** (17, 11 need the props) |
| 17 | Props · Recent · populated | `rp_dev_spawn_open props recent` | The placed props, newest first, as normal tiles; same tile size as All |
| 18 | Props · Favorites · populated | `rp_dev_spawn_open props all`, `rp_dev_spawn_favorite 4`, `rp_dev_spawn_open props favorites` | 4 starred tiles; the star on each is filled; tiles same size as All |
| 11 | Dupes · saved copy with actions | stand near the placed props: `rp_dev_spawn_dupe save`, then `rp_dev_spawn_open dupes` | The copy "Dev sample (N props)": true-colour thumbnail tile, name, then a row of two ghost icon buttons (rename, delete) centred under it, same width as the tile |
| 12 | Dupes · rename | `rp_dev_spawn_dupe rename` (or the rename button) | Toolbar becomes a text field "Name for …", "Save name" (disabled while empty), "Cancel"; the tiles don't move or resize. Type a name → Save name → tile shows the new name |
| 13 | Dupes · delete · confirm | `rp_dev_spawn_dupe delete` (or the delete button) | DrnConfirm "Delete "<name>"?" over the scrim; Cancel keeps it; Delete removes the tile (back to Dupes empty) |
| 08 | Utilities · My builds | `rp_dev_spawn_open utilities building` | Caption "Clean up, share your builds with a friend, building help."; "My props" with "Clean up my props"; Protection's "Trusted builder" card (alone in dev: "No other players online"), at most label + control width, left-aligned; "Building" with 3 buttons; scroll to the bottom: last button row above the end spacing |
| 09 | Utilities · Clean up · confirm | `rp_dev_spawn_confirm cleanup` | DrnConfirm "Clean up all your props?" over the scrim; Cancel keeps props; "Clean up" removes them |
| 07b | Utilities · Undo all · done | place 3 again, `rp_dev_spawn_confirm undoall`, click the red "Undo all" | List empties to 02 |
| 10 | Props · populated, no limit line | `rp_dev_spawn_open props all` | No status line under the chips; tiles not locked; tooltip on hover is just the name |
| 10b | Props · details pane | wide sizes only (hidden below 1180 px of Q width, so not at 1024×768): `rp_dev_spawn_open props all` (empty pane), then `rp_dev_spawn_point 0`, then `rp_dev_spawn_point 3` (a builder shape or a prop, whichever 0 wasn't) | Right of the grid, a card as tall as its content: empty "Point at an item" with a glyph; then square picture, name, "Prop · …" or "Building shape · …", "Requirements" and "Limits" lines, Place (primary) and Favorite. The grid keeps its width while the pane changes |
| 20 | Props · limits · half | `rp_dev_spawn_limits half`, `rp_dev_spawn_open props all`, `rp_dev_spawn_point 0` | One muted status line under the chips: "Your limits: 30 of 60 props · 20 of 40 …" with a data glyph; tiles not locked; details pane Limits line "Uses 1 of your props: 30 of 60 used." |
| 21 | Props · limits · full (locked) | `rp_dev_spawn_limits full`, `rp_dev_spawn_open props all`, `rp_dev_spawn_point 0`; also `rp_dev_spawn_open entities` | Status line in normal (not muted) text with a lock glyph: "Your limits: 60 of 60 …"; every prop and shape tile shows the lock glyph and is dimmed, same size as unlocked; hover tooltip "… · Limit reached: 60 of 60 props"; details pane shows the reason and Place disabled. Entities: same with entities/lights. Then `rp_dev_spawn_limits off` |
| 22 | Props · Building off | `rp_dev_spawn_building_off 1`, `rp_dev_spawn_open props all`, `rp_dev_spawn_point 0` | Lock line "Building is off right now. Placing is refused until it is back on."; every tile locked and dimmed (same size); details pane Requirements "Building is off right now", Place disabled. Then `rp_dev_spawn_building_off 0` |
| 14 | Props · material picker | material button in the Props toolbar | Swatches in their own colours (no orange tint); same list as the tool sheet's material grid (Protection's DrnMaterialPolicy) |
| 15 | Regression pass | old shots 02, 03, 10, 13, 15, 16 at 1920×1080 only; plus `rp_dev_spawn_open entities` and each entity chip | Same as the 8a7da9f shots; rail now 192 px wide (152 px narrow); every entity group (seats, lights, TV…) has tiles with pictures |

## Buttons to click (through their handlers)
- Utilities: each row's Undo, Undo all (Cancel, then confirm), chips Undo / My builds, Clean up my props (Cancel, then confirm), Guide and costs, Physics gun, Tool shortcuts.
- Dupes: Use the duplicator, rename (Save name, Cancel), delete (Cancel, then confirm), Load on the saved copy.
- Props: material button, a swatch, Back to props; Show N more (all chip); a tile's star; details pane Place and Favorite.

## Not seen here (needs real keys, focus or a second player)
- The undo key (Z) undoing the newest entry: Sandbox's own `Input.Pressed("undo")` needs a real key and window focus. Needs the user.
- Real limits and Building off from the host: 20–22 are client-only previews of the same drawing code. The host's refusal and the real counts need the local server + client run (LocalRun-Checklist rows for U3-05).
- Copying a build with the real duplicator toolgun (11 uses `rp_dev_spawn_dupe save`, the same storage format and picture).
- Trusted-builder card with another player listed (Protection's states): needs a second player.
- Holding or toggling Q with the real key (U3-27): needs the user.
