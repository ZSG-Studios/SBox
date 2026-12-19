# How DXRP sets up doors and windows on rpdowntown3t, and what we take from it

Sources: names and descriptions only, read by the Coordinator from DXRP's cached package, plus the file list of the map package itself (2026-12-18). No DXRP code was decompiled, read, or copied. Nothing here is their code; the plan below uses only the map's own assets and our own code.

## The map ships its own door and window art

The map we load, `thieves.rpdowntown3t` (workshop item 3834411495, cached under Steam's `sbox/download/workshop/content/590830/`), carries these models and materials. They come with the map, so every client that loads it has them.

| Kind | Models and materials (paths inside the map package) |
|---|---|
| Door frames | `models/doors/door_frame.vmdl`, `door_frame_double.vmdl` (materials `door_frame`, `door_frame_metal`); `models/props/frames/doorframe_metal_a.vmdl`; trim-sheet frames `models/props/trim_sheets/doors/wooden_door_frame/wooden_door_frame_single_01a`, `_single_02b`, `_double_02b`; `.../metal_door_frame/metal_door_frame_single_01a`, `_double_02a` |
| Door leaves | `models/props/trim_sheets/doors/wooden_doors/wooden_door_01d.vmdl`, `.../metal_doors/metal_door_04b.vmdl`, `models/3t/logs/door_n_window_logs/logs_door1_right.vmdl` |
| Window frames | `models/props/frames/windowframe_metal_b.vmdl`, `windowframe_metal_c.vmdl` (thin pale metal box frames), `megascans/building/modular_building_roof_window_*.vmdl` |
| Glass | `materials/glass/glass_a.vmat`, `glass_b.vmat`, `glass_dotted_a.vmat`, `materials/hotspots/glass_a_hs.vmat` |
| Building prefabs | `maps/downtown/prefabs/buildings/dt_cornerblock`, `v2/police_station_v2`, suburbs `mcdonalds`, `stripmall`, houses |

## What DXRP's own systems do (from their names and descriptions)

- **Doors.** A door is a part that turns about a hinge axis in its frame's space, around the frame's up axis, by a set open yaw. Doors can be knocked on, locked, bought and sold; keys go to the owner and key holders. That matches what our doors already do (host-run swing, Property locks and keys).
- **Glass.** A glass component on "hundreds of panes": breakable from the host (shards and a break sound), repaired by a wrench after a few seconds, with occlusion tags for glass and doors. The panes are the map's own glass (the `glass_a/b` materials), not spawned window props.
- **Shutters.** A roll-up shutter component.

The point that matters for us: DXRP's windows read well because they are the map's own glass and frames, with behaviour added on top. Ours were spawned cubes with a material the engine could not compile, which rendered flat black.

## Our rebuild (Downtown, in our own code)

1. **Inventory first** (editor slot #2c): for each surveyed opening, list what the map already has there: glass faces and their material, frame models, door models. Script: the Downtown role's `inventory.cs` (not in the repo).
2. **Windows.** Where the map already has its own pane, keep it and add nothing over it except behaviour. Where an opening is bare, place the map's `windowframe_metal_b/c` sized to the opening and a pane in the map's `glass_a/b` (or Assets' `drn_glass` materials, 6d66ad4, if the map's glass does not render), with the lit interior card behind panes over a void.
3. **Doors.** Frames from the map's door-frame set, single or double to match the opening; leaves from `wooden_door_01d` (wood) or `metal_door_04b` (steel), hinged about the frame's up axis. Our host swing, locks, keys, Property groups and custody city-locks stay as they are.
4. **Later:** breakable glass with wrench repair, as our own system, after the rebuild is seen and accepted.

## Status (2026-12-19, after R1)

- **Step 1, inventory: done, with a finding that changes steps 2–3.** The map's frames, doors and glass are baked into its world mesh, not placed as separate models, so nothing can be listed per opening by script; they can only be seen. The map's own door, frame and window models still load as resources (sizes: `door_frame` 10 × 64 × 112, `door_frame_double` 116 wide, `windowframe_metal_b` 128 × 128, `_c` 128 × 60, trim-sheet leaves 47 × 108).
- **Step 3, doors: already in this shape.** Our doors are leaves only, hung inside the map's baked frames (no frame of ours), using Facepunch's `wooden_door_01c` / `metal_door_01a` and, offline, the map's own trim-sheet leaves (`wooden_door_01d`, `metal_door_04b`). Seeing them side by side with DXRP's look is the R9 check.
- **Step 2, windows: decided by eye in R9.** Panes are drn_glass now (Shaders R2 verdict, 9f5b5e08). R9 looks at whether our fitted frame doubles up on a baked map frame; where it does, the frame is dropped and only the pane stays.
- **Step 4** (R-06, breakable glass and shutters) starts after R9.

