# UI Commerce shot list
Commit the code is at: HEAD (UI Commerce 5717f9f and later)
UI-Matrix rows: `ATM (opened with Use at a city ATM)`, `Business page (staff, invites, found a business, Stock, Services, Care)`,
`Store counter screen (opened with Use at a store)`, `Shop`, `Payments`, `Jobs` (re-shoot only the parts listed below).

Every screen runs in the editor dev session; nothing is saved. Pages open with `DrnMenu.ShowPage( "<id>" )` (rail ids
`business`, `shop`, `payments`, `jobs`). The ATM and the store counter open only after Use, so the probes below send the
same request the Use press sends (`GameManager.RequestAtmOpen` / `RequestStoreOpen`); the dev host then answers exactly as
it does for Use. "(forced)" means a field set in memory on the open panel because the dev host can't produce that state.

## Setup (once)
- console: `rp_dev_session 1`, `rp_dev_wallet 2500`
- Forced states: `rp_dev_page_state <key> <loading|error|off>` (keys `business`, `business.overview`, `business.log`, `business.contracts`, `atm`, `receipts`, `jobs.detail`, `business.applications`, `shop`, `jobs`); `rp_dev_page_state clear` ends them all. Open pages reload when a force changes.
- ATM: `rp_dev_atm` (places "Dev ATM" in front of you; stay where you are)
- Store: `rp_dev_store general` (places "Test general store", site `dev.general`, in front of you)
- run_csharp, open the ATM:
  `using DarkRPNext; var atm = Game.ActiveScene.GetAllComponents<DrnAtm>().First(); GameManager.RequestAtmOpen( atm.AtmId );`
- run_csharp, open the store:
  `using DarkRPNext; var s = Game.ActiveScene.GetAllComponents<DrnStoreSite>().First(); GameManager.RequestStoreOpen( s.GameObject.Id );`
- run_csharp, open a page: `DarkRPNext.Client.DrnMenu.ShowPage( "business" );` (or `shop`, `payments`, `jobs`)
- Close a world screen with its Close button (or walk away / `kill`; the screen closes by itself out of reach or on death).
- Afterwards: `rp_dev_business owner 0`, `employee 0`, `duty 0`; `rp_dev_medical role none` (or the reset its help lists).

## Shots

### ATM (DrnAtmScreen)
Dev ATM: cash $350, bank = wallet, withdraw fee 2 %, $5,000 per transaction, $10,000 a day.

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| A01 | ATM · deposit (populated) | open the ATM | Sheet centred over the scrim; title "Dev ATM"; Cash and Bank stats; tabs Deposit / Withdraw / Transfer; amount field with $20/$50/$100/$500 and a Most chip; Recent activity list or its empty state below. No outline or old text. |
| A02 | ATM · activity loading (forced) | `rp_dev_page_state atm loading` with the ATM open | Spinner in the Recent card only; rest of the sheet usable; it never times out while forced. |
| A03 | ATM · activity error + Retry (forced) | `rp_dev_page_state atm error`; then `rp_dev_page_state atm off` and click Retry | Inline error with Retry in the Recent card; after off, Retry loads the rows. |
| A04 | ATM · deposit done | Deposit tab, $50 chip, Deposit | Green line "Deposited $50"; Cash $300, Bank +$50; a Deposit row on top of Recent. |
| A05 | ATM · withdraw with fee | Withdraw tab, type 100 | Fee line "$2 fee"; button total includes the fee; Most chip = largest amount that fits with the fee. Press Withdraw → Cash +$100, Bank −$102. |
| A06 | ATM · refused (over limit) | Withdraw, amount 6000 | Amber reason (over the per-transaction limit), nothing sent, layout doesn't move. |
| A07 | ATM · transfer review | Transfer tab, pick "Test recipient", $50, Review | Review lines: They receive $50 · Transfer fee · From your bank (total); Cancel and Confirm; countdown. |
| A08 | ATM · transfer done | Confirm on A07 | Green "Sent $50 to Test recipient"; Transfer row in Recent. |
| A09 | ATM · recent scrolled to bottom | after A04–A08 scroll Recent to the end | Last row fully visible, nothing clipped by the sheet. |

### Store counter (DrnStoreScreen, DrnStockPanel)
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| S01 | Store · NPC clerk, city prices | open the store (`rp_dev_business owner 0`) | Wide sheet; title "Test general store"; who serves (NPC clerk); product tiles (Theme DrnItemTile, icon, name, price); Pick an item. No Stock tab. |
| S02 | Store · item picked | click Apple | Tile keeps its size, accent border + check mark; detail with price and Buy. |
| S03 | Store · review | Buy | Server quote: price, Cancel / "Confirm $X", countdown. |
| S04 | Store · bought | Confirm | Green "Bought Apple"; screen reopens with fresh prices; wallet lower. |
| S05 | Store · can't afford | `rp_dev_wallet 3`, pick a product over $3, Buy | Amber refusal from `DrnStoreRules.Reason`, Buy not sent twice. Then `rp_dev_wallet 2500`. |
| S06 | Store · owner away, markup | close; `rp_dev_business owner 1`; `rp_dev_store general` again; open | Mode owner away; prices include the owner's markup; Buy / Stock tabs (owner has Stock + Prices). |
| S07 | Store · staffed, Stock tab | `rp_dev_business duty 1`, wait out the grace, reopen, tab Stock | DrnStockPanel: rows with stock, base / price / max; Restock 1–500 field; price field in [base, max]. |
| S08 | Store · restock / price result | restock 10 of a product; set a price above max | Green "Restocked"; amber reason for the bad price; rows keep their size. |
| S09 | Store · out of stock (staffed) | buy a product whose stock is 0 | Amber "Out of stock" refusal. |
| S10 | Store · car dealer wording | (only if a car lot exists in the scene) | "Garage full" / "Your garage is full." instead of an item limit. Mark N/A otherwise. |
| S11 | Store · Offer to player (staff, on duty) | `rp_dev_business employee 1` (or owner 1), `rp_dev_business duty 1`, wait out the grace, reopen the store, pick a stocked product, click "Offer to player" | "Offer to player" sits left of Buy, same row height; a card "Offer {item}" with Cancel opens below the item: the dev session lists "Test buyer (you)"; Cancel closes it. Click Test buyer: green "Offered {item} to Test buyer (you)…" line (Stores' StoreTradeResult, 91e8b52), and the store screen reopens with only that row (Stores' dev trade, a1f8986); buy it through quote and confirm. Not for cars. Refusal: `rp_dev_business duty 0`, reopen, the button is gone; with stock 0 the button is hidden. |

### Business page (DrnBusinessPage), rail `business`
Dev businesses: "Dev General Store" (owner / employee toggles) and "City Hospital" (with `rp_dev_medical role ...`).

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| B01 | Business · invite only | `rp_dev_business owner 0`, `employee 0`; open the page | Invites card "Dev General Store · Clerk" with Accept / Decline; Found a business card (Building "Dev Corner Shop", Kind chips, Name, Found for $X). |
| B02 | Business · loading (forced) | `rp_dev_page_state business loading` (whole page) and `rp_dev_page_state business.overview loading` (overview card) | DrnPage inline spinner with the header shown; overview card "Loading the business…". |
| B03 | Business · error + Retry (forced) | `rp_dev_page_state business error`, then `business.overview error`, then `business.log error` (Log tab); end with `rp_dev_page_state clear` and click Retry | Page error "Business couldn't load" / "No reply from the server." with Retry; overview "The business didn't load" with Retry; Log error with Retry; after clear each Retry loads. |
| B04 | Business · empty (forced) | no businesses, no invites, nothing to found | Empty state, no tabs. |
| B05 | Business · Overview (owner) | `rp_dev_business owner 1`; reopen | Header with duty toggle, Found a business, Refresh; stats Account, Sales today, On duty X of Y; wage warning text if any; On duty now, Your role, Your pay; Account card Deposit / Withdraw. |
| B06 | Business · Overview (employee) | `owner 0`, `employee 1` | No Withdraw (unless permitted); "Leave business" button. Click → DrnConfirmRow "Leave Dev General Store?" with Keep working here / Leave (don't confirm; Keep working here). |
| B07 | Business · Staff | owner, tab Staff | Dense rows, status dot + caption (On duty / Online / Offline); pick Test Employee → Member card with identity block, role chips, Fire. Selected row keeps its size. |
| B08 | Business · Fire confirm | B07, click Fire | DrnConfirmRow "Fire Test Employee?" in place of the button; Cancel restores. |
| B09 | Business · Hire + Roles | Staff tab, scroll | Hire card: player picker (short list), role chips, Send invite; Roles list with cut %, wage, seats editor. Scroll to the bottom: last role fully visible. |
| B10 | Business · Stock | tab Stock | Same DrnStockPanel as S07. |
| B11 | Business · Services | switch to City Hospital (`rp_dev_medical role ceo` or similar), tab Services | Fees with min..max; edit a fee → "Fee saved."; out of range → amber reason. |
| B12 | Business · Care, off duty | City Hospital, tab Care, off duty | Empty state asking to go on duty. |
| B13 | Business · Care, EMS call | `rp_dev_medical role paramedic`, `rp_dev_medical duty 1`, `rp_dev_medical patient` | Call row with directions and Accept; Accept → responder you; Revive shown. Offer heal / treat buttons only for listed services. Never use `rp_dev_medical die`. |
| B14 | Business · Settings | owner, tab Settings | Open / Closed chips; markup field + chips up to the max; Save → result line. |
| B15 | Business · Log | tab Log | Sale, Cut, NPC sale, Wholesale, Hired rows with icons and amounts. |
| B16 | Business · founded | `owner 0`, Found a business: kind General store, name "Test Shop", Found | "Business founded."; the new business is selected. |
| B17 | Business · chips | with two or more businesses | Business chips row above the tabs; switching keeps the tab. |
| B18 | Business · Your contracts (contractor) | `rp_dev_business owner 1`, open the page | Card "Your contracts" above the founding card: "Deliver 10 crates to the docks" (Dev General Store · $350 · Answer within …) with Decline / Accept; "Drive a patient to the clinic" with a green Paid badge. Accept → "Contract accepted…", the row shows In progress + Cancel; Cancel → DrnConfirmRow "Cancel …? You won't be paid." with Keep it. |
| B19 | Business · Contracts tab (Hire) | owner, Dev General Store, tab Contracts | Tab with open count; list: Restock the back room (Test Employee, In progress, Mark done, Cancel), Paint the shop sign (Test Nurse, Offered, Cancel). Mark done → "Contract marked done and paid." and the account drops by $200; Cancel → confirm row. |
| B20 | Business · Offer a contract | Contracts tab, scroll | Player picker (Test applicant in dev), Job, Pay, Time to accept + 1 hour / 1 day / 7 days chips; button "Offer to {name}" disabled until all are valid. Offer → "Contract offered." and a new Offered row. Pay over the account or a title of 61 characters → amber reason. Scroll to the bottom: the button fully visible. |
| B21 | Business · Contracts loading / error (forced) | `rp_dev_page_state business.contracts loading`, then `error`, then `off` and Retry | Spinner "Loading contracts…"; then "Contracts didn't load" with Retry; after off, Retry lists the rows. |
| B22 | Business · Staff · Applications | `rp_dev_business owner 1`, Dev General Store, Staff tab | Staff tab badge "1 applied"; Applications card above Hire: Test Applicant, detail "Clerk · N ago" (+ note), Decline and Hire. Hire → "Hired. They're on the staff list now.", the row shows a green Hired badge and the staff list gains them; Decline on another → red Declined. |
| B23 | Business · Applications loading / error / empty | `rp_dev_page_state business.applications loading`, `error` (Retry), `off`; a business with none | Spinner "Loading applications…"; "Applications didn't load" + Retry; "No applications" / "Players apply from the Jobs page's open positions." |

### Shop, Payments, Jobs (re-shoot only what changed since 1ffd1f0 / c5598d2)
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| P01 | Payments · review with bank fee | rail `payments`, Test recipient, $50, Review | Amount, Bank fee, You pay; button "Pay {total}". Cash and bank both shown. |
| P02 | Shop · cash then bank | rail `shop`, `rp_dev_wallet 2500` (dev cash $350), pick Test vest ($400), Buy, Confirm | Paid from cash first, then bank; result line correct. |
| P03 | Shop · quantity stepper | rail `shop`, pick Apple (dev shop: apple, bread, water, coffee stack), Buy | After the first quote: − "1 of N" + beside Cancel / Confirm; + re-quotes ("Waiting…" then "Confirm 3 for $X"); − at 1 and + at the max are disabled. A weapon or gear item shows no stepper. Confirm 3 → "Bought 3 × Apple."; a quantity above the wallet → "Bought k of n × Apple. The rest was refused." (dev buys every unit since Server v2 23b2a7f0 + Server APIs 75e695ad). |
| P04 | Shop · populated, search, no match | rail `shop`; type `apple` in Find; then `zzz` | Grid of 11 dev products with icons and prices; `apple` leaves Apple; `zzz` shows "Nothing matches" / "Try another word or category." |
| P05 | Shop · can't afford, then recovery | `rp_dev_wallet 0`, pick Medkit ($75), Buy; then `rp_dev_wallet 2500`, Buy again | Price caption red; the host's refusal shows in the item's second line, layout unchanged; after the wallet is restored the quote and Confirm appear. |
| P06 | Shop · limit reached | buy Notebook (limit 3) until refused | Refusal line names the limit; Buy disabled or refused, no layout change. |
| P07 | Shop · loading / error + Retry (forced) | `rp_dev_page_state shop loading`, then `shop error`, Retry (still error), then `shop off` | Spinner; "The shop didn't load" / "The server didn't answer." with Retry; after off the grid reloads. |
| P08 | Shop · scrolled to the bottom | rail `shop`, scroll the grid to the end | Last tile row fully visible above the page edge. |
| J06 | Jobs · populated and scrolled | rail `jobs`, scroll to the end | Current job card, Open positions, Your applications (dev), every job card with salary, slots, description; last card fully visible. |
| J07 | Jobs · loading / error + Retry (forced) | `rp_dev_page_state jobs loading`, then `jobs error`, Retry, then `jobs off` | Spinner; "Jobs didn't load" / "The server didn't answer." with Retry; after off the list reloads. |
| J01 | Jobs · Open positions | rail `jobs`, scroll to the Open positions card | Rows "Dev General Store · Clerk" with wage / cut, free seats; Join or Apply; result replaces the row detail. Bottom of page fully visible. |
| R01 | Payments · Receipts (populated) | rail `payments`, `rp_dev_receipts full`, toolbar tab Receipts | Send / Receipts tabs in the toolbar; Receipts card: dense rows with an icon per kind, title (item name for purchases, else the kind), detail (other party · Cash/Bank or both split · date · #sequence), signed amount badge (green when money came in). Pager under the list: next enabled (two pages). |
| R02 | Payments · Receipts page 2 and bottom | R01, pager next, scroll to the end | Page 2 rows; previous enabled, next disabled; last row and pager fully visible. |
| R03 | Payments · Receipts empty | `rp_dev_receipts empty`, Refresh | "No receipts yet" / "Purchases and payments you make show here." |
| R04 | Payments · Receipts loading, busy, error + Retry | `rp_dev_page_state receipts loading`; `rp_dev_receipts busy` + Refresh (stays loading, retries each second); `rp_dev_receipts unavailable` + Refresh (or `rp_dev_page_state receipts error`) → "Receipts didn't load" with Retry; `rp_dev_receipts full` + Retry → rows. |
| D01 | Payments · Donate (to the city) | rail `payments`, toolbar Donate | "Give to" short list: The city (selected, check mark), your businesses, businesses with openings, Dev business; "Donate to the city" card: amount + $10/$50/$100/$500 chips, Cash first / Cash / Bank chips with a hint naming the balance, Donate $X. Donate $50 → "Donating…" then green "Thank you. You gave $50 to the city."; cash or bank drops. |
| D02 | Payments · Donate refused | pick Dev General Store (from openings) or any non-dev business, Donate $10; then Bank + an amount above the bank | Amber "No eligible player or business for that." (dev bank accepts only city and dev); then the funds reason. Layout doesn't move. |
| D03 | Store · Donate | open the store, header Donate | Donate card above the items, "Donate to the city" for a city store (owner 0), "Donate to Test general store" when owned; Close hides it. |
| J02 | Jobs · detail, eligible | rail `jobs`, the info button on Medic | Card above the grid titled Medic: Salary, Seats, Kind stats; green "You can take this job now."; description; Equipment, Uniform (required), Job switch wait rows; "Apply for Medic". Job cards keep their size. Close (x) hides it. |
| J03 | Jobs · detail, every refusal | info on Mechanic (cooldown, wait counts down), Chef (requirement), Guard (full), Taxi (return delay) | Amber reason line for each; no Apply button. |
| J04 | Jobs · detail loading / error | `rp_dev_page_state jobs.detail loading`, then `error`, then `off` + Retry | "Loading the job…"; "The job didn't load" with Retry; after off the detail shows. |
| J05 | Jobs · Your applications | rail `jobs` in the dev session | "Your applications" card above Open positions: Nurse, "City Hospital · applied N ago · waiting for an answer", Withdraw. Withdraw → "Application withdrawn.", the row turns Withdrawn. Apply on an open position opens a note field (optional, 120 characters; longer shows an error and disables Send application) with Cancel and Send application → "Applied. The business answers on its Business page; you'll get a notice.", its row button reads Withdraw. |

## Buttons to click (through their handlers)
- ATM: Deposit / Withdraw / Transfer tabs, each preset, Most, Deposit, Withdraw, Review, Cancel, Confirm, Retry (activity), Close.
- Store: product tile, Buy, Cancel, Confirm, Buy / Stock tabs, Restock, Set price, Close.
- Business: Accept and Decline invite, duty toggle, Refresh, Found a business, Check again, Found for $X, Deposit, Withdraw,
  Leave business → Keep working here, every tab, member row, role chip, Fire → Cancel, player in Hire, Send invite, role
  edit Save, Services fee Save, Care Accept / Revive / Refresh / offers, Settings Save, Retry.
- Payments: Review, Cancel, Pay. Jobs: Join, Apply.

## Not seen here (needs real keys, focus or a second player)
- Opening the ATM and the store with the real Use key (probes send the same request).
- Store "Offer to player" to a second real player (their screen opening with the row, 60 s, both notices); "Nobody close enough" with no one in reach.
- Transfer and payment to a second real player; a real employee accepting an invite; another staff member on duty.
- Typing in fields (set the field value on the panel instead).
