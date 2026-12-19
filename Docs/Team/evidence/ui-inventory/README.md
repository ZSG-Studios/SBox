# UI Inventory · editor evidence (2026-12-18)

The Inventory page (`DrnInventoryPage`): equipment slots, item grid, item details, three hotbars, and drag and drop.
These shots come from the editor dev session (`rp_dev_session 1`, dev items) on a snapshot, driven only through
sbox-cli (`run_csharp`, `console_command`, `camera_screenshot`). The editor was never focused and no real mouse was used.

The drags were run through the page's own drag code (`BeginDrag`, `MoveGhost`, `DragEnded`), with a pointer
position set by the script (the `pointerOverride` test seam). Each drop sent the real server request, and the result
was read back from the server's reply (layout encoding, equipment slots).

The shots were taken at commits 54871d4 → 9d36e1d. Later fixes were hotloaded into the running snapshot before the shots listed after them.

| Shot | Viewport (`rp_dev_viewport`) → captured | Look | What it shows |
|---|---|---|---|
| 00-baseline-1920x1080, 00-baseline-bottom | 1920×1080 → 1920×1080 | Default | **Before** the fixes in this run: every hotbar key read "1", the toolbar wrapped onto three rows and the search box ran past the right edge, and the hotbars hugged the left. |
| 01-populated-1920x1080 | 1920×1080 → 1920×1080 | Default | Populated top: tabs on one row, search and sort on the next, equipment beside "Pick an item", 12 items with tints, amounts at the bottom-right, the active weapon checked. |
| 02-bottom-1920x1080 | same | Default | Scrolled to the bottom (272/272): the hotbars are centred, keys 1–0, bar 1 active. |
| 03-details-food-1920x1080 | same | Default | Apple selected: accent border and check, no resize; details show "+15 Food · +5 Water", Use, Discard and Check give. |
| 04-use-food-1920x1080 | same | Default | Use → Survival: "Ate Apple", held 5 → 4. |
| 05-use-refused-1920x1080 | same | Default | Use again → the server refuses with "Already full", shown as one line. |
| 06-drag-valid-equip-1920x1080 | same | Default | Dragging the Vest: the ghost follows the pointer, the source dims, the Armor slot and every hotbar key highlight, and the other slots dim. |
| 07-dropped-equipped-1920x1080 | same | Default | Dropped → the server equipped it: the Armor slot shows Vest and the grid tile is marked equipped. |
| 08-drag-invalid-1920x1080 | same | Default | Apple over Melee: every equipment slot is dimmed as invalid; dropping sends nothing. |
| 09-drag-slot-to-grid-1920x1080 / 10-unequipped-1920x1080 | same | Default | Armor slot dragged onto the grid → unequipped and the slot is empty again. |
| 11-drag-item-to-hotbar-1920x1080 | same | Default | Bread onto hotbar key 6 → assigned (layout read back). |
| 12-drag-hotbar-swap-1920x1080 | same | Default | Key 6 onto key 1 → swapped; all valid keys glow during the drag. |
| 13-drag-hotbar-away-1920x1080 | same | Default | Key 1 dragged off the hotbars → cleared. The crowbar was then moved back to key 1 the same way. |
| 14-hotbar-drink-use-1920x1080 | same | Default | Large water selected on hotbar 2 → Use → "Drank Large water"; Remove from hotbar cleared it, and it was dragged back afterwards. |
| 15-empty-search-1920x1080 | same | Default | Search "zzzz": "No matching items", 0 items. |
| 16-loading-1920x1080 | same | Default | Loading state (a read was faked as lost by the script). |
| 17-error-retry-1920x1080 | same | Default | The browser's own timeout: "Items unavailable · No reply from the server" with Retry. Clicking Retry reloaded the page. |
| 18-equip-button-1920x1080, 19-check-give-1920x1080 | same | Default | The Mask's Equip button equipped it to Special and Unequip cleared it; Check give → "Check sent". |
| 20-clear-confirm-1920x1080 | same | Default | Clear bar 1 → Cancel plus a red Clear confirm; Cancel kept the layout. |
| 21-populated-1024x768 / 23-details-1024x768 / 22-bottom-1024x768 | 1024×768 → 1280×720 capture (4:3 area on the left) | Default | 4:3: Equipment and details as two equal columns (fixed in 9d36e1d; before that, Equipment sat narrow above a full-width details card); the bottom shows all three hotbars. |
| 24-details-2560x1080 / 25-bottom-2560x1080 | 2560×1080 → 1280×720 | Default | 21:9, top and bottom. |
| 26-dawn-130-1920x1080 / 27-dawn-130-bottom-1920x1080 | 1920×1080 → 1280×720 | Golden Dawn, scale 130% | Light palette at 130%. |
| 28-high-contrast-1920x1080 | 1920×1080 → 1280×720 | High contrast | Borders on the tabs, buttons and cards; the selection is clear. |

## Round 3 (snapshot a326363, 2026-12-18)

This round re-shoots the page on HEAD to check three changes: the new tile icons and tints, the selection check mark, and the weapon plates (Theme afeebae). It also checks the Name sort, which now goes by display name (Server 2d352c3). The grid order was Crowbar … Camera, then Apple, Bread, Large water, Medkit, Notebook, Test gas mask, Test vest, as Server expected. Scrolling used wheel events on the page body, with a 2–4 s wait before each shot.

**Capture note:** at interface scale 130%, the native `camera_screenshot` (1280×720) crops the UI instead of scaling it, because the UI root is about 1566×845. Shots 26 and 27 above were cropped this way; the page itself fits (measured: the last hotbar tile ends at y 766, the frame at 802). The 130% shots below are forced to 1920×1080.

| Shot | Viewport → captured | Look | What it shows |
|---|---|---|---|
| r3-01-populated-16x9 | 1920×1080 → 1280×720 | Default | Tinted category plates, amounts at the bottom-right, the green check on the active weapon (Physics Gun), and dark plates behind the white weapon art. |
| r3-02-selected-weapon-16x9 | same | Default | UP-45 selected: accent border plus an orange check, same size as the other tiles; the details card shows "Weapon you carry". |
| r3-03-bottom-16x9 | same | Default | Scrolled to the bottom (272/272): three centred hotbars, keys 1–0, compact tinted tiles with amounts. |
| r3-04-populated-4x3 / r3-05-bottom-4x3 | 1024×768 → 1280×720 (4:3 area on the left) | Default | 4:3: Equipment and details as two equal columns; the bottom (272/272) shows every hotbar. |
| r3-06-populated-21x9 / r3-07-bottom-21x9 | 2560×1080 → 1280×720 | Default | 21:9, top and bottom (225/225). |
| r3-08-gray-130-hc-16x9 / r3-09-gray-130-hc-bottom-16x9 | 1920×1080 → 1920×1080 | Gray, 130%, high contrast | Apple selected (purple border and check); details card with Use, −/+, Discard and Check give; the bottom (386/386) shows all three hotbars and the full rail. |
| r3-10-dawn-130-16x9 / r3-11-dawn-130-bottom-16x9 | 1920×1080 → 1920×1080 | Golden Dawn, 130% | Light palette: weapon art reads on the light plates; Test vest selected with Equip shown. |
| r3-12-drag-vest-armor-16x9 | 1920×1080 → 1920×1080 | Default | Vest held over Armor: Armor glows, the other slots dim, and the ghost sits on the pointer. Dropped → the server equipped it, then dragging the slot onto the grid unequipped it (both read back). |

Gray is now seen (it was "not seen" in round 2).

## Round 4 (snapshot e78e8b6 + 68e0e18 hotloaded, 2026-12-18)

This round re-shoots the Coordinator's four asks:
- Details actions and a fact line (7009d64).
- Equipment as centred rows of three over two (68e0e18; the max-width grid in 7009d64 wrapped 2+2+1 in the editor).
- Hotbars above Items, using Theme's Mini tile (4bb89d2, e78e8b6, Theme 2830b90).
- Theme's key-number inset (e187a19).

All three hotbars now show without scrolling at 1920×1080, 1024×768, 2560×1080 and at 130%. The 16:9 and 130% shots are forced to 1920×1080; the 4:3 and 21:9 shots use the native capture.

| Shot | Viewport → captured | Look | What it shows |
|---|---|---|---|
| r4-01-weapon-details-16x9 | 1920×1080 → 1920×1080 | Default | UP-45 selected: "Weapon · On key 4 of bar 1" and Remove from hotbar. |
| r4-02-food-details-16x9 | same | Default | Apple: "+15 Food · +5 Water", Use, Add to hotbar, −/+, Discard and Check give; equipment three over two; all three hotbars on screen without scrolling. |
| r4-03-bottom-16x9 | same | Default | Scrolled to the bottom (239/239): the item grid under the hotbars. |
| r4-04-drag-medkit-invalid-16x9 | same | Default | Medkit dragged over a hotbar key: every key and slot dims (the Medkit has no hotbar action), and nothing is sent; the layout read back unchanged. |
| r4-05-add-to-hotbar-16x9 | same | Default | Bread → Add to hotbar put it on key 6 of bar 1 (read back from the server); Remove from hotbar then cleared it. |
| r4-06-populated-4x3 / r4-07-bottom-4x3 | 1024×768 → 1280×720 | Default | 4:3: everything down to bar 3 is on screen; the bottom shows the items (242/242). |
| r4-08-populated-21x9 / r4-09-bottom-21x9 | 2560×1080 → 1280×720 | Default | 21:9: all three bars on screen; bottom 201/201. |
| r4-10-gray-130-hc-16x9 / r4-11-gray-130-hc-bottom-16x9 | 1920×1080 → 1920×1080 | Gray, 130%, high contrast | Crowbar: "On key 1 of bar 1"; all three bars visible at 130%. |
| r4-12-dawn-130-16x9 / r4-13-dawn-130-bottom-16x9 | same | Golden Dawn, 130% | Large water: "+40 Water", Use and Add to hotbar. |
| r4-14-mini-tiles-zoom | 3× crop of r4-02 | Default | Mini hotbar tiles: on coloured plates the 9px key number overlaps the glyph (sent to Theme). |

## Round 5 (snapshot 585b9cd, 2026-12-18)

This round checks:
- Server's dev weapon items (611022e): Test pistol (Secondary) and Test crowbar (Melee).
- Theme's Mini readability (f72d2f8).
- Theme's quiet empty cells (1b87c75), used from 6460d07.
- The "Carried weapon" fact line (28570c8).

| Shot | Viewport → captured | Look | What it shows |
|---|---|---|---|
| r5-01-pistol-details-16x9 | 1920×1080 → 1920×1080 | Default | Test pistol: "Gives its weapon while equipped", Equip and Add to hotbar; the new Weapons tab; empty hotbar cells are plain boxes with a centred key number. |
| r5-02-weapons-equipped-16x9 | same | Default | Equip (button) put the pistol in Secondary; dragging the crowbar onto Melee equipped it. Both were read back from the server with no notice. |
| r5-03-drag-pistol-empty-cell-16x9 | same | Default | The pistol held over empty key 7: every hotbar cell, the quiet empty ones included, shows the accent outline and glow; equipment slots that can't take it dim. |
| r5-04-pistol-on-key7-16x9 | same | Default | Dropped: the layout read back with `g:dev.pistol` on key 7 of bar 1. |
| r5-05-mini-zoom | 3× crop of r5-04 | Default | Mini cells: key numbers and amounts on dark pills read clearly against the art; empty cells show only the muted number. |
| r5-06-gray-130-hc-16x9 | 1920×1080 → 1920×1080 | Gray, 130%, high contrast | Test crowbar equipped: Equipped badge, Unequip and Add to hotbar; quiet cells and Mini tiles in high contrast. |

## Round 6 (snapshot 2830667, 2026-12-18)

This round checks the weapon renders: Assets v2 in `ui/drn/weapons` (129091a). DrnItemLook points at them (003d94a), and carried weapons use them instead of DisplayIcon (2830667).

| Shot | Viewport → captured | Look | What it shows |
|---|---|---|---|
| r6-01-renders-dark-16x9 | 1920×1080 → 1920×1080 | Default | The UP-45 (carried) shows the new metal render in the details card and on the Mini hotbar cells: "Carried weapon · On key 4 of bar 1". |
| r6-02-renders-dark-bottom-16x9 (+ -zoom) | same | Default | Item grid: Crowbar (red grip), Physics Gun and Tool Gun in colour, UP-45 and Camera in light metal. All read clearly on the dark plate. The Test pistol shows the UP-45 art (its name word "pistol" maps there), and the Test crowbar shows the crowbar art. |
| r6-03-renders-light-bottom-16x9 (+ -zoom) | same | Golden Dawn | **Stale:** on the light palette the renders drew as solid black silhouettes, because Theme's old weapon tint was applied to every weapon image. Theme's f726f28 (after this snapshot) limits the tint to the upstream white line art, so this needs one more light-palette shot. |

## Round 7 (snapshot 1657429, 2026-12-18)

This round re-shoots the light palette after Theme f726f28, and checks the weapon art taken from the row's weapon prefab (Server 768529e, 1657429).

| Shot | Viewport → captured | Look | What it shows |
|---|---|---|---|
| r7-01-pistol-1911-dark-16x9 | 1920×1080 → 1920×1080 | Default | Test pistol selected: its tile shows the 1911 (Heritage .45) render from its prefab, no longer the UP-45 art. |
| r7-02-renders-light-bottom-16x9 | same | Golden Dawn | The renders keep their shading and colour on the light plates (no more silhouettes; this replaces r6-03): Crowbar, Physics Gun, Tool Gun, UP-45, Camera, Test crowbar and the Test pistol 1911. |
| r7-03-renders-light-top-16x9 | same | Golden Dawn | Test pistol details with the 1911 render, Equip and Add to hotbar; the Mini hotbar cells show the renders on light plates. |

## Buttons clicked once

All the tabs (each shows only its category; All shows 12), sort (cycles Category → Name → Most held), Reload,
Retry, Use (food and drink), Equip, Unequip, Remove from hotbar, Check give, Clear bar 1 → Cancel, and the bar 1/2/3 selectors.
The quantity −/+ buttons were not clicked. **Discard and Protect** were not clicked, so no dev item was destroyed; Protect does not appear for the dev items.

## Not seen

- A real mouse drag (needs focus and real input). The drags above used the page's drag code with a scripted pointer.
- The edge-scroll while dragging near the top or bottom of the page body. It is in code (54871d4) and was triggered by accident once (a pointer held in the bottom band scrolled the page), but it was not shot on purpose.
- A second player for Give. (Gray was seen in round 3.)

## Findings for other roles

- **Theme:** weapon images are small inside the tile, and on light palettes (Golden Dawn, 26) the white weapon art barely shows on the tile.
- **Server:** the "Name" sort orders by item id (dev.mask, dev.vest, goods.apple…), not by display name.
- **Client UI:** in the 16:9 dev viewport the shell is short, so the hotbars sit below the fold. The page scrolls, and dragging near the edge scrolls it.
