# Business shot list
Commit the code is at: HEAD
UI-Matrix rows: `Business page (staff, invites, found a business, Stock, Services, Care)` (server half: the dev answers behind it)

Business owns no page of its own: the Business page is UI Commerce's (`ui-commerce.md`), City · Budget is UI City's (`ui-city.md`) and the Jobs page openings are UI Commerce's. These shots check that the data Business's dev session answers with reaches those screens. Take them only at `rp_dev_viewport 1920 1080`, default theme and scale; the full size and look set is on the page owners' lists.

## Setup (once)
- console: `rp_dev_session 1`
- console: `rp_dev_business owner 1`, `rp_dev_business duty 1`, `rp_dev_business mayor 1`, `rp_dev_business funded 1`

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| Z01 | City · Budget as Mayor | open M, rail "city", Budget | One line reads "Prize and event rewards (daily cap)" at $2,000 next to the Police Department, City Hall, City Hospital and City EMS lines. |
| Z02 | Business page · Log after a contract is paid | run_csharp: `using DarkRPNext; GameManager.BusinessContractsReply += (r, b, rows) => GameManager.RequestContractDone( rows.First( c => c.State == DrnContractState.Active ).Id, Guid.NewGuid() ); GameManager.RequestBusinessContracts( "dev.store", Guid.NewGuid() );` then open M, rail "business", Dev General Store, Log | The top row is "Contract paid", $200, "Restock the back room", by you. The store balance is $200 lower than before. |
| Z03 | Jobs page · openings | open M, rail "jobs" | Openings list the City Hospital nurse and a courier as joinable and the Dev General Store clerk as apply-only. |
| Z04 | Business page · Found a business (B-06) | console `rp_dev_business owner 0`; open M, rail "business", Found a business | Fee $500, building "Dev Corner Shop", 1 of 1 allowed, four types (General store, Gun store, Mechanic, Taxi company). |
| Z05 | Business page · founded (B-06) | after Z04: run_csharp `using DarkRPNext; GameManager.RequestBusinessRegister( "store.gun", "Corner Guns", Guid.NewGuid() );` then open M, rail "business", Log | The business reads "Corner Guns", Gun store, owned by you; the Log's top row is the $500 registration fee. Console `rp_dev_business owner 1` after (the name stays until the session restarts). |
| Z06 | Business page · City Hospital wage warning (B-10) | console `rp_dev_business mayor 1`, `rp_dev_business funded 0`; open M, rail "business", City Hospital | The overview shows the skipped-wage warning; City · Budget has no City Hospital funding line. `rp_dev_business funded 1` after: the warning is gone. |
| Z07 | City · Budget after a Mayor's change (B-28, B-29) | `rp_dev_business mayor 1`; run_csharp `using DarkRPNext; GameManager.RequestCityBudgetChange( 7, new[] { new DrnCityBudgetLine( "drn.police", "", 700 ), new DrnCityBudgetLine( "drn.hospital", "", 400 ), new DrnCityBudgetLine( "city.rewards", "", 2000 ), new DrnCityBudgetLine( DrnBusinessRules.WageLine( "drn.hospital", "nurse" ), "", 120 ) }, Guid.NewGuid() );` then open M, rail "city", Budget | Sales tax 7%; Police Department $700; City Hospital · Nurse salary $120; the change log's top row is yours and lists tax 5→7, police 600→700, nurse salary 80→120 and the removed City Hall and EMS lines. |
| Z08 | City · Budget refusal (B-29) | as Z07 with the nurse salary at 1500 | A short English out-of-bounds refusal; the budget is unchanged. |
| Z09 | Business page · appointed head (B-25) | `rp_dev_business mayor 1`; run_csharp `using DarkRPNext; GameManager.RequestCityAppoint( "drn.hospital", 1000000000000001, Guid.NewGuid() );` then open M, rail "business", City Hospital, Log | Top row: Hired, Test Employee, "CEO (appointed by the Mayor)". The directory lists the Police Department as owned by City. After: `GameManager.RequestCityDismiss( "drn.hospital", Guid.NewGuid() );` adds a Fired row. |
| Z10 | Business page · service fees (R-76) | `rp_dev_business mayor 1`; run_csharp `using DarkRPNext; GameManager.RequestBusinessSetFee( "drn.hospital", "heal", 75, Guid.NewGuid() );` then open M, rail "business", City Hospital, Services | Heal reads $75 (bounds $10–$250); the Log's top row is "Heal fee $75". With 300 the page shows an out-of-bounds refusal and Heal stays $75. |
| Z11 | Business page · dev toggles (B-45) | console `rp_dev_business` (lists the toggles), then `rp_dev_business owner 0`, `rp_dev_business employee 1` | Dev General Store shows you as Clerk with Sell only (no account, no Hire). `owner 1` + `employee 0` puts you back as Owner with every tab. |

## Buttons to click (through their handlers)
- `RequestContractDone` (Z02), `RequestBusinessRegister` (Z05), `RequestCityBudgetChange` (Z07, Z08), `RequestCityAppoint` / `RequestCityDismiss` (Z09), `RequestBusinessSetFee` (Z10). Contract offer, accept, decline and cancel are on UI Commerce's Contracts tab (4376f57, `ui-commerce.md`).

## Not seen here (needs real keys, focus or a second player)
- Hire, cut and payroll with two real players; fines and ATM fees to the treasury; a store interior built by staff; Government's flows on the host: LocalRun-Checklist (Business rows).
- B-42 commands `rp_business_list`, `rp_business_reload`, `rp_business_setowner` are admin commands on the dedicated host (LocalRun); the `drn.business.*` keys are checked offline by the Client locale suite.
- A contract offered to a real second player, their accept, and the payment to their bank: needs a second player (covered offline: contract lifecycle, caps, expiry, payment entry).
- Fees credited to the treasury from a real ATM, and treasury rewards under the daily cap: need the dedicated host's ledger (covered offline: entries and cap bounds).
- The business log after a host restart (ledger history): needs a dedicated host restart.
