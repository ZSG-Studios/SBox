# Survival shot list
Commit the code is at: HEAD (Survival e7eaa05, the dev movement readout in this commit; HUD aaf6368 status chips, 4021e97 walking icon, 5474351 chips from DrnStatusEffects)
UI-Matrix rows: Vitals card (states "food or water low or empty", "a need turned off", "dead"; the status chips under the bars)

The vitals card and its chips are HUD's; Survival supplies the values. Pass rules below are what Survival's data must produce. Layout faults go to HUD v2.

## Setup (once)
- console: `rp_dev_session 1`
- console: `rp_dev_needs reset`, then `rp_dev_needs freeze` (Food and Water hold still and show no countdown; stamina still recovers, so shoot exhausted states at once)
- console: `rp_dev_needs` prints the current food, water, stamina and move % to the log; read it after every step to confirm the state before shooting. A second log line shows what DrnStaminaMovement has applied to the player: `walk W of B, run R of B, sprint allowed|blocked, jump allowed|blocked`. It updates on the next frame, so run `rp_dev_needs` (no arguments) once more before reading it.
- The dev profile holds `goods.apple`, `goods.bread`, `goods.water_large` and `drn.coffee` for the consume shots.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Vitals · all full | `rp_dev_needs reset`, `rp_dev_needs freeze` | Food, Water, Stamina rows at 100, normal tone; no status chips |
| 02 | Vitals · hungry | `rp_dev_needs all 100`, `rp_dev_needs food 20` | Food row warning tone and walking icon (slowed, log says move 85%); one chip "Hungry" with warning border. Frozen, so no countdown (drain paused) |
| 03 | Vitals · hungry, countdown | `rp_dev_needs thaw`, `rp_dev_needs food 20`, shoot within a few seconds | As 02, chip reads "Hungry · 20:00" or just under (20 points × 60 s); the countdown runs down between two shots a few seconds apart |
| 04 | Vitals · thirsty | `rp_dev_needs freeze`, `rp_dev_needs all 100`, `rp_dev_needs water 10` | Water row warning tone and walking icon; one chip "Thirsty" |
| 05 | Vitals · starving | `rp_dev_needs all 100`, `rp_dev_needs food 0` | Food row danger tone; chip "Starving" with danger border, no countdown; log says move 70%; health drops 1 every 5 s and stops at 10 |
| 06 | Vitals · dehydrated and starving | `rp_dev_needs food 0`, `rp_dev_needs water 0` | Both rows danger; one chip "Starving and dehydrated" (not two) |
| 07 | Vitals · exhausted | `rp_dev_needs all 100`, `rp_dev_needs stamina 0`, `rp_dev_needs thaw` | Stamina row exhausted look; chip "Exhausted · 0:0x" counting down to recovery (about 3 s at defaults: 1 s delay + 25 / 15 per s); chip goes away by itself |
| 08 | Vitals · several at once, order | `rp_dev_needs freeze`, `rp_dev_needs food 0`, `rp_dev_needs water 15`, `rp_dev_needs stamina 0` | Shoot right after the last command: stamina recovers in about 4 s (regen halves while water is low). Chips in order Starving, Exhausted, Thirsty (most serious first); nothing clipped; the card keeps its size |
| 09 | Vitals · a need turned off | `rp_dev_needs reset`, `rp_dev_needs off water` | Water row hidden; other rows unchanged; `rp_dev_needs water 0` gives no chip and no slowdown (log says move 100%). Then `rp_dev_needs on water` brings the row back |
| 10 | Vitals · all needs off | `rp_dev_needs off food`, `rp_dev_needs off water`, `rp_dev_needs off stamina` | No Food, Water or Stamina rows; health/armour/cash lines still laid out cleanly. Then `rp_dev_needs reset` |
| 11 | Inventory · eat restores food | `rp_dev_needs freeze`, `rp_dev_needs food 40`; open M, rail Inventory, select Apple (`goods.apple`), click Use | Reply "Ate Apple"; Food row reads 55 (40 + 15), Water unchanged unless below 95; Apple count drops by 1 |
| 12 | Inventory · drink restores water and stamina | `rp_dev_needs water 30`, `rp_dev_needs stamina 20`; select Coffee (`drn.coffee`), Use | Reply "Drank Coffee"; Water 45, Stamina 60 |
| 13 | Inventory · already full refused | `rp_dev_needs all 100`; select Bread, Use | Reply "Already full"; Bread count unchanged; values unchanged |
| 14 | Vitals · respawn floor | `rp_dev_needs freeze`, `rp_dev_needs food 5`, `rp_dev_needs water 5`, then `kill`; after respawn | Food and Water at 50, stamina full; no chips |
| 15 | Movement · slowed by hunger (D-41) | `rp_dev_needs reset`, `rp_dev_needs freeze`, `rp_dev_needs food 20`, then `rp_dev_needs` | Log: move 85%; readout walk and run are 85% of their base (for example walk 170 of 200), sprint allowed, jump allowed. Then `rp_dev_needs food 100`, `rp_dev_needs`: walk and run back to their base |
| 16 | Movement · slowed by starving (D-41) | `rp_dev_needs food 0`, then `rp_dev_needs` | Log: move 70%; walk and run 70% of base. `rp_dev_needs off food`, `rp_dev_needs`: move 100%, speeds back to base (a need that is off never slows) |
| 17 | Movement · exhausted limits sprint and jump (D-41) | `rp_dev_needs reset`, `rp_dev_needs freeze`, `rp_dev_needs stamina 0`, then `rp_dev_needs` at once | Readout: run equals walk (sprint held at walk speed), sprint blocked, jump blocked. Within about 3 s, `rp_dev_needs` again: sprint allowed, jump allowed, run back to base. With `rp_dev_needs off stamina` first, stamina 0 blocks nothing |
| 18 | Vitals · on, off, on keeps values (P-24) | `rp_dev_needs reset`, `rp_dev_needs freeze`, `rp_dev_needs food 40`, `rp_dev_needs off food`, `rp_dev_needs on food`, then `rp_dev_needs` | Food row back at 40 (not reset to 100), Hungry chip absent (40 is above 25); the whole-module switch is checked offline by ServerTests/Survival ToggleChecks |

Sizes and looks: 02, 05, 08 and 09 at all three sizes, 130%, Gray or Golden Dawn, and high contrast. The others at 1920×1080 default only: they check values, not layout.

## Buttons to click (through their handlers)
- Inventory detail "Use" for Apple, Coffee and Bread (shots 11–13). Each request goes through `GameManager.RequestConsume` and the dev host's reply.

## Not seen here (needs real keys, focus or a second player)
- Sprint drain and jump cost while moving, and feeling the slower walk: need real movement keys (LocalRun rows 60–61). Shots 15–17 check the speeds and blocks the component applies, without keys.
- Reconnect keeps Food and Water within RememberMinutes, and leaving while dead keeps the respawn floor: needs a dedicated host and a reconnect.
- `rp_needs_reload` and the operator values in `darkrp/needs.json`: dedicated host only.
