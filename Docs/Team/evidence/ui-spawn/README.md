# UI Spawn evidence: Q menu (Props, Entities, Tools, Dupes, Utilities) and C mode

Steam editor play mode (`scenes/minimal.scene`, hosting, `rp_dev_session 1`), 2026-12-18. Snapshots at 5640962 (shots 02–34, 50–55)
and 36c43cc (08, 09, 09b and 40–46, after the material picker and Interface scale fixes).

Launched with `Tools/EditorSnapshot.ps1 -Role uispawn -Launch`: minimised and never focused, with no mouse or keyboard input.
Driven only through sbox-cli: run_csharp pinned Q open (SpawnMenuHost `stickOpen`), switched to C (`SwitchMode`), called the catalogue's
own `Go`/`SetFilter`/`SetQuery`/`ToggleMaterialPicker`, sent panel `onclick` events to buttons and scrolled with a mouse-wheel event.
`camera_screenshot` rendered while the editor was minimised. Every shot is 1566×845 (the editor viewport), so the capture uses the
same layout that was scrolled. Sizes come from `rp_dev_viewport W H`; 130%, Golden Dawn and high contrast come from an unsaved
settings draft (UI Inventory's preview-only look switch).

| Shot | Size / look | State | Result |
|---|---|---|---|
| 02-props-all | 1566×845, Default | Props, All, top | Seen. Toolbar (search + material button) and chip row fixed above a grid of DrnSpawnTile; thumbnails arrive within a few seconds |
| 03-props-all-bottom | 1566×845 | Props, scrolled to the bottom | Seen: last row above even padding, one scrollbar |
| 04-props-filter-cubes | 1566×845 | Cubes chip (90) | Seen: selected chip has the accent border, nothing resizes |
| 05-props-favorites-empty | 1566×845 | Favorites, empty | Seen: one-line empty message |
| 06-props-no-match | 1566×845 | Search "zzqx" | Seen: one line, `Nothing matches "zzqx".` |
| 07-props-search-tube8 | 1566×845 | Search "tube8" | Seen: 16 matches |
| 08-material-picker | 1566×845 | Material picker, top | Seen (36c43cc): real colour swatches, the current material has the accent border and one check. Flat-colour or texture-less materials show the texture glyph; a few boxes stay blank while their texture streams in |
| 09-material-picker-bottom | 1566×845 | Material picker, bottom | Seen: 120 materials, last row above padding |
| 09b-material-picker-search | 1566×845 | Picker search "concrete" | Seen |
| 10-entities-all, 11-entities-bottom | 1566×845 | Entities, All (12), Chair/World chips | Seen: fits without scrolling |
| 12-entities-no-match | 1566×845 | Entities search "zzqx" | Seen: one line |
| 13-tools, 14-tools-bottom | 1566×845 | Tools tab (UI Tools' DrnSpawnToolsPage), top and bottom | Seen |
| 15-dupes | 1566×845 | Dupes, none saved, toolgun not on the duplicator | Seen: one-line empty message, "Use the duplicator" |
| 19-dupes-duplicator-active | 1566×845 | After clicking "Use the duplicator" | Seen: toolgun switched to Duplicator, the button became "Save copy" |
| 16-utilities | 1566×845 | Utilities | Seen |
| 17-utilities-cleanup-confirm | 1566×845 | After "Clean up my props" | Seen: "Confirm clean up" in place, same size; clicking it ran and reset the button |
| 18-utilities-guide-and-costs, -physics-gun, -tool-shortcuts | 1566×845 | Building buttons | Seen: each opens the M menu on that Build page. Q stays behind only because the test pins it open; a released Q closes |
| 20-c-mode-nothing-aimed | 1566×845 | C, nothing selected | Seen: no Sandbox tools panel, settings bar, pips or popup |
| 21-c-mode-selected | 1566×845 | C, an object selected (the test picked the player) | Seen: DrnObjectCard (UI Tools) top-left, no Sandbox UI |
| 30/31/32/33/34-1024x768-* | 1024×768 = layout 1440×1080, drawn 1127×845 | Props top and bottom, Tools, Dupes, Utilities | Seen |
| 30/31/32/33/34-1920x1080-* | 1920×1080, drawn 1502×845 | same | Seen |
| 30/31/32/33/34-2560x1080-* | 2560×1080, drawn 1566×661 | same | Seen: the shell keeps its max width, centred |
| 40/41/42/43/44-scale130-* | Real viewport, 130% | Props top and bottom, Tools, Utilities, Dupes | Seen (36c43cc): Q now follows Interface scale. Before 36c43cc it ignored it |
| 45-scale130-1024x768-props | 1024×768 + 130% | Props | Seen: both apply |
| 46-scale130-c-mode-selected | 130% | C with a selection | Seen |
| 50/51/52-dawn-* | Golden Dawn | Props, Tools, Utilities | Seen |
| 53/54/55-highcontrast-* | High contrast | Props, Tools, Dupes | Seen |

Round 3, snapshot e068a73 (includes 242783e), same method:

| Shot | Viewport → capture | State | Result |
|---|---|---|---|
| 60-all-show-more-bottom | 1566×845 | Props, All, scrolled to the bottom | Seen: 400 tiles, then a centred "Show 400 more" button under the last row |
| 61-all-after-show-more-800 | 1566×845 | After clicking it, scrolled to the bottom | Seen: 800 tiles, scroll grew 2216 → 5006, button now "Show 13 more" |
| 62-all-813-end | 1566×845 | After clicking again | Seen: all 813 tiles, no button. Switching to Cubes and back reset All to 400 at the top |
| 35-1920x1080/1024x768/2560x1080-entities | 1920×1080 → 1503×845, 1024×768 → 1127×845, 2560×1080 → 1566×660 | Entities, All 12 | Seen: same header, chips and grid as the other tabs at each size |
| 63-c-city-object | 1566×845 | C, an unowned physics prop selected | Seen: Owner "City", State "Frozen", Access "City object", every action listed; the card ends above the vitals card |
| 64-1024x768-c-mode-selected, 64-2560x1080-c-mode-selected | 4:3, 21:9 | Same selection | Seen: the card stays top-left and fits above the vitals card at both |
| 65-dawn-c-mode-selected | Golden Dawn | Same selection | Seen |
| 66-highcontrast-c-mode-selected | High contrast | Same selection | Seen: bordered action rows |

The test crate in 63–66 was created by the test script with a wrong model path, so the world shows the ERROR mesh: that is the test object, not the UI.

Fixed during this turn:
- **8334e15:** the material picker showed blank 1×1 `thumb:` placeholders. It listed editor helpers, gizmo, core, error, line and decal materials, and drew two checks on the chosen tile.
- **36c43cc:** material swatches were tinted with the category colour. Q and C ignored Interface scale.
  - The router now scales Sandbox's HUD screen (SpawnMenuHost, HudLayer, DragHandler, DrnCloudActivity, Notices) by the player's Interface scale, live.
  - It changes only its own factor, so `rp_dev_viewport` stacks with it.

Not seen:
- Real Q/C key presses, hold vs toggle (needs focus). The Building buttons rely on Q being released: with Sandbox's "toggle menus" preference on, Q would stay open behind the M menu.
- Placing a prop through a tile click with a real mouse (placement was run through the catalogue's own `Place`; a builder shape appeared in the world).
- Locked (Building off) tiles, saved dupes in the list and the two-click delete (no saved copies in the dev session), and a second player.
- The C card's refused state ("View only", nothing offered). As the host, actions are offered even on unowned and static objects, so it needs a second player selecting someone else's prop.

Open:
- None for UI Spawn. The All grid paging (242783e) replaced the 400 cap and is seen in 60–62.
- At 130% the Tools tab's settings column is narrow. That's UI Tools' page; they've been told.
