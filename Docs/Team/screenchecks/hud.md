# HUD shot list
Commit the code is at: HEAD (HUD work up to the rp_dev_hud states)
UI-Matrix rows: Active hotbar · Vitals · Cash and bank (plus the HUD rows below, by name)

## Setup (once)
- console: `rp_dev_session 1`
- console: `rp_dev_needs freeze` (before any vitals shot; `rp_dev_needs reset` at the end)
- console: `rp_dev_atm` (cash and bank on the card)
- console: `rp_dev_hud weapon m4a1`, then `rp_dev_hud weapon mp5` (real pickups; they land on the active hotbar)

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Active hotbar · populated | after the setup weapons (`rp_dev_hud weapon m4a1`, `mp5`) | bottom centre; 10 slots and the dots in one row; cells about 86 units; art fills about 90% of the cell with no outline or halo; amount bottom-right, hidden at 1; at 4:3 it sits beside the vitals card and never overlaps it or the ammo card |
| 02 | Vitals · plain | in play | bottom left; name, job and wallet on one line; health, food, water and stamina bars; card 260 wide |
| 03 | Vitals · cash and bank | after `rp_dev_atm` | both cash and bank amounts on the job line, not clipped |
| 04 | Vitals · on duty | `rp_dev_business owner 1`, `rp_dev_business duty 1` | job line reads "Role · Business" with an accent work icon |
| 05 | Vitals · hungry | `rp_dev_needs food 10` | Food row in warning, with the walking icon after its number; a "Hungry · m:ss" chip under the bars |
| 06 | Vitals · dehydrated | `rp_dev_needs water 0` | Water row in danger with the walking icon; a "Dehydrated" chip; the card grows upward with no clipping at 130% |
| 07 | Vitals · exhausted | `rp_dev_needs stamina 0` | an "Exhausted · m:ss" chip; Stamina row in danger |
| 08 | Notices | `rp_dev_hud notice info`, `warning`, `danger` (or any real refusal) | top right; inside the frame at `rp_dev_viewport 1920 1080` (about 18 px from the right edge); warning and danger tints |
| 09 | Look-at prompt · shelf | `rp_dev_store general`, look at a shelf | product name, then "$N · N left" (or "$N"); key chip on the left |
| 10 | Look-at prompt · counter, clerk, greeter | look at each | name and action; only within use range |
| 11 | Door label | look at a property door | label readable, Theme colours |
| 12 | Crosshair · dot | default | small centred dot |
| 13 | Ride card · driver | sit in a Sandbox car's driver seat | top centre "Driver" pill, lights badge, "Fuel N%" and "Condition N%" badges |
| 14 | Ride card · limping | sitting in the car, `rp_dev_vehicle_gauges 100 0` (out of fuel), then `rp_dev_vehicle_gauges 0 50` (broken down) | "Out of fuel" or "Needs a mechanic" danger line under the pill |
| 15 | Custody card | `rp_dev_gov custody 1` | top centre "In custody · 1:30" counting down, reason under it; `rp_dev_gov custody 0` clears it |
| 16 | Downed card | `rp_dev_medical die` | lower centre "You're down", "Respawning in Ns", Call EMS with fee, Respawn now |
| 17 | Downed card · EMS called | then `rp_dev_medical ems 1`, `answer`, `arrive` | call state, then responder or ETA, Cancel call |
| 18 | Care-offer card | `rp_dev_medical offer heal` | top centre "<From> offers Heal for $N", business and expiry, "Y Accept · J Decline"; no cursor |
| 19 | Objective card | `rp_dev_objective Deliver the parcel to 14 Market Street` (no argument clears) | top left flag, "Objective", the line wraps within 340; hidden when empty |
| 20 | Party card | `rp_dev_party member 1` | left side a quarter down: "Dev Crew", leader star, Test Mate online dot, Test Builder muted; clear of the objective card and the vitals card |
| 21 | Activities chips | `rp_dev_activities job drn.courier`, `rp_dev_activities now` | under the objective card: event title, time left and progress bar; "Prize draw open · $N · m:ss" |
| 22 | AFK warning | `rp_dev_activities idle 600` | upper centre "You seem to be away · m:ss" plus outcome line; also visible with the M menu open |
| 23 | Emergency banner | `rp_dev_gov emergency 1` only | exactly one top-centre banner "Lockdown · m:ss" with the reason, danger stripe, and no alert banner or notice repeating it; with `rp_dev_gov custody 1` too, the custody card sits under it, no overlap |
| 24 | Left column stacked | objective set, `rp_dev_comms seed`, `rp_dev_party member 1`, an event running | objective, chips, mail mark and party card stack top left in flow, never overlap, stop above the vitals card at 4:3 and 130% |
| 25 | Mail mark | `rp_dev_comms seed` then `rp_dev_comms letters` | "N unread · N letters waiting" chip in the left column; gone when both are 0 |
| 26 | Board look-at preview | `rp_dev_comms board`, look at the board | prompt title is the board label, "N notices", then up to 3 "· title" lines |
| 27 | Channel toast | `rp_dev_comms channel` | notice "[Party] Name: text" in the notice stack, cut at 90 chars |
| 28 | Wanted card | `rp_dev_gov wanted 1` (`wanted 0` clears) | top centre "You are wanted · 29:5x" counting down, "Running a red light · Issued by Officer Dev"; with `rp_dev_gov emergency 1` it sits under the banner and above the custody card, no overlap |
| 29 | NPC greeting | step in front of a business NPC, look at it within 6 s | quoted italic greeting under the NPC's name in the look-at prompt; gone after 6 s; no engine subtitle |
| 30 | Kill feed | `kill` in the console | one row top right under the notices: your name with the suicide cause, gone after 7 s; exactly one row per death (Sandbox's own feed never shows) |
| 31 | Talking card | `rp_dev_hud_voice on` (`off` restores live voice) | left column after the party card: green-edged card, mic + "You're talking", then speaker icon + "Sam Carter", "Riley Moss"; real voice with a mic and a second player is not seen (Coordinator run) |
| 32 | No inherited owner label | hold C and hover an owned prop; then with a select tool (outside C) hover it | in C only the object card's Owner row, no "Owned by X" label beside it; with a select tool, DarkRP Next's owner label (our card style) |
| 33 | Job notices | `rp_dev_job_notice demoted`, `left`, `agenda` | notice stack: red "You were demoted to Citizen: <reason>" (gavel), red "You are now a Citizen: You no longer work as <job>." (work_off), accent "New agenda: <job>: <text>" (assignment); long text wraps inside the 340 card |
| 34 | Job alert banner | `rp_dev_job_notice alert`, then `city`; with `rp_dev_gov emergency 1` too | top centre under the emergency banner: warning-edged banner with title and text for 12 s; a newer alert replaces it; no overlap with the wanted and custody cards |
| 35 | Door refusals | `rp_dev_door_refusal job`, `locked`, `lockdown`, `sealed` | a 3 s warning notice each: "Police only." (badge), "This door is locked." (lock), "Lockdown: police and the Mayor only." (campaign), sealed (lock) |
| 36 | Addon HUD elements | `rp_dev_hud_addon on` (`off` removes); with `rp_dev_gov emergency 1` and an objective | "Addon sample · top column" at the end of the top column under the game's banners and cards; "Addon sample · left column" at the end of the left column after the party card; neither reaches the vitals card or the hotbar; both hide with the HUD |
| 37 | Processing notices (screen closed) | `rp_dev_hud_process open WrongStation`, `open Busy`, `open Disabled`, `refunded`, `finished` | 3 s notices in UI Inventory's words: "Stand closer to the station to use it.", "You're already making something. Wait a moment.", "Processing is off on this server.", "Stopped: you left the station. Your items are back.", "Made 2 × <item>."; with the processing screen open, none of these appear |
| 38 | Damage direction | `rp_dev_hud hit left`, then `right`, `back`, `front` (each 15 damage) | one damage cue on the matching side of the screen, fading soon after; the health bar drops 15 each time; never two cues for one hit |
| 39 | Vitals · armour | `rp_dev_hud armour 60`, then `rp_dev_hud armour 0` | an "Armour 60" row with the shield icon under Health; at 0 the row is gone and the card shrinks, nothing else moves |
| 40 | Pickup and ammo | `rp_dev_hud weapon revolver`, then select it on the hotbar | one pickup row naming the revolver, gone after a few seconds; the ammo readout with the weapon name and clip and reserve counts; it turns to the low-ammo style below 30% |
| 41 | Kill feed · others | `rp_dev_hud kill player`, `npc`, `world` | three rows top right under the notices: you killing Test Mate (M4A1, headshot), Store Guard (an NPC) killing you, and Test Mate dying to a fall; each shows once and is gone after 7 s |
| 42 | Door label · owned / for sale | `rp_dev_property_own` (lists groups), `rp_dev_property_own <group> 1`, look at that group's door; then `<group> 0` | owned: your name as owner and the lock state; for sale: the price and "For sale"; Theme colours, readable at 130% |

## Buttons to click (through their handlers)
- Downed card: Call EMS, Cancel call, Respawn now.

## Not seen here (needs real keys, focus or a second player)
- Hotbar manage mode (held manage key, arrows) at 4:3.
- Care-offer answer by Y / J keys.
- Whether a mouse click actually reaches the downed card's buttons (needs focus).
- Party mark on another player's nameplate (Scoreboard f25c80f; needs a second player).
