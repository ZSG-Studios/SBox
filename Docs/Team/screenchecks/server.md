# Server shot list
Commit the code is at: HEAD
Status rows: P-07, P-11, R-18, U2-13, U2-22, U2-23, U2-36, U4-03 (editor half only). Most of Server's other NV and blocked rows are host behaviour that the editor dev session can't show; their steps are LocalRun rows (see the end of this list).

Several rows are already on other roles' lists. Shoot those there and count them for Server too:

| Status row | Already shot as |
|---|---|
| R-18 Job slot | `ui-inventory.md` 28 (dev.badge in the Job slot) |
| P-11 station screen | `ui-inventory.md` 31 and 38 |
| P-07 job refusals | `ui-commerce.md` J03 (cooldown, requirement, full, return delay) |
| U4-03 job notices | `hud.md` 33 (`rp_dev_job_notice demoted`, `left`, `agenda`) |
| D-13 drop (one player) | `ui-inventory.md` 13–15 |

## Setup (once)
- console: `rp_dev_session 1`
- console: `rp_dev_station` (a workbench box 64 units in front of you; the dev session also places one near the first spawn)
- The dev seed holds goods.apple 5, goods.water_large 2, goods.bread 3, goods.notebook 1, goods.medkit 2, dev.vest, dev.mask and dev.badge. Shots that use items up say so; run them in this order.

Probes below use `S` for the station id: `var S = Game.ActiveScene.GetAllComponents<DrnProcessingStation>().First().StationId;`

## Shots
World and notice shots need only one size: `rp_dev_viewport 1920 1080`, default theme and scale. S05 and S07 are page states and take the full set (three sizes, 130%, one non-default theme, high contrast).

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| S01 | Workbench in the world (P-11) | after `rp_dev_station`, look at it | A plain box on the floor. No floating marker, label, halo or outline. The Use prompt names it "Workbench". |
| S02 | Processing runs to the end (P-11) | run_csharp: `using DarkRPNext; var S = …; GameManager.RequestProcessStart( Guid.NewGuid(), "dev.apple_juice", S );` then wait 11 s and open Inventory | At start the station reports Started; apples go down by 2 and water by 1 straight away. After 10 s it reports Finished and drn.coffee goes up by 1. Nothing else changes. |
| S03 | Cancel refunds (P-11) | run_csharp: start `dev.apple_juice` as in S02, then within 10 s `GameManager.RequestProcessCancel( Guid.NewGuid() );` | The inputs come back (apples and water return to what they were before the start); the station reports Refunded; no coffee is added. |
| S04 | Wrong job refused (P-11) | run_csharp: `GameManager.RequestProcessStart( Guid.NewGuid(), "dev.field_kit", S );` while you aren't Medic | Refused with a short English reason (wrong job); no item changes. Then take Medic (dev.medic) on the Jobs page and repeat: it starts. |
| S05 | Effects shown before equipping (U2-22) | open Inventory, select dev.mask (not equipped) | The details list the explosion resistance (40%) before you equip it. The vest's details show its armour (50). No movement, speed or other effects are listed. |
| S06 | Armour after respawn (U2-23) | equip dev.vest, then `kill` in the console; wait for the respawn | After the respawn the HUD armour reads 50 again and the vest is still in the Armor slot. It isn't doubled and it doesn't drop to 0. |
| S07 | Used-up item keeps its hotbar cell (U2-13, U2-36) | assign goods.bread to bar 1 cell 1 on the Inventory page, then Discard all the bread you hold (Discard → confirm) | The hotbar cell still holds bread, shown as out of stock (dimmed, no amount). It isn't cleared or replaced. Buying or getting bread again makes the cell usable with no re-assigning. |

## Buttons to click (through their handlers)
- Start and Cancel through `RequestProcessStart` and `RequestProcessCancel` (S02–S04). The station screen's own buttons are on UI Inventory's list.
- Equip and Unequip (S06), Discard → confirm (S07).

## Not seen here (needs a second player, a dedicated host or real keys)
These are LocalRun rows. Server has sent QA v2 the steps for the rows not already on `Docs/QA/LocalRun-Checklist.md`:
- R-71 job loadouts, R-46 no weapons in custody, U4-30 required uniforms, P-08 last job seat, P-14 revoke while both are online, D-13 pickup by a second player, D-56 party Doors permission, P-28 and P-27 map change, P-34 restart, P-06 interrupted load, P-41 reconnect refresh, P-42 non-staff staff query.
- Already listed rows: 1–3 (P-05, P-06), 52 (cash drop, P-09), 58 (U2-24, U6-21), 59 (U2-34, U5-46), 46 (U5-09), 86 (P-09 salary), 89 (P-11 on a dedicated host), 84 and 85 (P-40 races, P-14).
- Processing interrupted by walking away, dying or the station going: the dev session refunds the same way, but walking needs real keys.
