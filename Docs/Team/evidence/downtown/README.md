# Downtown evidence

Editor dev session (`rp_dev_session 1`, scene `minimal` on `thieves.rpdowntown3t`), snapshot 8ac80f9 (includes 476b255), 2026-12-18.
Shots are 1280×720 renders from one scene camera placed with `run_csharp` (`camera_screenshot`, no UI).

Console on both launches: `Downtown survey excluded 4 leaves on clearance checks: downtown.single136, downtown.single159, downtown.single243, downtown.single252.` / `Downtown openings installed. Doors 275, windows 355, blocked 0.` / `Dev property refresh: bound 18 doors on thieves.rpdowntown3t.`

| Shot | What it shows | Result |
|---|---|---|
| door013-closed.png | Wood single (bldg_013), closed, from the front | No frame-side gap on hinge or latch side (20e9af4) |
| door001-closed.png | Wood single (bldg_001), closed | No gap. Map windows on both sides |
| singlesite304-restored.png | Metal leaf on the angled storefront | Installed again (476b255): 275 doors |
| pairsite410-closed.png | Metal pair (bldg_p410), closed | Leaves meet in the middle; no jamb gap |
| window007-close.png | Fitted frame (07d23c0): jambs, head, glazing bar | Frame sits in the reveal without gaps; glass dark (unlit room behind) |
| window047-close.png | Storefront glass close up | Glass reflects and shows the interior; frame members flush |
| window127-street.png | Transom pair over a storefront, street level | White frame with mullion reads as a real window. Glass black (void behind) |
| window257-street.png | Upper-floor row, street level | Frames and sills on every window. Glass black (no rooms behind, as with the map's own windows) |

Property lock (door013, `rp_dev_property_own downtown.bldg_013 1`, pawn placed and aimed with `run_csharp`, real host RPCs `RequestKeys`/`RequestUse`):

| Step | Seen |
|---|---|
| Keys lock (owner, shut) | locked |
| Use while locked (owner) | opens. The owner holds keys; the lock stays set |
| Keys unlock or lock while open | refused (rattle) |
| Use (close) | shut, still locked |
| `rp_dev_property_own downtown.bldg_013 0`, then Use | the vacant building drops its lock and opens |
| Keys lock while vacant | refused |
| Idle 6 s, aimed, no calls | no change |

Not seen: a second player being refused at a locked door (needs a second player); real key presses (needs focus).
Observed once, not reproduced: between two scripted runs door013's revision went 6→10 and it ended open with no call of mine. A 6 s idle watch showed no change.

## Site survey (2a), snapshot of fadf3f2 era HEAD, 2026-12-18

Raw trace output: side-session-notes `downtown-site-survey-raw.json`. Shots 960×540, one reused camera.

| Shot | What it shows | Verdict |
|---|---|---|
| survey-cell001.png | Courthouse basement cell behind singlecell001: bars, bunk, barred window | Real cell. Used for downtown.cell_1 |
| survey-release.png | Downtown Courthouse front (pair028) with its steps and sign, brick pavement | Real public exit. Used for downtown.release_1/_2 |
| survey-i013.png, survey-i021.png, survey-i001.png, survey-i054.png | Inside the bldg_013/021/001/054 entrances | Plain empty rooms (flats), not shopfronts. Not proposed as stores |
| survey-i410.png | Inside bldg_p410: a tiled lobby with a double door | A hall, not obviously a shop. Not proposed |
| survey-lot373.png | The "lot" the trace found outside bldg_p373 | The public fountain plaza. Rejected as a car lot |

Native spawns under the launch map: 152 info_player_start (public fallback exits for custody exist).
