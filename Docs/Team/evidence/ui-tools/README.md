# UI Tools evidence

Editor turn 2026-12-18: snapshot d235e45 with e0ceeec and c5fbb55 hotloaded, play mode with `rp_dev_session 1`. All shots are 1537×829 UI captures (editor game view, no `rp_dev_viewport` set), default theme, scale 100%. The Q menu was opened through code (the `drn.ui.spawn.tab` cookie and a pin), not by a key.

| File | Shows | Seen |
|---|---|---|
| 01-rope-probe-1920x1080.png | A rope made through the toolgun's Create action, drawn between two boxes (LineRenderer with rope01.vmat, SpringJoint present) | Rope works at the action, server and render level. The physical mouse click needs focus: not seen |
| 02-rope-sheet-before-width-fix.png | Rope sheet before c5fbb55: the material grid held to 3 columns by the control width cap | Bug, fixed in c5fbb55 |
| 03-rope-sheet-material-grid.png | Rope sheet: Length, Width, material grid with search, category chips, rope looks first, check mark on the selected swatch | Seen |
| 04-material-grid-scrolled-bottom.png | The material grid scrolled to the bottom with "Show 60 more" | Seen |
| 05-builder-sheet-material-grid.png | Builder: shape chips, sliders, toggles and the same material grid (no rope looks; keyword categories with counts) | Seen |
| 06-slider-sheet-rope-looks.png | Slider: Friction, Radius, Collision, material grid with rope looks first and the selected swatch checked at the same size | Seen |
| 07-light-sheet-toggle-groups.png | Light: type chips, rope length, inputs, the Light and Animation toggle groups | Seen |

Not seen in this turn: 1024×768, 2560×1080, 130% scale, other themes and high contrast; the real mouse click on a rope (needs focus).
Picking tile 7 ("Cinderblocks 01 hs") set the rope's material, and the next rope rendered with it (probe output, no separate shot).
