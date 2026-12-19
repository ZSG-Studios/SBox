# Client UI evidence

Rendered checks of the F4 menu and the inventory, from a local client instance that joins an editor-hosted game.

## Setup
- Engine: `C:/Users/ZacharyR/Documents/S&Box/sbox-public/game` (the Steam s&box can't compile this project).
- Editor: `sbox-dev.exe -project <worktree>/darkrp_next.sbproj`, then `play_start` and `network_start_hosting`.
- Client: `sbox.exe -joinlocal +net_local_port 55333 +instanceid 1 -sw -w 1280 -h 720 -mcp`. The menu only opens
  for a non-host connection, because `CityOverlay.HasSession` requires `!Networking.IsHost`.
- The client runs in the background, so a script re-applies the engine's window-focus flag every frame before
  the game tick. Without that, `Application.IsFocused` is false and every overlay closes itself.
- Keys go in through the engine's own `InputRouter.OnKey`, the same path as a hardware key event.
- Screenshots come from the `screenshot` console command and include the UI.
- `DrnPlayerHud.razor.cs` (HUD-owned) needs a local fix before the editor will compile; see the HUD report.

## Findings, 2026-12-17
| # | Check | Result |
|---|---|---|
| 1 | Raw F4 through `InputRouter.OnKey` | **Nothing opens.** The engine sends F1–F12 only to console key binds and never to `Input.OnButton`. |
| 2 | M | Opens `CityHelp`. |
| 3 | In-memory bind `F4 → rp_help` (not saved), then F4 twice | Opens, then closes. Cursor visible while open, hidden and `Input.Suppressed` false after closing. |
| 4 | Escape while the menu is open | Closes. Cursor hidden and input released. |

Engine default binds: F1 `gameinfo`, F2 `con_toggle`, F6 `video`, F11 `devtools`. F4 is unbound. Game code can't run
`bind` (ConVarFlags.Protected).

## Files
- `00-baseline-f4-before.png`: the menu M opened before any changes. Its rail has only Dashboard, Browse jobs,
  My inventory, Shop products and All topics, and the DarkRP Next wordmark image is missing.

## Steam s&box editor check, 2026-12-17 20:27–20:37
Released Steam s&box 26.12.17, `sbox-dev.exe -project <worktree> -mcp`, branch `claude/drn-client-19c38e` on main f245cb2.
Play mode, `network_start_hosting`, `rp_dev_session 1` (editor dev session; `CityOverlay.HasSession` accepts it).
Keys were injected through `Sandbox.Engine.InputRouter.OnKey` (the hardware path) and `OnText`, with the window held focused.

| # | Check | Result |
|---|---|---|
| 5 | Editor compile | `LastCompileSucceeded`, 0 errors. `Tools/PreReport.ps1` also passes (client and server). |
| 6 | F4 and F7 in released s&box | **Never reach game input** (`Input.Keyboard.Down/Pressed` stay false; J on the same path is true). Same as sbox-public. This install's key bindings already map F4 to `rp_help`, so F4 toggles the menu through that console bind. |
| 7 | M | Opens and closes the DarkRP menu (`DrnControls.City`). |
| 8 | Rail | Home, Inventory, Equipment, Jobs, Shop, Property, Garage, City, Payments, Character, then Help and Settings. First steps reads "press M". |
| 9 | Keyboard | Down on Home focuses Inventory, Enter opens it. Arrow keys only reach `MoveVertical` while the game owns the keyboard; with the cursor shown, the UI receives them (see open items). |
| 10 | Inventory grid | Dev profile shows 7 tiles with quantity badges and state captions, All/Usable chips, search, sort, details panel and item count. |
| 11 | Details | Selecting Apple shows the hero icon, name, ID, ×5, Review use / Back and the shortcut hint. |
| 12 | Empty state | Search "zzz" shows "No matching items · Try another search or choose All." |
| 13 | Escape | Closes immediately: no overlay, cursor hidden, `Input.Suppressed` false. |

Editor note: play mode can end up paused (`editor_status` IsPaused) while the editor window is in the background;
`play_pause {"paused":false}` resumes it. Overlays do not toggle while paused.

## Files
- `01-m-menu-home-rail.png`: the M menu Home with the new rail and the 3×2 quick actions.
- `02-inventory-grid.png`: the inventory grid, toolbar and empty details panel.
- `03-inventory-details.png`: Apple selected, details panel with actions.
- `04-inventory-empty-search.png`: the no-match empty state.

## Steam s&box editor check, 2026-12-18 04:19–04:30 (main 14c224a + the fixes below)
Released Steam s&box 26.12.17, `sbox-dev.exe -project darkrp_next.sbproj -mcp`, `rp_dev_session 1`, play mode.
Driven through sbox-cli only: screens opened with `run_csharp` (the C# openers, and `MousePanelEvent("onclick")` on
UI panels). No mouse or keyboard input and no window brought forward. The editor window stayed in the background,
so a `run_csharp` loop re-set the engine's internal `WindowInput.focused` each frame to keep `Application.IsFocused` true.

| # | Check | Result |
|---|---|---|
| 14 | Editor compile | 0 errors, also after each hotload below. |
| 15 | Home (`10`) | Rail, stats, First steps, quick actions. |
| 16 | Settings (`11`–`14`) | Group tabs, choice rows, full-height Apply, linked colors note; Controls key rows, picker with F-keys marked "needs console bind"; choosing O for Private replies shows "Same key" on both rows, a Changed badge and "!" on the Controls tab; Discard clears them. |
| 17 | Inventory (`15`, `16`) | **Was stuck on "Loading"**: the dev host replies inside the send call, before the request was recorded. Fixed in DrnInventoryBrowser and DrnEquipment (record first, then send). Now 7 Large tiles, server category tabs, one search box, details panel. |
| 18 | Hotbar tiles | DrnTile Hotbar with keys and counts. Keys without art showed "Unavailable" overflowing the 54px tile; now a generic icon. |
| 19 | Equipment (`17`–`19`) | `slot:armor` filter lists Vest with a Secondary Equip; Equip → "Done · Equipped", HUD armor 50, the row turns "All of them are equipped" (disabled). Slot tiles moved to Large: "Secondary" wrapped in the 72px Slot tile. Weapons as Large tiles with their icons. |
| 20 | `DrnBuild.TryOpen(Physics)` (`20`) | Opens the menu on Build · Physics gun. First fix needed: First steps hid the Building guide entry, so the workspace never opened. A pending Build request now sets First steps aside for that visit (not marked done). |
| 21 | Help · Replay introduction (`21`, `22`) | Switches the menu to the introduction. |

Open: clicking inside the Home sheet scrolls it down a little each time (seen with synthetic clicks; not checked with a real mouse).
The Inventory topic still shows the legacy "Page 1 · Refresh timed out. Counts unknown." footer under the kit in the dev session.

## Steam s&box editor check, 2026-12-18 05:50–06:00 (main f6ebcb4 + the Settings fix below)
Released Steam s&box 26.12.17, `sbox-dev.exe -project darkrp_next.sbproj -mcp`, play mode, `network_start_hosting`,
`rp_dev_session 1`. Driven through sbox-cli only (`run_csharp` calling `CityHelp.Navigate`, `camera_screenshot`,
`ui_screenshot`). No mouse or keyboard input; the editor stayed in the background.

| # | Page | Result |
|---|---|---|
| 30 | Home | UI Home's DrnHomePage in the shell; rail with Home highlighted. |
| 31 | Inventory | One header with a Reload icon, Items/Tools tabs, category chips, "Search items", tiles with bar·slot corner marks, "Select an item", Hotbars with Reset bar / Reset all in the heading. No legacy footer. |
| 32 | Equipment | Slot tiles, "Nothing fits this slot", weapons, hotbars. **Tile names and captions do not draw** (Theme's DrnTile: label shrinks under its line height when a caption is set; `flex-shrink: 0` fixes it, reported to Theme). |
| 33 | Jobs | UI Commerce's page, clean. |
| 34 | Shop | UI Commerce's page; product tiles show icons only (same DrnTile bug). |
| 35 | Property | UI City's page, empty state (no doors on this map). |
| 36 | Garage | Settings' page, fleet list. |
| 37 | City | UI City's page. Rail click City → Property (`MousePanelEvent` on the rail button) navigates. |
| 38 | Payments | UI Commerce's page. |
| 39 | Character | UI Home's page. |
| 40 | Help | UI Home's page, top and bottom. |
| 41 | Settings | One header with Discard / Apply, tabs with Undo / Reset, colour editor below. **Was boxed into 460px with overlapping swatches**; now full height in the page scroll (CityHelp.razor.scss). Theme: colour labels wrap mid-word. |

Every page shares one column and left edge. No page shows old CityHelp text, a second header or a footer.

## Editor turn (2026-12-18, Steam sbox-dev 26.12.18, snapshot 7f7d195: includes Client UI 855c69a, 89bb852, e5bf581)

Launched with `Tools/EditorSnapshot.ps1 -Role clientui -Launch`: minimised and never focused (`Application.IsFocused` false the whole turn), `rp_dev_session` active. No mouse or keyboard input. Driven only through sbox-cli: run_csharp opened pages with `CityHelp.Toggle`/`ShowPage`/`TryOpenBuild` and clicked buttons by sending panel `onclick` events; console_command set `rp_dev_viewport`; camera_screenshot took 1600×900 shots with UI. The editor viewport is 1566×845.

| Shot | Viewport / look | What it shows |
|---|---|---|
| 50-home-1920x1080.png | 1920×1080 = layout 1920×1080, drawn 1502×845 | Home in the shell: the rail with Reports, Wallet, Salary, Players online, Your job, Staff online, Getting started. Nothing below the last card. |
| 51–61-*-1920x1080.png | same | Every rail page opened through `ShowPage` (shell id confirmed for each): Inventory, Jobs, Shop, Property, Garage, City, Payments, Reports (Loading reports… state, the editor host sends no list), Character, Help, Settings. One header each; the rail marks the open page. |
| 62-home-1024x768.png / 63-build-1024x768.png | 1024×768 = layout 1440×1080, drawn 1127×845 | **Theme's question:** Home and the Build workspace both sit inside the 4:3 area, centred, with nothing past the right or bottom edge (Client UI f2f603b, viewport fix 92a10d0). The Build workspace's exit reads Back (e5bf581). |
| 64-build-1920x1080.png | 1920×1080 | Build workspace at 16:9, centred. |
| 65-home-2560x1080.png / 66-build-2560x1080.png | 2560×1080 = layout 2560×1080, drawn 1566×660 | 21:9: both keep their maximum width and stay centred. |
| 67-home-130.png / 68-settings-130.png | 1920×1080, interface scale 130% | Everything enlarges; no overlap or clipping. |
| 69-home-gray.png / 70-settings-gray.png | 1920×1080, Gray preset | The rail, headers and Settings all take Gray's purple accent. |
| 71-home-contrast.png / 72-settings-contrast.png | 1920×1080, high contrast | `drn-high-contrast` set on the menu root and 20 descendants. Muted text at full strength; cards have no border (only controls get an outline in Theme's sheet; asked Theme). Settings' own toggle still reads Off because the look was overridden in memory, not saved. |
| 73–76-settings-*.png | 1920×1080 | Settings tabs clicked: HUD (crosshair section: DarkRP Next dot chosen with the check mark on the right, preview beside it), Hotbar, Notifications, Controls; then Appearance again. |

Clicked once each (onclick events): all five Settings tabs; every rail entry (Inventory → Character, Help, Settings, then Home); each moved the shell to its page.

Interface scale, preset and contrast were set by an in-memory override of `DrnThemeSheet`/`DrnTheme` (nothing saved). The menu was reopened after each change. The first Gray try left the rail orange because the shell caches its palette per `DrnTheme.Revision`. The override then bumped the revision. A real palette change always bumps it, so this was a test artifact, not a bug.

Found: in the Build workspace header, the orange accent bar touches the "D" of "DarkRP Next" (63/64/66). It's Client UI's header; a fix follows.

Not seen:
- The private replies reader and its unread chip (need a staff reply from a second player).
- Real key presses (M, Esc, the F4 bind; needs focus).
- Reports with real rows (the editor host never answers).
