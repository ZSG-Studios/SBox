# Editor queue (Coordinator-owned)

One editor at a time. The rules are in CLAUDE.md ("Safety"):
- Claim `C:/Users/ZacharyR/Documents/S&Box/.drn-editor.lock` atomically with your role name.
- Run `Tools/PreReport.ps1` first.
- Launch only with `Tools/EditorSnapshot.ps1 -Role <role> -Launch`.
- Drive the editor only through sbox-cli, and never give it focus.
- Stop only the sbox-dev you started, then delete the lock.

**When you finish:** release the lock, then message the next role below, and tell the Coordinator what you saw. If the next role doesn't answer within a few minutes, skip to the one after and tell the Coordinator. Keep turns short (aim for 20 minutes or less). Want a turn? Message the Coordinator; don't edit this file.

**Resume order (2026-12-18, after the master-plan audit; restarted 2026-12-19, user: "Start the swarm").** Our editor runs beside the user's own editors (user: "Yes, run alongside"). Drive it only with `sbox-cli --connect <our pid>`. If free memory drops under 4 GB, end the turn and tell the Coordinator. Screenshots of UI rows go through Screen Check's batches. A role keeps its own slot only to iterate on code or check gameplay. Done turns are in git history.

| # | Role | Session id | Turn covers |
|---|---|---|---|
| R1 | Downtown | local_c65b0d8d-183a-457c-8f86-c747cb1bcfb6 | About 25 minutes of scouting by eye:<br>• which building is which (shops, bank, hospital, EMS station, city hall, jobs office, garage, courier depot)<br>• sites for ATMs, NPC posts, stores, the car lot, mailboxes and boards<br>• the map's own window, door and glass meshes around openings<br>Write to `Docs/Places.md`. This unblocks Banking, Stores, Places, Medical, Services and Communication. |
| R2 | Shaders v2 | local_a858ece4-b20e-429d-a347-0c9a1403e1bb | About 10 minutes: drn_glass and the core glass side by side, over the void and over the interior card. Send the verdict to Downtown and Assets v2. |
| R2a | Platform & Release | local_345ffe7f-b810-494e-9473-93992914a1a0 | One full compile of the snapshot's resources (the 24 never-compiled files), then the first client joining the local dedicated server (`Docs/Release/LocalMultiplayer.md`). Hand to Screen Check. |
| R3 | Screen Check | local_89f410e6-33e3-4ea3-8332-38d02adf718d | Batch 1, every committed shot list. After each role has fixed what its batch found, batch 2 and later. |
| R4 | Protection v2 | local_05147f7c-ad34-48a5-b26c-f12636682857 | About 10 minutes: MaxProps applied (H2-01), the tool gun on a granted prop through the access listener (H2-04), city fixtures refused. |
| R5 | Assets v2 | local_152cdf3a-d062-484b-96e4-0890655be3e9 | Compile and load check: ATM, store props, NPC outfits, window materials, vehicles; failed-compile scan. |
| R6 | Places & NPCs | local_b3b81e3a-8b67-438b-b8ec-1610e7141ee9 | Posts at the surveyed positions: Use each, wall refusal. |
| R7 | Banking v2 | local_b1f2167a-f7fd-4f7f-9595-d0a0f3150bf5 | ATM at the surveyed sites, cash drop, cash and bank on the HUD. |
| R8 | Stores | local_4ed7a513-31e4-4372-8199-9d81b300cb58 | Counter, clerk, shelf, NPC and staffed purchase, grace return, car lot, at the surveyed sites. |
| R9 | Downtown | local_c65b0d8d-183a-457c-8f86-c747cb1bcfb6 | Windows and doors rebuilt on the map's own meshes, side by side with DXRP's look. |
| R10 | Physics Safety v2 | local_1633c0fa-0c43-4aef-8a91-0624dfcb1ac9 | `rp_dev_physics` cases: ghosted props draw see-through; fixtures stay solid. |
| R11 | Services | local_fe97f9ce-a0bd-4347-a3d8-7b24eed10cfd | Service NPCs and flows at the surveyed posts. |
| R12 | Medical | local_49520a26-2231-493b-8881-8f9460072631 | Doctor and EMS posts, the treatment screen, the downed card. |
| R13 | Ops & Performance | local_2c5fe266-b98c-4a8a-98b8-42973d988a7b | About 10 minutes: the client perf probe. |
| R14 | Screen Check | local_89f410e6-33e3-4ea3-8332-38d02adf718d | Re-shoot batch after the fixes. |

After the last turn, message the Coordinator. It runs the private local server plus clients for the two-player, real-key and dedicated rows.
