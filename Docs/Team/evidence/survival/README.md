# Survival evidence

Editor dev session (`rp_dev_session 1`, scene `minimal`), snapshot of commit 02d5d42, 2026-12-18. Driven only through sbox-cli (`run_csharp`, `camera_screenshot`); the editor window never had focus.

| Shot | Viewport | What it shows |
| --- | --- | --- |
| [hud-vitals-1920x1080.png](hud-vitals-1920x1080.png) | 1920×1080 (camera render) | Vitals card with Food 55, Water 72, Stamina 58 (Food and Water set through the dev state, stamina spent through the meter) |
| [hud-vitals-card-crop.png](hud-vitals-card-crop.png) | crop of the shot above | The card close up. The Stamina value reads "25" while the bar is at 58: a stale label from an earlier low value (HUD: the value label does not clear when it becomes empty) |

Checked through `run_csharp`:

| Check | Result |
| --- | --- |
| Push arrives | `DrnSurvival.Available` true, Food and Water 100, `FoodTrend` -1 |
| Drain | Dev Food 99.90 and Water 99.87 after about 6 s (60 s and 45 s per point) |
| Stamina component | `DrnStaminaMovement` attached to the local player |
| Eat when full | `goods.apple: Already full` |
| Eat when hungry | Food 40 → 55, `goods.apple: Ate Apple`, apples 5 → 4, `FoodTrend` +1 |
| Refusals | `goods.notebook: Not food or drink`, `drn.burger: Item not owned` |
| Exhaustion | Stamina 0: Exhausted, RunSpeed 275 (walk), CanJump false. After 1.8 s: 12, still exhausted. After 4.3 s: 50, recovered, RunSpeed 475 |

Not seen: real sprint and jump key presses (need focus and keys), starvation damage over time, respawn floor, reconnect memory, the dedicated host path (only the dev stand-in runs in the editor), other viewports, 130% scale and colour themes.
