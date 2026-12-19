# UI City shot list
Commit the code is at: HEAD (UI City 3e1d370 and later; `rp_dev_city_election` arrives with this list's latest commit)
UI-Matrix rows: `City · Places`, `City · Map`, `City · Budget`, `City · Government and Permits`, `Property` (shots 50–60). Also re-shoot `City · Overview` and `City · Notices`: tabs were added and their confirmations moved to DrnConfirmRow (3e1d370).

The page is `Client/Interface/Pages/City/DrnCityPage` (rail "city"). It has seven tabs: Overview, Government, Places, Map, Budget, Permits, Notices. Every action is host-checked. The editor dev session answers through Business's, Government's and Medical's own dev code; nothing is stored.

## Setup (once)
- console: `rp_dev_session 1`
- Open a tab: `rp_dev_city <overview|government|places|map|budget|permits|notices>`. This opens the M menu on City (DrnMenu.ShowPage) and switches tabs while it is open. Clicking a tab works too.
- Force loading and error: `rp_dev_city_hold 1`, then Retry (or open the tab fresh). The page drops its replies, so you see the spinner, then the error with Retry after 6 s. `rp_dev_city_hold 0`, then Retry, gives populated.
- Afterwards: `rp_dev_city_hold 0`, `rp_dev_city_election off`, `rp_dev_page_state clear`, `rp_dev_business mayor 0`, `rp_dev_business funded 1`, `rp_dev_gov mayor 0`, `rp_dev_gov police 0`, `rp_dev_gov emergency 0`, `rp_dev_gov custody 0`, `rp_dev_medical duty 0`.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Places · populated | `rp_dev_city places` | Toolbar: tabs, group chips (All, Stores, Medical, Services, Government with counts), search. One card of rows, nearest first. Each row: group icon, name, "Type · Owner", a staffing badge (N on duty / NPC on duty / Changing shift / Closed / Self-service for ATMs), "N m · Ahead/Left/…" with an arrow icon. Rows without a position read "No location yet" and come last. |
| 02 | Places · direction follows the view | turn the pawn 90° (run_csharp: set the local Player's EyeAngles yaw +90), wait 1 s | Distances stay the same and directions rotate one quarter (Ahead → Left or Right). Nothing in the list moves except the text. |
| 03 | Places · chip filter | click "Medical" | Only medical rows; the chip shows accent selection; no row or chip changes size. |
| 04 | Places · search no match | type "zzz" | One empty state "No places match / Try another name or type." inside the card. |
| 05 | Places · loading | `rp_dev_city_hold 1`, click Retry or reopen the tab | Centred spinner "Loading places…"; header and toolbar stay. |
| 06 | Places · error + Retry | keep hold ~6 s | "Places couldn't load / The server didn't answer." with Retry. Then `rp_dev_city_hold 0`, click Retry → 01. |
| 07 | Places · EMS calls (paramedic) | `rp_dev_medical role paramedic`, `rp_dev_medical duty 1`, `rp_dev_medical patient` | An "Emergency calls" card above the list: patient name, state and fee, a badge (Waiting / Yours / NPC crew / Taken), distance and direction. No world marker anywhere. Then `rp_dev_medical duty 0`: the card goes. |
| 08 | Places · scrolled to the bottom | scroll the body to the end | The last row is fully visible; nothing below the card. |
| 09 | Map · populated | `rp_dev_city map` | Same toolbar chips and search as Places. A large map box: round pins for every place with a position, an accent arrow for you pointing the way you face, green pins for party members (`rp_dev_party member 1`: Test Mate), red pins for EMS calls (setup of 07). Legend below; the detail slot under it reads "Pick a pin". Click a place pin: its border turns accent (same size) and the slot shows name, "Type · Owner · staffing · N m · direction". Click it again to clear. Turn the pawn 90°: only the arrow turns. |
| 10 | Budget · read-only (not Mayor) | `rp_dev_business mayor 0`, `rp_dev_city budget` | Stats: Treasury, Sales tax %, Mayor ("No Mayor" / "Default budget"). Cards: Funding (lines with $ per pay, Total per pay), Public pay (role · department, Head line, $ wage), Changes (newest first, "… changed the budget" / "Default budget restored", what changed · when). No Edit button, no Appoint or Dismiss. |
| 11 | Budget · Mayor view | `rp_dev_business mayor 1`, reopen the tab | Header gains "Edit budget" (primary). Head rows in Public pay gain Appoint (and Dismiss where an appointed head exists, e.g. EMS). |
| 12 | Budget · editor | click Edit budget | Sales tax card (one row, range hint "0 to 20 %"); Funding card with one $ field per group (All medical, All service, All government) and per non-store business; a "Salaries" heading with one $ field per wage line ("Wage per pay"), kept out of Funding and Total per pay; Cancel and Save budget right-aligned. |
| 13 | Budget · field out of range | type 99 in Sales tax | Field turns red with "Between 0 and 20 %"; Save budget disabled. Fix back to a valid value. |
| 14 | Budget · saved | set a funding line to 400, Save budget | Editor closes; "Budget saved. It applies from the next pay." under Funding; the line shows $400; Changes gains a new top row. |
| 15 | Budget · Dismiss confirm | Mayor, click Dismiss on EMS's head row | The row becomes the inline confirm "Dismiss … as head of …?" with Cancel and red Dismiss head; the list does not jump. Cancel restores the row. |
| 16 | Budget · Appoint picker (empty) | Mayor, click Appoint on a head row | An "Appoint a head" card below Public pay: "Nobody else is in the city" (dev has one player); Cancel and a disabled Appoint. |
| 17 | Budget · unfunded | `rp_dev_business funded 0`, reopen | Treasury shows the empty value; funding lines without the Hospital. |
| 18 | Budget · loading / error | `rp_dev_city_hold 1`, Retry | Spinner "Loading the budget…", then "The budget couldn't load" + Retry. `rp_dev_city_hold 0`, Retry → 10. |
| 19 | Budget · bottom | scroll to the end | The Changes card ends the page; nothing below it. |
| 20 | Government · citizen | `rp_dev_gov mayor 0`, `rp_dev_city government` | "City Hall" card: Mayor row (name, "Term ends in …" counting down), "No emergency" row. "Announcements" card: rows with author · time ago. No Mayor's office card. |
| 21 | Government · emergency | `rp_dev_gov emergency 1` | The emergency row reads "Lockdown", "Armed robbery downtown · Ends in …", with a warning "In effect" badge. |
| 22 | Government · custody | `rp_dev_gov custody 1` | A "You're in custody" card on top: "Speeding · N s left", counting down. |
| 23 | Government · Mayor | `rp_dev_gov mayor 1`, reopen the tab | "Mayor's office": Announcement field + Announce (disabled while empty); Emergency chips (Lockdown, Curfew, Disaster), Reason, Length (minutes) + red Declare. "Laws and polls" card: two laws with Enact, one poll with Open. |
| 24 | Government · announce | type a line, Announce | "Waiting…" then a muted result line; the announcement tops the Announcements card. |
| 25 | Government · declare | Reason "Test", Length 5, Declare | City Hall row turns into the emergency with End; the declare form is gone. |
| 26 | Government · End confirm | click End | Inline confirm "End the lockdown now?" with Cancel and End now; End now → "No emergency". |
| 27 | Government · Enact confirm | click Enact on a law | Inline confirm "Enact “…”?" (primary button, not red); confirm → the law leaves the list; Overview's Laws gains it. |
| 28 | Government · loading / error | `rp_dev_city_hold 1`, Retry | "Loading city government…", then the error + Retry. Release with `rp_dev_city_hold 0`. |
| 29 | Government · demotion vote | `rp_dev_gov demote 1`, `rp_dev_city government` | A "Demotion vote" card at the top: "Demote <name> from Taxi driver?", "Started by … · N s left" counting down, a Voting badge, the reason, "Yes N · No N · N votes needed", and No and Yes buttons. Click Yes: the tally goes up, the buttons go and "You voted yes." shows. When the vote ends (60 s) the card shows "No vote running"; `rp_dev_gov demote 0` shows that too. (Government screenchecks rows 07 and 08.) |
| 30 | Permits · citizen | `rp_dev_gov mayor 0`, `rp_dev_gov police 0`, `rp_dev_city permits` | One "Permits" card: each permit with issuer · fee · held/expiry or length; Held badge for the held one; Apply on the others. No "Issue or revoke" card. |
| 31 | Permits · apply | click Apply | "Waiting…", then the result line; the permit shows Held. |
| 32 | Permits · issuer | `rp_dev_gov police 1`, reopen | "Issue or revoke" card: permit chips, "Nobody else is in the city", Revoke and Issue disabled. |
| 33 | Permits · opened from a desk | run_csharp: `DarkRPNext.Client.DrnCityPage.OpenPermits()` with the menu closed | The M menu opens on City · Permits. |
| 34 | Overview · no election | `rp_dev_city_election none`, `rp_dev_city overview` | Stats: "No election" / Election and the laws count. "Elections and polls" card: Representative "Vacant", "No open poll", Election "None scheduled", Last poll result with Show. No Stand or Vote button. Laws card below. |
| 35 | Overview · nominations | `rp_dev_city_election nominations` | Stat "Nominations" with "5m left" counting down; Election row "Nominations close in …" with a Stand button. Click Stand: a muted result line under the card (the dev host has no real election, so it may say it was refused). |
| 36 | Overview · voting with an open poll | `rp_dev_city_election voting 1` | Stat "Voting"; poll row "Should the city build a new park downtown?" · "Closes in 10m" with a primary Vote button; Election row "Voting closes in …". Click Vote: the menu closes and Addons' ballot opens (its own content is Addons' shot). |
| 37 | Overview · in office | `rp_dev_city_election term` | Stat "In office"; Representative row "Dev Mayor"; Election row "Next election in …". |
| 38 | Overview · loading / error | `rp_dev_city_hold 1`, `rp_dev_city overview`, Retry | Spinner, then the page error with Retry after 6 s. `rp_dev_city_hold 0`, Retry → 34. |
| 39 | Notices · populated | `rp_dev_city notices` | Board and event cards on the left (drn-split), the detail slot on the right (fixed width, "Pick a notice" until one is clicked). Clicking a notice fills the slot; the clicked row gets the accent border, same size. |
| 40 | Overview · Mayor's Repeal | `rp_dev_gov mayor 1`, `rp_dev_city overview` | Law rows gain Repeal; click one → inline confirm "Repeal “…”?" with red Repeal law; Cancel restores. |
| 41 | Notices · volunteer confirm | `rp_dev_city notices`, City event card, click Volunteer | The Volunteer draw row becomes the inline confirm "Volunteer? There's no prize or payment." with Cancel and Volunteer (primary). |
| 42 | Tabs at 4:3 | any tab at 1024×768 | The seven tabs fit (or wrap cleanly) with the toolbar's search; nothing clipped. |

Every shot at `rp_dev_viewport 1920 1080`, `1024 768` and `2560 1080`, 130%, Gray or Golden Dawn and high contrast. 02, 04, 13, 15, 26, 27, 31, 33, 35, 37, 40, 41, 51, 55, 59 and 60 need 1920×1080 only.

### Property · Access (U4-11)
| Id | Screen and state | Setup | Expect |
|---|---|---|---|
| 50 | Property · Access · populated | own the dev apartment (Buy it on the Property page in the dev session), then the Access tab | One card "Dev test apartment · 2 people with access". Rows: "Alex Mercer · Use" and "Offline player · Use and lock · Offline", each with Remove. A Share button bottom-right. No search in the toolbar on this tab. |
| 51 | Property · Access · remove confirm | click Remove on Alex Mercer | The row becomes an inline confirm "Remove Alex Mercer's access?" (same height). Confirm: "Access updated." and the row goes after the list reloads. |
| 52 | Property · Access · share form | click Share | Rights chips Use / Lock / Use and lock, and the online player list (editor: "Nobody else is online"), Cancel and Share (disabled until a player is picked). |
| 53 | Property · Access · nothing owned | release the apartment, reopen Access | "You don't own a property here". |
| 54 | Property · Access · loading | own the dev apartment, `rp_dev_page_state property.access loading`, Access tab | "Loading access…" stays (a forced load sends nothing and never times out). |
| 55 | Property · Access · error + Retry | `rp_dev_page_state property.access error` | The cloud_off error with Retry. Click Retry: still the error. Then `rp_dev_page_state property.access off`: the list reloads to shot 50. |
| 56 | Property · page loading | `rp_dev_page_state property loading`, open Property | DrnPage loading state "Checking who owns each door…"; no tabs or rows. |
| 57 | Property · page error + Retry | `rp_dev_page_state property error` | "Property status isn't available" / "The server hasn't shared who owns each door yet." with Retry (shown even on a map with no doors). `rp_dev_page_state property off` → the normal page. |
| 58 | Property · Yours / For sale / All | `rp_dev_property_own` (lists group ids), `rp_dev_property_own <groupId> 1`, open Property | Tabs Yours, For sale, All, Access with counts; one card of rows: icon, name, "Owner · N doors" or "$price · N doors", status badge. The Yours tab is picked first when you own one. Switch each tab: the chip shows accent selection, nothing resizes. |
| 59 | Property · search no match | type "zzz" in the toolbar search | "No properties match / Try another name or owner." |
| 60 | Property · facing a door | run_csharp: turn the pawn to face a property door within reach | A facing card with the door's name, status badge, and Lock or Unlock plus Sell (owner) or Buy (for sale). Buy or Sell opens an inline Cancel / confirm row of the same height. |

If the dev scene has no property doors, the whole Property page shows its empty state and shots 50–55 and 58–60 are not seen in the editor (56–57 still are). Forced states need the editor dev session; `rp_dev_page_state clear` ends them.

## Buttons to click (through their handlers)
- Places: every group chip, search, Retry.
- Map: a place pin (select, then again to clear), a party pin, a call pin, a chip that hides every pin but yours.
- Budget: Edit budget, Cancel, Save budget, Dismiss → Cancel / Dismiss head, Appoint → Cancel, Retry (budget, Public pay, Changes).
- Government: demotion Yes, demotion No (reset with `rp_dev_gov demote 0` then 1).
- Government: Announce, Declare, End → Cancel / End now, Enact → Cancel / Enact law, Open → Cancel / Open poll, Retry.
- Permits: Apply, a permit chip, Retry.
- Overview: Repeal → Cancel / Repeal law, Stand, Vote, Show (last poll result).
- Property: every tab chip, search, Lock / Unlock, Buy → Cancel, Sell → Cancel, page Retry (57).
- Property · Access: Remove → Cancel / Remove, Share → a rights chip → Cancel, Retry.
- Notices: Volunteer → Cancel / Volunteer.

## Not seen here (needs real keys, focus or a second player)
- Appoint a head with a real player picked, Issue or Revoke a permit to another player, a second player's EMS call accepted by someone else ("Taken"): they need a second player.
- Real business directory on a dedicated server: store sites with Business bound, NPC posts and ATMs placed on thieves.rpdowntown3t (the dev scene may have none: then Places shows only Business's dev rows).
- Opening the menu with the real M key, and the permit desk NPC's Use.
