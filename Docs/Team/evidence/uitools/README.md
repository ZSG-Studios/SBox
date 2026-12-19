# UI Tools evidence: Q menu Tools tab, tool settings and presets, tool helper card, C object card

Steam editor play mode (`scenes/minimal.scene`, hosting, `rp_dev_session 1`), 2026-12-18. Snapshots at db92179 (shots 01–17,
22) and 847f5b3 (19–21, 23: after the slider, key cap and helper-card fixes in 847f5b3) and d4cf655 (24–28, after the 9b94041 polish).

Launched with `Tools/EditorSnapshot.ps1 -Role uitools -Launch`: minimised and never focused, with no mouse or keyboard input.
Driven only through sbox-cli `run_csharp`: Q pinned open (SpawnMenuHost `stickOpen`), the catalogue's own `Go("tools")` and
`SetQuery`, the Tools page's own `Use(mode)` (as a row click does), panel `onclick` events on buttons, and mouse-wheel events to
scroll each pane. Every shot is 1566×845 (`camera_screenshot`, the editor viewport). Sizes come from `rp_dev_viewport W H`.
130%, Gray and high contrast come from an unsaved settings draft, cancelled afterwards (nothing saved).

| # | File | Size (logged) | Look | State | Result |
|---|---|---|---|---|---|
| 01 | 01-1920-rope-populated.png | 1920×1080 → drawn 1502×845 | Default 100% | Populated: grouped list, Rope active, its settings | OK; slider thumbs off the fill → fixed 847f5b3 (19) |
| 02 | 02-1920-list-bottom.png | 1920×1080 | Default | Tool list scrolled to the bottom (124/124) | OK: Duplicator last, padding below |
| 03 | 03-1920-search-nomatch.png | 1920×1080 | Default | Search "zzzz": "No tools match" | OK |
| 04 | 04-1920-picked-not-active.png | 1920×1080 | Default | Remover chosen, not the active tool: "Use tool" | OK |
| 05 | 05-1920-light-active.png | 1920×1080 | Default | Light active: description, presets, groups, chips, key boxes | OK |
| 06 | 06-1920-light-sheet-bottom.png | 1920×1080 | Default | Settings pane scrolled to the bottom (264/264), header fixed | OK |
| 07 | 07-1920-remover-active-nosettings.png | 1920×1080 | Default | Remover active: "No settings" | OK |
| 08 | 08-1024-light-top.png | 1024×768 → layout 1440×1080, drawn 1127×845 | Default | Light active | OK |
| 09 | 09-1024-both-bottom.png | 1024×768 | Default | Both panes scrolled to the bottom | OK |
| 10 | 10-2560-light-top.png | 2560×1080 → drawn 1566×661 | Default | Light active | OK |
| 11 | 11-2560-rope.png | 2560×1080 | Default | Rope active | OK |
| 12 | 12-1920-130-gray-rope.png | 1920×1080 | Gray 130% | Rope: Material field shows its full path (3fda72d) | OK |
| 13 | 13-1920-130-gray-light.png | 1920×1080 | Gray 130% | Light active | OK |
| 14 | 14-1920-130-gray-bottom.png | 1920×1080 | Gray 130% | Both panes at the bottom (448/448, 663/663) | OK |
| 15 | 15-1920-hc-light.png | 1920×1080 | High contrast | Light active | OK: every row, chip and field outlined |
| 16 | 16-1920-hc-picked.png | 1920×1080 | High contrast | Remover chosen, "Use tool" | OK |
| 17 | 17-1920-helper-light.png | 1920×1080 | Default | Helper card (Light), before the fix | F: key glyphs drawn at full size → fixed 847f5b3 (20, 21) |
| 19 | 19-1920-sliders-fixed.png | 1920×1080 | Default | Light active after 847f5b3 | OK: each thumb sits at the end of its fill |
| 20 | 20-1920-helper-fixed.png | 1920×1080 | Default | Helper card beside the "City guide" pointer | OK: shown, small caps, three hints |
| 21 | 21-helper-card-crop.png | crop 204×98 | Default | Helper card close-up (`ui_screenshot .guide`) | OK |
| 22 | 22-1920-c-menu-no-target.png | 1920×1080 | Default | C mode, nothing aimed at | OK: no card, no "Nothing selected" |
| 23 | 23-1920-after-clicks.png | 1920×1080 | Default | After onclick on Spotlight, Point Light, Save, Defaults, Delete | Not verified: events dispatched, no visible change |
| 24 | 24-1920-polish-light.png | 1920×1080 | Default | Light active after the 9b94041 polish | OK: one chip style for booleans and enums, gap above CONSTRUCTION and PRESETS, controls fill the pane, identical preset buttons |
| 25 | 25-1920-polish-rope.png | 1920×1080 | Default | Rope active after 9b94041 | OK |
| 26 | 26-1024-polish-light.png | 1024×768 → layout 1440×1080 | Default | Light active after 9b94041 | OK |
| 27 | 27-1920-130-gray-polish.png | 1920×1080 | Gray 130% | Light active after 9b94041 | OK; the Defaults button draws lighter than Save and Delete (likely hover from the minimised editor's cursor; not confirmed) |
| 28 | 28-1920-hc-polish.png | 1920×1080 | High contrast | Light active after 9b94041 | OK |

Fixed during this turn (847f5b3): slider thumb measured against the whole row (value label included) instead of the track; key
glyphs unsized because DrnBinding replaces the classes a parent gives its root (helper card and key settings now wrap it); the
helper card was hidden by the far "City guide · 16 m" pointer, which is on screen almost everywhere, and now yields only to a
service's Open prompt (`near`).

Not seen:
- Builder shape wheel: needs the shape-menu key held (setting `ShapeMenu.IsOpen` is reset by the tool next frame). Needs real keys.
- C object card with a target: needs aiming at a prop; UI Spawn's evidence 21 and 46 show it at 100% and 130%.
- Locked tool rows: every tool was allowed in the dev session (0 locked rows); needs a city policy that removes a tool.
- Key capture (click a key box, press a key), slider drag, and the effect of the preset buttons: need real mouse and keyboard focus.
- Helper card at 1024×768, 2560×1080, 130%, Gray and high contrast: shot at 1920×1080 default only.
