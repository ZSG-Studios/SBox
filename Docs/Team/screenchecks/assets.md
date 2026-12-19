# Assets shot list
Commit the code is at: HEAD (props b20d110; store props 7de1a0b/66379a6; vehicles c8826f0, rigged vans ebcb029/c6c2857; police weapons edcf97c; outfits f90d309; window materials 6d66ad4; ATM baf64fc; scripts 1065ca3/ae7c46b)
UI-Matrix rows: none (world models and materials, not UI)

Assets v2 takes these shots itself in its own editor turn (EditorQueue R5); every shot below is also complete enough for Screen Check to take without Assets. The scripts are in `Docs/Team/evidence/assets/editor-check/`.

## Setup (once)
- No scene or dev session needed: each script builds its own scratch scene and destroys it.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 00 | Load check (text) | run_csharp `check-load.cs` | Every model and material loads with no error; physics hulls present; each of the 11 outfit prefabs has DrnBusinessNpc with its Role, a Dresser with clothing, and the citizen model. |
| 01 | Props lineup | run_csharp `check-shots.cs` → `props-lineup-wide.png` | ATM, counter, shelf, wall sign, lot sign, bollard, mailbox, bulletin board, cash, handcuffs, baton, ambulance, service van and buggy are lit and textured (no checkerboard or error model). |
| 02 | Store props close | `props-store-close.png` | Counter's register faces the staff side (-X); price strips orange; no z-fighting. |
| 03 | Vehicles close | `props-vehicles-close.png` | Stripes and decals clean; wheels on the floor. |
| 04 | NPC lineup | `npc-lineup.png`, `npc-lineup-left.png` | All 11 roles dressed in their own outfits, facing +X, standing on the floor. |
| 05 | Window materials | `window-materials.png` | Frame near-white; glass reads as dark reflective; interior card shows its lit room. |
| 06 | Map overview | run_csharp `check-map.cs` → `Assets/textures/drn/map/downtown_overview.png` + `.json` | Whole downtown map visible top-down, image up = world +X; the JSON mapping places a known spot (spawn) at the right pixel. |
| 07 | Driveable vans (R-04) | `check-shots.cs` → `vehicles-drive-side.png`, `vehicles-drive-wide.png` (clones Settings' `prefabs/drn/vehicles/ambulance.prefab` and `service_van.prefab`) | Four wheels touch the floor at each corner, none sunk or floating; front wheels at the front; body upright, not rotated or flipped. Load-check log lists bones wheel_{fl,fr,rl,rr}, *_steer, *_spin, steering_wheel, pedal_* with model positions (wheels at X ±70, Y ±41, Z 24). |
| 08 | Dropped cash (R-15) | Play mode on the dev scene, then console `rp_dev_session 1`, then `rp_dev_cashdrop 50`; `ui_screenshot` | A green banded bundle lies on the ground in front of the player. A plain green box means cash_bundle.vmdl did not compile (fail). |
| 09 | Police weapons (R-49) | `check-load.cs` log (police section) | handcuffs.prefab and baton.prefab (and their _vm/_wm) clone with DrnHandcuffsWeapon / DrnBatonWeapon and our models, no missing-model error. |
| 10 | Compiled copies (R-16, B-44, R-27) | After 00–09, `powershell -File Tools/Release/Test-DedicatedBundle.ps1 -SkipBuild`, read `UNCOMPILED.txt` | No Assets/ resource of ours listed (ATM, store set, vehicles incl. *_drive, window vmats, outfit_*, props, police). |

## Not seen here
- Props in their real map positions: that's Downtown's, Stores' and Communication's placement.
