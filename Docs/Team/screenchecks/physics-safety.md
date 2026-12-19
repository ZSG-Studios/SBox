# Physics Safety shot list
Commit the code is at: HEAD (Physics Safety f5ab8ea, 6ed9cf0, 915692b, dd071c5; suite e601f7c, 84680bc). Screen Check can run every shot below alone: each case is one console command in the editor dev session, no keys or second player.
UI-Matrix rows: none (world behaviour, not a screen). Status rows: D-44 (shots 01–05, 09–11), B-33 (shots 06–07: fixture NPCs are unkillable and unpushable), R-25 (shot 08).

Prop safety draws no panel. These are world shots: one size is enough (`rp_dev_viewport 1920 1080`, default theme). Skip the scale, theme and high-contrast passes. Each `rp_dev_physics` case also writes a `[drn.physics dev] ...` line with PASS/FAIL or the expected value. **Save that console line with each shot**: it is the evidence, and the shot backs it up.

## Setup (once)
- console: `rp_dev_session 1`, then play.
- console: `rp_physics_status`. The log must show `Ghost rule player x drn_ghost = Ignore`, `Rule drn_fixture x drn_ghost = Ignore` and `rule drn_fixture x drn_fixture_pass = Ignore`.
- Before each case: `rp_dev_physics clear`. Camera: third person or the player's view looking at the crate (the case places it in front).

## Shots
| id | Case · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Ghost · spawned inside the player | `rp_dev_physics inside`, shoot within 0.5 s | Crate around the player drawn see-through (about 45% opacity); log `ghosted=True (spawned inside a player)`, `player moved 0` |
| 02 | Ghost · cleared | after 01: `rp_dev_physics step`, wait 1 s, `rp_physics_status props` | Crate opaque again; status line `ghosted=False` |
| 03 | Anti-push | `rp_dev_physics push`, shoot about 0.4 s in | Crate see-through while it passes the player; log `ghosted=True (pushing a player)`, `player moved` under 4 |
| 04 | Throw limit | `rp_dev_physics throw` | Log: "throw 3000" `frozen=True`; "throw 1200" speed at most 500. Shoot the frozen crate hanging in the air |
| 05 | Prop damage blocked | `rp_dev_physics hurt` | Log `PASS: prop impact damage blocked`; HUD health unchanged |
| 06 | Fixture · cannot be killed | `rp_dev_physics fixture` | Scientist NPC still standing; log `alive=True ... PASS`; the crate is see-through as it slides past the NPC |
| 07 | Fixture · real clerk prefab | `rp_dev_physics clerk`, shoot about 0.4 s in | Clerk solid and in place; crate see-through while passing it; after 1.2 s log `clerk: drn_fixture=True physgun_disabled=True moved 0.0 units. PASS` |
| 08 | Vehicle passes a fixture | `rp_dev_physics car`, shoot about 0.6 s in | Buggy inside or past the clerk; clerk not knocked over; log `drn_fixture_pass seen=True, clerk moved` under 4 `... PASS` |
| 09 | Collision spam guard | `rp_dev_physics spam` | Log `frozen=True`; the crate hangs where it was frozen |
| 10 | Unfrozen cap | `rp_dev_physics clear`, then `rp_dev_physics cap` | Log `... 5 frozen: cap 40, cap 41, cap 42, cap 43, cap 44` (the newest five at defaults); five crates hang in the air, the rest have fallen |
| 11 | Real collision pile (observed only) | `rp_dev_physics pile` | Record the log line as it comes: how many of the 8 froze. No pass rule |

## Buttons to click
- None. Prop safety has no screen.

## Not seen here (needs real keys, focus, a second player or a dedicated host)
- Real physgun hold ghosting (needs input), and surf and climb on a held prop. Needs a two-player run.
- A real prop-kill attempt between two clients, and the throw clamp when the client simulates the held prop. Needs a two-player run.
- `rp_physics_reload` with a valid file, an invalid file (keeps the active rules) and `{}` (defaults). Needs a dedicated host: the reader is server-only.
- Lag guard: can't be staged safely.
