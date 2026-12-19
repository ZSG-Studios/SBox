# UI Home shot list
Commit the code is at: HEAD (Character c83f970, 2a86942 and later; Home 13f7faf, 1ed5512, d376e6c, b8b2c7c, 68626f8 and later; Help 2d59655, 7d79d68, d69f4bd, 25738bd, fef1014 and later)
UI-Matrix rows: `Home`, `Character`, `Help`

Pages: `Client/Interface/Pages/Home/DrnHomePage`, `Pages/Character/DrnCharacterPage` (+ `DrnAppearanceCard`, `DrnCharacterPreview`), `Client/Interface/Help/DrnHelpPage`.
Open each through the menu shell: open M, then the rail entry (Home is the menu's first page), or run_csharp `DarkRPNext.Client.CityHelp.TryOpenPage( "character" )` / `"help"` (internal static; call by reflection if needed).
Forced states use reflection on the mounted panel (find it with `Game.ActiveScene` UI: the first panel of type `DarkRPNext.Client.DrnAppearanceCard` etc.), set the field, then `StateHasChanged()`.

## Setup (once)
- console: `rp_dev_session 1`
- Home extras, as each shot says: `rp_dev_objective "Deliver the parcel to 12 Canal St"`, `rp_dev_gov emergency 1`, `rp_dev_gov custody 1`, `rp_dev_gov mayor 1` then `rp_announce "Road works on Canal St tonight"`, `rp_dev_activities on`, `rp_dev_medical patient 0`.
- Forced states (R-24): `rp_dev_page_state home|character loading|error|off`, `rp_dev_page_state clear` ends all.
- Afterwards: `rp_dev_objective ""`, `rp_dev_gov emergency 0`, `rp_dev_gov custody 0`, `rp_dev_gov mayor 0`, `rp_dev_activities off`.
- Clicks without real input (shots 08–09d): run_csharp on the mounted `DarkRPNext.Client.DrnHomePage` and call its private `Go( "jobs" | "inventory" | "shop" | "payments" | "character" )` by reflection. That is the exact delegate each row and the Change job button press. Note in the README row that the click was simulated.

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Home · plain | open M (Home), no extras | Header "Home" only (no subtitle). Identity card: avatar, "Welcome back, <name>", job line, ghost "Change job" at the right. One stat row of DrnStat tiles (Cash/Bank or one balance, Salary, Players online; any without data or hidden in HUD settings is absent, never "Hidden" or a dash). Two equal cards: Quick actions (Inventory with "Key: …" only if bound, Shop, Payments, Character, Call EMS) and Staff online with a count badge. Nothing below the grid. Theme gaps only. |
| 02 | Home · objective | `rp_dev_objective "Deliver the parcel to 12 Canal St"` | A flag row under the identity line inside the same card: the text, detail "Current objective" (· source when set). Card grows, nothing else moves sideways. `rp_dev_objective ""` hides it again. |
| 03 | Home · City news | `rp_dev_gov emergency 1`, `rp_dev_gov custody 1`, then an announcement (see Setup) | "City news" card between the stats and the grid: custody row "In custody · N left" first, then the emergency row with time left, then up to 3 announcements (author as detail). Card absent when none of these is in effect. |
| 04 | Home · Activities | `rp_dev_activities on` | Activities' own DrnActivitiesCard sits full width above the grid; absent with `rp_dev_activities off`. Its content is Activities' (their shot list). |
| 05 | Home · unread replies | deliver a private reply (e.g. `rp_gov` as any player, then close the reader) | First Quick actions row "1 new private reply" (mail icon, "Key: P" detail). Clicking it opens the reader over the menu (report whether it does). |
| 06 | Home · Call EMS | `rp_dev_medical patient 0`, click Call EMS | Row detail turns "Calling EMS…" then shows the host's answer; with no patient, the refusal reason. Row keeps its height. |
| 07 | Home · staff | as Home's existing row (staff 1 → 0 → 1) | "No staff online" row when none; names when some; "N more" after 4. |
| 08 | Home · quick action Change job (U1-44) | click "Change job" on the identity card | The shell shows the Jobs page with the rail's Jobs entry highlighted, the same page and state as clicking Jobs on the rail. Back to Home from the rail. |
| 09a | Home · quick action Inventory (U1-44) | click the Inventory row | The Inventory page, the same as rail Inventory; the row detail showed the player's Inventory key. Back to Home. |
| 09b | Home · quick action Shop (U1-44) | click the Shop row | The Shop page, the same as rail Shop. Back to Home. |
| 09c | Home · quick action Payments (U1-44) | click the Payments row | The Payments page, the same as rail Payments. Back to Home. |
| 09d | Home · quick action Character (U1-44) | click the Character row | The Character page, the same as rail Character. One shot per click is enough; record any row that does nothing or lands on a different page than its rail entry. |
| 09e | Home · loading (forced, R-24) | `rp_dev_page_state home loading`, open M | Header "Home", then the page-wide loading state ("Loading…" with spinner) in place of the body; nothing else. Stays until lifted (nothing is sent). |
| 09f | Home · error + Retry (forced, R-24) | `rp_dev_page_state home error`; click Retry; then `rp_dev_page_state home off` | Header "Home", then the error state: home icon, title "Home couldn't load", detail "No reply from the server.", compact Retry. While forced, Retry stays on the error. After `off` the page reloads to shot 01 by itself. Finish with `rp_dev_page_state clear`. |
| 10 | Character · populated | open Character | Identity card: drn-identity large (avatar, character name or Steam name, second line "No character name yet" or the Steam name), job badge, ghost "Set name"/"Rename". Below: split with Preview card left ($drn-side-width; model visible, caption "Wearing Original") and on the right: Clothing colour (grid of Original + permitted colours, each a row with a swatch and radio mark), Favourites (2 rows), Job uniform (1 row), then actions row: status note, Undo, Reset, Cancel, Apply (primary). |
| 11 | Character · colour picked | click the sky-blue swatch in the colour picker (hover tooltip reads "Sky blue") | Preview recolours the clothes; caption "Preview: Sky blue. Apply to wear it."; the swatch shows the accent border and check without changing size; the Original row above the picker is unchecked; no hex field; "Tint strength" section appears with Full and Light rows (a refused strength says "Not allowed on this server"). Cancel and Apply enabled. |
| 12 | Character · light strength | click "Light" | Preview lighter; Light row checked; colour row stays checked. |
| 13 | Character · favourite saved | with a colour picked, click Save on Favourite 1 | Row detail shows the colour name and a swatch; status "Saved … as favourite 1."; Recall disabled while that colour is picked. Pick Original, then Recall → picks it back. |
| 14 | Character · Cancel / Reset | click Cancel; pick a colour then Reset | Cancel returns the pick to the worn colour; Reset picks Original (preview shows original clothes). |
| 15 | Character · Apply refused | pick a colour, click Apply | The dev session is not a dedicated server, so the host refuses or does not answer: the status note shows a one-line reason or "No reply from the server." after 6 s. Buttons stay put. |
| 16 | Character · rename field | click "Set name"/"Rename", type "x1" | Field "Character name" with the red error "Use letters, with a space between first and last name.", Save name disabled; Cancel closes it. Type "Sam Rivers": error clears, Save enabled. Click Save name: status "Checking the name…" then the host's answer. |
| 17 | Character · loading (forced, R-24) | `rp_dev_page_state character loading`, then open Character (or with it open: it reloads) | Clothing colour card shows the "Loading colours…" row and stays there (nothing is sent, no timeout); the other cards stay; the name line shows the Steam name. |
| 18 | Character · error + Retry (forced, R-24) | `rp_dev_page_state character error`; click Retry; then `rp_dev_page_state character off` | "Colours unavailable" row, detail "No reply from the server.", compact Retry. While forced, Retry fails again at once. After `off` the card reloads by itself to shot 10 (colours and the character name back). |
| 19 | Character · no outfit (forced) | `State = View.NoOutfit` | "No outfit to tint" row. |
| 20 | Character · bottom | scroll the body to the end | Actions row fully visible, nothing clipped at 4:3 and 130%. |
| 21 | Character · uniform required | join the dev Medic job (`dev.medic`, Jobs page), then open Character; afterwards join any other dev job and reopen: the lock is gone | Top row "Uniform required" with a lock icon and "Your job requires its uniform. Leave the job to pick another colour."; Original row, colour picker and strength rows look disabled and nothing changes on click; Reset and Recall are disabled; the Job uniform card's Use still works; no row changes size. The Job uniform row shows Sky blue. Real Police refusal (LocalRun) not seen. |
| 22 | HUD portrait (U6-40) | close the menu; then Settings · HUD, turn "Show portrait" off and back on | Portrait shown by default: the Steam avatar beside the name on the vitals card, sized to the name line. Off hides it and the name line closes up; on brings it back. Nothing else on the card moves. Settings and HUD layout are HUD's and Client UI's; this shot only shows the portrait is visible. |
| 30 | Help · Basics | open Help | Header "Help", tab row (Basics, Keys, Money, City, Medical, Services, Building, Survival) in the toolbar, cards First steps (ghost "Replay introduction"), The menu, Messages and letters and City events (Messages key shown, or "in the menu" when unbound); key names in text are the player's own (e.g. "Press M"). |
| 31 | Help · Keys | click Keys | "Shortcuts" card (every DarkRP Next control: label, purpose, key badge; unbound shows "Off"; ghost "Change keys"), then one card per Settings group of game keys (Menus, Hotbars, Building, World, Driving, Combat…). |
| 32 | Help · Keys bottom | scroll Keys to the end | Last group card complete, nothing clipped. |
| 33 | Help · Money, City, Medical, Services, Building, Survival | click each tab | Cards of one-line rows; the body scrolls back to the top on each tab change; Money has Cash and bank, ATMs, Stores and Businesses; Services has Finding services, Taxi, Your vehicles, Mechanic, Courier and Working in services; City government has Demotion vote and Job doors; Basics' Messages card ends with Voice; Building has Building guide (ghost "Open", with Prop costs and Wiring rows), Parties and Prop safety; Survival has Food, water and stamina, then Cooking. Scroll Money and Services to the end: last card complete. |

## Buttons to click (through their handlers)
- Home: Change job (→ Jobs), each Quick action (→ Inventory, Shop, Payments, Character), Call EMS, unread replies row, Retry (forced error).
- Character: each colour row, Full/Light, Save and Recall on both favourites, Use (job uniform, when the job has one), Undo (after an accepted Apply only: not reachable in the dev session), Reset, Cancel, Apply, Set name/Rename, Save name, Cancel (rename), Retry (forced error).
- Help: every tab, Replay introduction, Open (building guide), Change keys (→ Settings).

## Not seen here (needs real keys, focus or a second player)
- Accepted Apply and Undo: the host only applies tints on a dedicated server (Coordinator's local run).
- Rename accepted: needs the dedicated host's profile.
- Typing in the rename field needs focus; if the field can't take text without focus, set `draft` by reflection and mark typing "not seen: needs focus".
- Preview drag-to-turn needs a mouse drag.
- Call EMS for a real downed second player.
