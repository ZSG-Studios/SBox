# Theme evidence

Steam editor play mode (`scenes/minimal.scene`), theme gallery (`DrnThemeGallery`, editor only), 2026-12-18. Real viewport 1537×829. Sizes are set with `rp_dev_viewport`, and each row gives the layout size and the drawn size in the viewport.

| Shot | Size (layout → drawn) | Palette | What it shows |
|---|---|---|---|
| 60-gallery-1024x768-top | 1024×768 → 1440×1080 layout, 1105×829 drawn | Default | 4:3: detail slots stack to one column; item tiles, drag states |
| 61-gallery-2560x1080-top | 2560×1080 layout, 1537×648 drawn | Default | 21:9: found the compact tile label "Toolgun" wrapping; fixed in the commit with this README |
| 62-gallery-1920x1080-top | 1920×1080 layout, 1473×829 drawn | Default | buttons, fields, tiles, item tiles (amount bottom-right, equipped check, marker, empty) |
| 63-gallery-1920x1080-middle | 1920×1080 | Default | drag states (Dragging faded, Drop here accent glow, Can't drop dimmed); DrnDetailSlot placeholder vs chosen, same height |
| 64-gallery-gray-highcontrast-top | 1920×1080 | Gray + high contrast | contrast-tinted item glyphs; found the search placeholder nearly invisible |
| 65-gallery-gray-highcontrast-middle | 1920×1080 | Gray + high contrast | lower part of the gallery |
| 66-gallery-dawn-top | 1920×1080 | Golden Dawn | Selectable list rows (radio mark at the right, none of them grow), jobs rows, empty state |
| 67-gallery-2560x1080-tilefix | 2560×1080 | Default | 21:9 after the tile label fix |
| 68-gallery-gray-highcontrast-placeholder | 1920×1080 | Gray + high contrast | the search placeholder readable after the fix |
| 69-hud-1920x1080-preview-follows | 1920×1080 layout, drawn 1503×845 in a 1566×845 viewport (snapshot 855c69a, rp_dev_session 1) | Default | Player HUD under `rp_dev_viewport`: HudCanvas 1503×845, notices 16px inside the right edge, hotbar centred. Protection's shot 40 was taken on 4c9ccfc, before the harness fix |

Measured: a Selectable row is 587×41 whether selected or not. Not seen: the M-menu pages, since the minimal scene has no player and the editor wasn't focused. Interface scale 130% is not shot here, because the gallery doesn't use it; the M-menu and roster owners check it.

## Slot refresh check (2026-12-18, snapshot 0a389ca, measured with sbox-cli `run_csharp`, no screenshot)

Gallery card "Late header actions": a count that changes every 2 s and Apply that appears after 3 s, read once a second from the live panel tree.

| Snapshot | Header badge over 10 s | Apply in header | Body |
|---|---|---|---|
| 833f290 (OnParametersSet rebuild only) | stuck at 0 | never | follows (Loading… → Loaded) |
| bd73fa8 (+ Revision from the card) | stuck at 0; the card's OnParametersSet ran once only | never | follows |
| 0a389ca (named slots refresh at 10 Hz) | 0, 1, 1, 2, 2, 3, 3, 4, 4, 5 | from 3 s | follows |

At 0a389ca the card built 21 times in 2 s. The Apply panel and all 5 text entries in the gallery were the same instances afterwards, so focus and hover aren't reset. Not seen: Home's "Staff online" badge, which needs a second player with staff rights.

## Editor slot (2026-12-18, snapshots c9eeac3 and c03a162, real viewport 1566×845, no focus)

| Shot | What it shows |
|---|---|
| 70-home-grid-1024x768 | Jobs at `rp_dev_viewport 1024 768`: drn-grid cols-2 keeps two columns (6 cells, 3 rows). Taken at c9eeac3, where the right column was 6 units wider (434 vs 428); at c03a162 they measure 430 and 432 (pixel rounding), at 1024×768 and 1920×1080. |
| 71-line-height-probe | One `.drn-text` label per line-height (none, 1, normal, 20–24px, 1.45) on a coloured box: drawn text stays inside the laid-out box in every case. |
| 72-scrollbox-text-probe | UI City's Notices structure rebuilt (row of basis-0 cells, 200-tall column, `overflow-y: scroll` box): the label is laid out 97 units for 5 drawn lines at 15 px spacing, so layout and drawing agree. UI City's 1.45× gap did not reproduce. The real Notices page had no notice packs in this snapshot. |

Frame time with the M menu open (3 s samples): 11.17 ms/frame with 15 slot panels building 165 times a second, 11.12 ms on Jobs and 11.11 ms on Home with 8 panels at 80 builds/s. The slot refresh's cost is within noise, well under 0.5 ms. Not measured: the menu closed (closing needs a key).

## 4:3 text wrap check (2026-12-18, snapshot 1cf6f94)

| Shot | What it shows |
|---|---|
| 73-notices-1024x768-wrap | City → Notices with UI City's six test notices (its fakenotices.cs and pickrow.cs) at `rp_dev_viewport 1024 768`. The heading fits on one line, and the message (318 units wide, 349 tall) wraps at its box width, about 248 px drawn at scale 0.782. Layout and drawing agree, so UI City's earlier 4:3 wrap gap did not reproduce. |
| 74-notices-native | The same notice with no preview, for comparison. Setting the message box's `ScrollOffset` to its end (171/171 px) from `run_csharp` did not move the drawn text, with or without the preview, so the scrolled-to-the-end state is not seen. |

## 4:3 text wrap, UI City's exact steps (2026-12-18, snapshot 982c1e7)

Order: play_start, `rp_dev_session 1`, `rp_dev_viewport 1024 768`, then UI City's go.cs, fakenotices.cs, pickrow.cs and msgwheel.cs, in a fresh play session.

| Shot | What it shows |
|---|---|
| 75-notices-4x3-fresh-open | Heading on one line. Message label box and its wrapped text block (`TextLayoutRect`, read by reflection) both 249×273 px at 722,389; font 12.519 px; scale 0.7824 on the label and the root (1127×845). |
| 76-notices-4x3-scrolled-end | After msgwheel.cs (scroll 171 px) and a 9 s wait, the message ends at "midnight." on its last line. |

UI City's cut-off (bb44420, ui-city/72) did not reproduce at this snapshot.
