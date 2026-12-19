# Physics Safety: editor evidence (2026-12-18)

Editor check on the shared snapshot of e073660 (Tools/EditorSnapshot.ps1 -Role physics -Launch, minimised, never focused),
driven only through sbox-cli run_csharp / console_command / camera_screenshot. One local host player, default rules
(no physics-safety.json). Props spawned through Sandbox's `PropSpawner` (`models/citizen_props/crate01.vmdl`) followed
by the same `Global.ISpawnEvents.OnPostSpawn` that `GameManager.SpawnAndUndo` raises. Scripts in `scripts/`; every
`[drn.physics]` line the run logged is in `console-drn-physics.log`.

| Check | How | Seen |
|---|---|---|
| Ghost collision rule installed | `rp_physics_status` | `Ghost rule player x drn_ghost = Ignore`; `PhysicsWorld.CollisionRules.Pairs` has player/playercontroller × drn_ghost = Ignore |
| Spawn inside a player ghosts it in the same frame | s5, s6 | `ghost=True` same frame; tint alpha 0.45 a second later; player not pushed (position unchanged) |
| Spawn clear of players stays solid | s5 | `ghost=False`, tint 1.00 |
| Ghost renders translucent | s6 + side camera | [01-ghost-spawned-inside-player.png](01-ghost-spawned-inside-player.png) |
| Unghost once the player leaves | s7 | player moved 150 u away: `ghost=False`, tint 1.00 |
| Held prop near a player ghosts | s9 (`IPhysgunEvent.OnPhysgunPickup` + `DamageBlame.Blame` each tick, 90 u from the player) | `ghost=True` tint 0.45; [02-ghost-held-near-player.png](02-ghost-held-near-player.png) |
| Dropped and clear unghosts | s10 | `ghost=False` |
| Throw clamp | s7: velocity 1500 u/s + Blame | speed clamped to 500, still moving |
| Fling freeze | s7: velocity 4000 u/s + Blame | speed 0, MotionEnabled false; log `froze drn_test_fling … thrown at 4000 u/s (limit 2500)` |
| Prop impact damage blocked | s7: `Player.OnDamage` impact 40 from an unfrozen player prop | health 100 → 100; log `blocked prop impact (40 damage) …` |
| Player-made object damage blocked | s7: generic 10 from the same prop | health 100 → 100 |
| Ordinary damage still lands (control) | s7: generic 5, no attacker | health 100 → 95 |
| Per-player unfrozen cap (40) | s8: 45 more crates (49 unfrozen) | newest 9 frozen (indices 36–44), 40 unfrozen; log `froze 9 of …'s props: 49 unfrozen (limit 40)` |
| Lag guard | s10: 36 moving crates, main thread stalled 7 × 220 ms | all 36 frozen; warning `lag guard froze 36 moving props after 5 frames over 150 ms (last 223 ms). By owner: …` |

Not seen here (need real input or a second player; QA LocalRun-Checklist rows 26–34): walking through a ghost with
real movement, a real physgun grab/throw, prop pushing/surfing/climbing by another player, vehicle damage allowance,
collision-spam guard, physics-safety.json reload with custom values.
