# Banking shot list
Commit the code is at: HEAD
UI-Matrix rows: `ATM (opened with Use at a city ATM)` (server half: refusals, closing), `Cash and bank on the HUD; cash drop pickup` (world half: the drop, pickup)

The ATM screen's own states are UI Commerce's list (A01–A09 in `ui-commerce.md`), the HUD cash and bank card is HUD's (`hud.md` 03), and the teller desk is Places & NPCs' (`places.md` 04, 10). This list covers only what Banking owns in the world: the ATM object, the cash drop and the host's refusals. Shoot these after UI Commerce's ATM shots in the same session so the dev wallet is already set up.

## Setup (once)
- console: `rp_dev_session 1`
- console: `rp_dev_atm` (places "Dev ATM" 64 units in front of you, facing you; dev cash $350, bank = wallet)
- console: `rp_dev_cashdrop 50` (drops $50 of the dev cash 48 units in front of you, as a death would)
- For B07–B09 the scene must be the downtown map (thieves.rpdowntown3t):
  - console `rp_dev_atm_sites` places the five surveyed street ATMs exactly as the server does (Status D-16, B-39);
  - console `rp_dev_atm_goto <1-5>` stands you 80 units in front of one of them, facing it: 1 Parker Hardware, 2 Ammonation, 3 Corner Shop, 4 Jobs Office, 5 Spawn Corner.

## Shots
World shots need only one size; take them at `rp_dev_viewport 1920 1080`, default theme and scale. B05 and B06 are screen states and take the full set (three sizes, 130%, one non-default theme, high contrast).

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| B01 | ATM in the world | after `rp_dev_atm`, look at it | The ATM model (`models/drn/atm/atm.vmdl`) stands on the floor, upright, its screen facing you. No floating marker, label, halo or outline around it. |
| B02 | ATM look-at prompt | look at the ATM from about 50 units | Sandbox's use tooltip: "Dev ATM", the ATM icon and one hint line. Gone when you look away or step back past 96 units. |
| B03 | Cash drop in the world | after `rp_dev_cashdrop 50`, look at it | Four banded note stacks lying flat on the floor in front of you (`models/drn/cash/cash_bundle.vmdl`), not a green box (the box is the fallback when the model fails to load, which is a fail). It is translucent/ghosted only while overlapping you, then solid. No floating text. |
| B04 | Cash drop look-at prompt | look at the drop up close | Tooltip "$50" with the payments icon and "Pick up cash". |
| B05 | Cash drop picked up | run_csharp: `using DarkRPNext; var d = Game.ActiveScene.GetAllComponents<DrnCashDrop>().First(); GameManager.RequestCashPickup( d.DropId );` | The drop is gone; notice "You picked up $50."; HUD cash back up by $50; a "Cash picked up" row on top of the ATM's Recent activity when it is opened next. |
| B06 | ATM refused · out of reach | stand 3 m or more from the ATM; run_csharp: `using DarkRPNext; GameManager.RequestAtmOpen( Game.ActiveScene.GetAllComponents<DrnAtm>().First().AtmId );` | Nothing opens; a short English reason (too far from the ATM) shows as a notice. No other text. |
| B07 | Street ATM at each surveyed site (D-16) | after `rp_dev_atm_sites`, run `rp_dev_atm_goto 1` … `rp_dev_atm_goto 5`, one shot each | Each ATM stands on the floor against its wall, screen facing you (outward). It is not sunk into the wall or floating off it, no door swings into it, and the pavement in front is clear. Site 4 (Jobs Office) is marked "check" in the survey: record how far it sits from the wall. |
| B08 | Street ATM look-at prompt | at any site, look at the ATM | Sandbox's use tooltip with that site's name (for example "Corner Shop"), the ATM icon and one hint line. |
| B09 | Street ATM opens | at site 1, run_csharp: `using DarkRPNext; var a = Game.ActiveScene.GetAllComponents<DrnAtm>().First( x => x.Label == "Parker Hardware" ); GameManager.RequestAtmOpen( a.AtmId );` | The DarkRP Next ATM screen opens with cash and bank (UI Commerce's A01 state). |
| B10 | Donation to the city (P-23) | console `rp_donate city 20` | Notice "You donated $20 to the city."; HUD cash down by $20 (cash first); a business-payment row on top of the ATM's Recent activity when it is opened next. |
| B11 | Donation refused · not enough cash | console `rp_donate city 4000 cash` | Nothing moves; the notice gives the not-enough-cash reason in English. |

## Buttons to click (through their handlers)
- Pickup through `RequestCashPickup` (B05). The ATM screen's buttons are on UI Commerce's list.

## Not seen here (needs real keys, focus or a second player)
- Use key on the ATM and on the drop (B05 and the ATM probe send the same request the Use press sends).
- Give cash to a nearby player (`rp_givecash`), and the death drop of a real player's cash: both need a second player (Status D-19, D-20).
- ATM refused through a wall (line of sight, bfccd97): the dev ATM has nothing between it and you; needs a placed city ATM behind a wall.
- ATM closing on death or when walking away with it open: needs movement keys.
- Pending bank writes surviving a restart (Status R-14): needs a forced storage error on a real host, and the editor dev session runs stand-ins, not the host ledger. Covered offline (probe 10/10, notes banking-pending-probe) and by QA's pin.
- Donating to a player (`rp_donate player`) gives carried cash to the nearest player: needs a second player (D-19).
- Unclaimed drop despawn after its timer and the "removed unclaimed" log line: needs a wait longer than a batch turn; covered offline.
