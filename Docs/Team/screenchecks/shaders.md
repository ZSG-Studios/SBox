# Shaders shot list
Commit the code is at: HEAD (drn_glass 512f92a; Assets' glass_clear and glass_smoked 6d66ad4)
UI-Matrix rows: none (world materials, not UI)

Shaders v2 takes these shots itself in its own editor turn (EditorQueue R2). Screen Check only re-shoots them when asked.

## Setup (once)
- Play the snapshot's default scene. A dev session isn't needed.
- run_csharp: the probe at `side-session-notes/shaders-v2-glass-probe.cs` in the Coordinator's notes folder. It places glass panes 170 units in front of the camera.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Glass side by side | probe, then `camera_screenshot` | Columns are glass_a (map), glass_c (Sandbox), drn_glass_test and glass_clear. Over the interior card (bottom row) each pane shows the card through it with a visible reflection. Over the black board (top row), black is expected. Where a pane's top edge sticks out over the sky, the sky shows through it. |
| 02 | Same, oblique view | turn the camera 35° yaw and shoot again | Reflections strengthen at a grazing angle. No pane goes solid black over the interior card. |

## Not seen here
- The map's real windows at street level: that's Downtown's turn.
