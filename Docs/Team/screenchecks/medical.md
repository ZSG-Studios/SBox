# Medical shot list
Commit the code is at: HEAD (Medical 619f62b, a5b39a8, a0d174a, aa22426 ambulance, d3b34e53 downtown sites; `rp_dev_medical clinic` from the commit that adds shot 18)
UI-Matrix rows: none yet. QA adds `Medical treatment screen (NPC doctor)`, `Downed card (death screen, EMS)` and `Care offer card` (PauseReports ruling). Until then, report these shots under U4-27.

Screens:
- **Treatment screen:** `DrnTreatmentScreen` inside `DrnTreatmentOverlay` (Modules/Medical/Client, Theme's sheet). Medical owns it.
- **Downed card and care-offer card:** `DrnDownedCard` and `DrnCareOffer` (Client/Interface/HUD). HUD owns them; Medical's dev session drives them. Send findings on these two to HUD v2.
- **Elsewhere:** the paramedic's Care tab (UI Commerce, Business page), the Emergency calls card (UI City, City · Places) and Call EMS on Home (UI Home) are in those roles' lists. The setup below also fills them.

Everything is the editor dev session (`GameManager.Medical.Dev.cs`): short timings (hold 20 s, accept 20 s, NPC crew 15 s). Money moves only between the dev wallet and the dev hospital's balance, and nothing is saved.

## Setup (once)
- Spawn in play mode, then console: `rp_dev_session 1`.
- Every toggle starts at 0 and role `none`. Reset after each group: `rp_dev_medical staffed 0`, `ems 0`, `broke 0`, `duty 0`, `role none`.
- NPC doctor: `rp_dev_medical doctor` puts a doctor post 96 units in front of the player, facing them. The NPC appears within about a second while `staffed 0`. **Don't move the player afterwards:** the screen closes beyond about 200 units.
- Opening the treatment screen without the Use key: `rp_dev_medical use`, which sends the same request Use sends to the nearest NPC doctor.
- Hurting the player: `rp_dev_medical hurt 60`, or any amount.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Treatment · hurt (populated) | `doctor`, `hurt 60`, `use` | A centred sheet on the scrim. Header: the dev hospital's name, subtitle "Cash $… · Bank $…" (or "Wallet $…"), refresh and Close. A "Health" row reads "40 / 100" with a warning-coloured bar. Two list rows: Heal ("+50 health", heal icon, "Pay $50") and Treatment ("Full health · +60", "Pay $100"). Even gaps, no old text, no outline or halo. |
| 02 | Treatment · full health | from 01 close; then `use` without hurting (health 100) | Both rows read "You're already at full health" and both Pay buttons are disabled. The rows keep the same size as in 01. |
| 03 | Treatment · paid | from 01, click Pay on Heal | The button shows "Waiting…" briefly. Then the line under the rows reads "Heal done for $50." in success colour, health shows "90 / 100" (bar green), and the screen refreshes itself. Heal now reads "+10 health". |
| 04 | Treatment · refused (can't pay) | `broke 1`, `hurt 60`, `use`, click Pay on Treatment | The line under the rows reads "You need $100 in cash or in the bank." in warning colour; health unchanged; buttons enabled again. Then `broke 0`. |
| 05 | Treatment · no answer | not forced | Shown only when the host doesn't answer in 6 s ("No answer from the doctor…"). Mark "not forced". |
| 06 | Treatment · empty | not forced | "No treatment offered" with Retry, only when the hospital lists neither heal nor treat. Mark "not forced". |
| 07 | NPC doctor leaves when staffed | from 01 close, `staffed 1`, wait 1 s | The NPC doctor is gone from the post: no NPC, no marker, nothing floating. `use` logs "No NPC doctor here…". Then `staffed 0`: the doctor returns within about a second (the dev session has no grace period). World shot, one size only. |
| 08 | Downed card · not called | `die` (with `ems 0`; the NPC crew is on) | Lower centre: "You're down", "Respawning in Ns" counting down, primary "Call EMS · $150", ghost "Respawn now". The cursor shows. No old death text stacked on it. |
| 09 | Downed card · called, NPC crew | from 08 click Call EMS | "Ambulance crew on the way", "Arriving in Ns" counting down from about 15, Cancel call and Respawn now. After the ETA the player respawns at the body with 50 health and the card is gone. Shoot before and after. |
| 10 | Downed card · called, paramedic | `ems 1`, `die`, click Call EMS, then `rp_dev_medical answer` | Before answer: "Waiting for a paramedic", no ETA. After answer: "Paramedic on the way", "Test Paramedic is coming" plus Cancel call and Respawn now. Then `rp_dev_medical arrive`: revived at the body, card gone. Then `ems 0`. |
| 11 | Downed card · cancel and respawn | `die`, Call EMS, click Cancel call, then click Respawn now | After Cancel: back to 08's layout ("Call EMS · $150" again, no ETA). After Respawn now: normal spawn, card gone. |
| 12 | Care offer · heal | `hurt 60`, `rp_dev_medical offer heal` | Top centre (about 15% down): "Test Doctor offers Heal for $50", the business and "Expires in Ns", then the hint "<key> Accept · <key> Decline" with the player's current keys. No buttons, and the cursor is **not** shown. The card hides when it expires (30 s). |
| 13 | Care offer · accepted | from 12, console `rp_medical_accept` (the Y key is "not seen") | The card goes away, health +50, and a notice or result line says it was done. |
| 14 | Care offer · declined | `offer treat`, console `rp_medical_decline` | The card goes away; health unchanged. |
| 15 | NPC doctor look-at prompt | `doctor`, aim at the NPC (run_csharp: turn the player's eye angles toward it) | The Use prompt reads "Doctor · <hospital>" with "Heal or treat for a fee". No floating world markers. If aiming needs input, mark "needs focus". |
| 16 | Station ambulance (world) | `rp_dev_medical ambulance`, look ahead | The ambulance stands side-on about 300 units ahead, wheels on the ground, lights off, no outline or marker. It is the drivable `drn.ambulance` (if it appears as a static model, the prefab failed to load: report it). Driving it needs real keys: not seen. One size only. |
| 17 | Status chip · EMS calls | `role paramedic`, `duty 1`, `patient`; then accept the call (UI Commerce's Care tab, or console `rp_ems_accept`) | HUD status chips (HUD draws them): first "EMS call waiting" (warning, emergency icon) with "Accept one on the Business page, Care tab."; after accepting, "EMS call · Test Patient" with "Go to the patient and revive them. Directions are in City · Places.". After `rp_ems_revive` at the body, no Medical chip. Then `duty 0`, `role none`. |
| 18 | NPC doctor at the downtown clinic (world) | Only in a scene on `thieves.rpdowntown3t` (otherwise mark "not seen: needs the downtown map"): `staffed 0`, `rp_dev_medical clinic` (it puts you 150 units in front of the built-in post, facing it), then `use` | The doctor stands in the clinic's tiled corridor, on the floor, facing the entrance (towards the player), inside the building and not in a wall. No floating marker. `use` opens the treatment screen as in 01. World shot plus the screen, 1920×1080 only. |

Sizes: 01, 08 and 12 at all three viewports, 130%, Gray or Golden Dawn and high contrast. The others at 1920×1080 default look only, unless something looks off.

## Buttons to click (through their handlers)
- Treatment screen: Pay (Heal), Pay (Treatment), refresh, Close, and Retry only if 06 is ever forced.
- Downed card: Call EMS, Cancel call, Respawn now.
- Care offer card: none (answered with keys or `rp_medical_accept` / `rp_medical_decline`).

## Not seen here (needs real keys, focus or a second player)
- Use on the NPC doctor with the real Use key (`rp_dev_medical use` stands in), Escape closing the treatment screen, and the screen closing when the player walks away.
- The Medical accept and decline keys (Y and J by default) on the offer card: the console commands stand in.
- Real two-player flows: a doctor or nurse offering heal or treat to a living player, a paramedic answering a real player's call, a witness calling EMS for another player, and fees reaching Business's ledger on a dedicated server.
- EMS duty with a vehicle or at a station (the dev `duty 1` toggle bypasses Business's duty check).
- The real host placing the built-in downtown doctor and EMS station (d3b34e53) on a dedicated server: LocalRun. The downtown ambulance bay waits on Downtown's R9 survey.
- Station ambulances refusing the physgun and refusing a non-EMS driver (34d23be): both need real input or a second player.
