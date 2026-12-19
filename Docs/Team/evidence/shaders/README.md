# Shaders evidence

## R2 glass side by side (2026-12-19, snapshot 9e15e45, Steam sbox-dev 26.12.18, scene minimal, play mode)
The probe is `shaders-v2-glass-probe.cs` (in the Coordinator's notes folder), plus a level camera aimed at the panes. Each column has two panes 170 units from the camera. The top pane is over a backing 30 units behind it. That backing was meant to be `materials/dev/black.vmat`, which doesn't exist, so it drew the red missing-material checker, which works as a see-through test. The bottom pane is over `materials/drn/window/interior.vmat`. The pane tops stick out over the sky.

| File | View | Columns, left to right | What it shows |
|---|---|---|---|
| glass-side-by-side.png | 1600×900, head-on | glass_a (map, core glass.shader), glass_c (Sandbox, core glass.shader), drn_glass_test, glass_clear (Assets, drn_glass) | **Core glass is solid black over everything**, over the backing, over the interior card and over the sky. drn_glass is see-through: the checker, the interior card's warm glow and the sky show through, lightly tinted. |
| glass-side-by-side-35deg.png | 1600×900, yaw +35° | same | Same result at an angle. Both core panes are black slabs; the drn_glass panes stay clear, with a faint sky reflection at the far edge. |

Materials as loaded (run_csharp):
- All four load with IsError False. glass_a and glass_c report shader `shaders/glass.shader`. drn_glass_test and glass_clear report `shaders/drn_glass.shader`, and Quality reads 0.
- The console shows one warning for drn_glass: "compiled, but doesn't load here: Resource header version 9, expected 12". That's the known harmless startup-compile warning (see the Shaders main notes). It stops once the editor's own `drn_glass.shader_c` is committed, which this change does.

**Verdict:** the black windows aren't only the void showing through. Core `glass.shader` renders black in this s&box build even over a lit interior card. Glass materials should use `shaders/drn_glass.shader`.
