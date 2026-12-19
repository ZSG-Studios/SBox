# Services shot list
Commit the code is at: HEAD (Services 56712ec and later; `rp_dev_services desk` from 59b0130; shipments and Hand over from the commit after 59b0130)
UI-Matrix rows: `Services page (taxi, garage, courier; on duty: calls and jobs)`, `Service NPC screens (mechanic, dispatcher, recipient)`

The Services page is `DrnServicesPage` (Modules/Services/Client), the M menu's rail id `services`. The NPC screens are
`DrnServiceDeskScreen` inside `DrnServiceDeskOverlay` (Theme's sheet). Everything here is the editor dev session: no money
moves, nothing is saved. Each `rp_dev_services` toggle resets the fake state and pushes it to the page.

## Setup (once)
- Spawn in play mode, then console: `rp_dev_session 1`.
- Open the menu on the page with run_csharp: `DarkRPNext.Client.CityHelp.ShowPage( "services" );` (if it returns false:
  `DarkRPNext.Client.CityHelp.TryOpenPage( "services" );`, then wait two frames).
- NPC screens: console `rp_dev_services npcs 1` puts a mechanic (left), a dispatcher (centre) and a recipient (right) 150
  units in front of the player. **Don't move the player afterwards**: the screen closes when you're more than about 260 units away.
  Then `rp_dev_services desk mechanic` or `rp_dev_services desk dispatcher` opens that NPC's screen, as Use would.
- Afterwards: close the menu or screen (`CityHelp.Toggle()`, Escape or the Close button), then `rp_dev_services npcs 0`,
  and set every toggle you used back to 0.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Services · loading | right after `ShowPage( "services" )` in a fresh session (the first frames) | One centred "Loading…" state inside DrnPage, header "Services". If it's already loaded, mark it "too quick to catch"; no fake loading is forced. |
| 02 | Services · default (nobody on duty) | all toggles 0 | Header "Services", no subtitle; ghost button "Work for a company" and refresh. Two-column grid: Taxi (Call a taxi · "No driver on duty right now", Call), Garage (Repair and Refuel rows with Ask), Courier (Take a delivery · "Join a courier company and go on duty first", Take disabled), Places (Downtown Garage Open, City Cabs Closed, City Couriers Open, each with "N m <direction>"). Cards line up, gaps even, no old text. |
| 03 | Services · empty map | `rp_dev_services empty 1` | Places card subtitle "No service places on this map yet", no rows; Taxi row "No taxi company on this map"; Garage rows "No garage on this map". Nothing collapses oddly. Then `empty 0`. |
| 04 | Services · taxi driver on duty | `rp_dev_services driver 1` | Subtitle "On duty: taxi driver". Taxi card: Call row, then two open calls (Test Rider, Second Rider) with distance, base fare $50 and "waiting …", each with Accept. City Cabs badge "Staffed". |
| 05 | Services · driver with a fare | from 04, click Accept on Test Rider | Card subtitle shows "Accepted. Drive to the pickup." for 8 s, then the default subtitle. Row "Your fare: Test Rider" with Start fare and Drop; the open-calls list is hidden. Click Start fare → "Meter running.", row shows "Meter $…" and End fare. Click End fare → "Fare ended. $…". The rows keep their size. |
| 06 | Services · mechanic on duty | `rp_dev_services mechanic 1` | Subtitle "On duty: mechanic". Garage card: open job "Repair for Test Driver · Buggy · $140 · waiting …" with Accept. Click Accept → "Your job" row with Do the work and Drop; Do the work → "Work done. $…". |
| 07 | Services · courier on duty | `rp_dev_services courier 1` | Subtitle "On duty: courier". Courier card subtitle "Take a parcel at the depot, then hand it over at the door"; Take enabled. Click Take → "Parcel taken…" and a row "Parcel for …" with address, distance and direction, pay, "hand over in …"/"expires in …", Hand back. |
| 08 | Services · busy customer | `rp_dev_services busy 1` | Taxi: "<driver> is on the way" with Cancel; Garage: "Refuel: waiting for a mechanic · Buggy · $24" with Cancel; Courier: parcel for Mrs. Alvarez, 14 Harbor Street, $92. Three cards each show one row, same heights as in 02. |
| 09 | Services · everything on | `driver 1`, `mechanic 1`, `courier 1`, `busy 1` | Subtitle "On duty: mechanic, taxi driver, courier" (order may differ); the grid scrolls; the last card (Places) is fully drawn above the page end space when scrolled to the bottom with wheel events (else mark "needs wheel"). |
| 11 | Services · error | `rp_dev_session 0` *before* opening the page, then `ShowPage( "services" )` and wait 6 s | "Services didn't load" / "The server didn't answer." with Retry. Then `rp_dev_session 1` and click Retry → 02. If the editor host still answers, mark it "not forced". |
| 12 | NPC look-at prompts | `npcs 1`, aim at each NPC (run_csharp: set the player's eye angles toward it) | DrnUsePrompt shows "Sal · Repair or refuel", "Dispatch · Courier runs", "Mrs. Alvarez · Hand over parcel". No floating world markers anywhere. If aiming needs input, mark it "needs focus". |
| 13 | Mechanic screen · NPC staffing | `npcs 1`, `desk mechanic` | Sheet titled "Sal", subtitle "Buggy"; Condition 62% (green bar) and Fuel 18% (warning bar); Repair "Fixes all damage · done at once" with "Pay $60"; Refuel "Fills the tank · done at once" with "Pay $26"; Close and refresh in the header. Centred sheet on the scrim. |
| 14 | Mechanic screen · staff on duty | `mechanic 1`, then `desk mechanic` | Same layout; rows read "a mechanic does it, you pay when done"; buttons "Ask · $76" / "Ask · $33". |
| 15 | Mechanic screen · after asking | from 14 click Ask on Refuel | Status line "Asked. A mechanic will take it; you pay $… when done." under the rows; after about 0.6 s the screen refreshes and the job row "Refuel: waiting for a mechanic" with Cancel replaces the two rows. |
| 16 | Dispatcher screen · off duty | `courier 0`, `desk dispatcher` | Title "Dispatch", subtitle "Couriers on duty take parcels here"; row "Take a delivery · Join the courier company in Jobs and go on duty first", Take disabled. |
| 17 | Dispatcher screen · on duty | `courier 1`, `desk dispatcher`, click Take | Before: "Pays $20–$400 by distance". After: "Parcel taken. It pays $…. The address is in Services." and the parcel row with Hand back. Click Hand back → "Parcel handed back." |
| 18 | Dispatcher screen · store shipment | `courier 0`, `shipment 1`, `desk dispatcher`, click Collect | Second row "Collect a shipment for your store · Carry it to your store yourself, unpaid" with Collect. After: "Shipment collected…" and a row "Parcel for Corner Store · Shipment: 12 × water …" with Hand over and Hand back. Wait 5 s, click Hand over → "Handed over." |
| 19 | Services · parcel Hand over | `courier 1`, Take on the page, wait 5 s, click Hand over | Courier card subtitle "Delivered. $76"; the row goes back to "Take a delivery". |
| 20 | Activities count from a delivery (R-67) | `rp_dev_activities job drn.courier`, `rp_dev_services courier 1`, Take on the Services page, wait 5 s, click Hand over; then open Home | Console: "[drn.services] dev: Activities delivery counted". Home's Activities card: challenge "Make 5 deliveries" shows 1 / 5 (was 0 / 5). Fares (driver End fare, from shot 05) and repairs (Do the work on a repair, shot 06) log "Activities fare/repair counted"; no default challenge shows them. |

Sizes: shots 02, 08, 13 and 16 at all three viewports, 130%, Golden Dawn and high contrast. The others at 1920×1080 default
look only, unless something looks off.

## Buttons to click (through their handlers)
- Page: Work for a company (→ shell moves to Jobs), refresh, Call, Cancel, Accept (call), Start fare, End fare, Drop (taxi),
  Ask (repair, refuel), Cancel (garage), Accept (job), Do the work, Drop (garage), Take, Hand back, Retry (11).
- NPC screens: Pay/Ask (Repair, Refuel), Cancel (job), Take, Hand back, refresh, Close.

## Not seen here (needs real keys, focus or a second player)
- Use on an NPC with the real Use key (the `desk` toggle stands in for it), and handing a parcel to the recipient with Use
  (the dev session answers `RequestServiceUse( "dev.recipient" )` only through Use).
- Escape closing the NPC screen; the screen closing when the player walks away.
- The real host flow: a second player as customer or driver, money moving through Business, NPC mechanic charging, wear and
  fuel on a driven vehicle (LocalRun rows 81–83).
