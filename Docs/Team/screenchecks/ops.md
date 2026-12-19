# Ops & Performance shot list
Commit the code is at: HEAD
UI-Matrix rows: none. These are measurements, not screens.
Status rows: U4-44 (no panel leaks or per-frame rebuilds), D-79 / U4-43 / U5-63 (client perf probe).

Ops runs this in its own editor turn (R13). If Screen Check's batch reaches it first, run it as below; it needs no help from Ops. It takes no screenshots, it writes one JSON file.

## Setup (once)
- Editor launched with `Tools/EditorSnapshot.ps1 -Role <your role> -Launch`; note the pid it prints.
- No play mode needed beforehand: the driver sends `rp_dev_session 1` and starts play itself.

## Measurement
| id | What | How to run it | Pass rule |
|---|---|---|---|
| P01 | M menu open/close: 10 cycles, retained panels after each (U4-44) | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Invoke-DrnPerf.ps1 -Role <your role> -EditorPid <pid> -Idle 120 -Menu 120 -Cycles 10 -Viewport "1920 1080"` (about 6 minutes: 2 min warm-up, 2 idle, 2 menu open, then the cycles) | In `menuCycles`, `panelsAfterEachClose` stays flat from cycle to cycle and `retainedPanelGrowth` is about 0 (no leak). The script prints the budget table; every row PASS, or "not seen" |
| P02 | Idle frame cost and allocations, HUD only | same run (the `idle` window) | frame p50 and p99 and allocations per frame within `Tools/Ops/Perf/budgets.json` |
| P03 | Menu open: first frame, settle time, worst frame | same run (`menuOpenFirst`, `menuOpen`) | within budgets.json |

The result lands in `Docs/Team/evidence/ops/perf-<commit>-<UTC time>.json`. Leave it uncommitted, and message Ops (local_2c5fe266-b98c-4a8a-98b8-42973d988a7b) with its path. Ops commits it and reports the rows.

## Not seen here
- If the probe notes "rp_help did not open the M menu ... may need window focus", the menu rows are **not seen: needs focus**. Don't give the editor focus; leave them for the Coordinator's local run.
- Frame time on a player's machine with focus, 64-player tick share and network rates: D-80, local dedicated run only.
