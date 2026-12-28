# Bank and ATMs: test coverage plan

QA owns this file. It lists the checks for CLAUDE.md "Bank and ATMs" and the death cash drop (b1c65d9), which suite holds each, and what each one needs from Server, Banking and Settings. **Status (2026-12-18):** sections 1–7 are covered by `ServerTests/Gameplay/BankingChecks.cs` (c7b3e67) and `CashJournalChecks.cs` (80dfc76); settings rules are in `ServerTests/Configuration/BankConfigChecks.cs`. Still open: the ATM transfer through the payment flow (no fee charged yet), and the daily limit counting transfers once Server time-stamps them. The contract in use is Banking's draft `Modules/Banking/Server/BankLedger.Server.cs` and the shared note `banking-server-request.md`.

The ledger checks go in a new `ServerTests/Gameplay/BankLedgerChecks.cs` and run real `Profiles` on `TestJournal`, as `ProfileTransfers`, `TransferRecovery` and `PurchaseRecovery` do today. The ATM, give and drop rules go in `BankRulesChecks.cs`. Those are pure functions where Banking exposes them; otherwise they are ordered source contracts, like `EquipmentChecks.Contracts`. Every new check is mutation-tested before it is committed.

## 1. Migration from the single balance

| Check | Expected |
|---|---|
| Replay an account written before v5 rows existed (v1–v4 rows only) | Bank = the old Balance and Cash = 0 (or StartingCash only for a new profile). No row is rewritten. |
| Replay the same account twice, and open it, close it and open it again | Identical Cash, Bank and Sequence each time. No row is added by opening. |
| Old transfer intents and property `Before` positions after the change | They still compare equal, and recovery still completes them (cash is kept outside `AccountPosition`). |
| New profile with StartingBalance B and StartingCash C | Bank B and Cash C. One Opening cash row when C > 0, none when C = 0. |
| `Modules.Bank` off | One balance = B + C. `PostCash` refuses. Purchases use the balance only. |

## 2. Cash rows (`CashMove`, v5)

| Check | Expected |
|---|---|
| `Valid` | Amount ≤ 0, Fee < 0, an empty Receipt, a deposit Fee ≥ Amount, a drop or pickup without a Reference, and an Opening fee are all refused. |
| `Fits` | Never leaves cash or bank below 0 or above int.MaxValue. Withdraw at Amount + Fee overflow is refused. A deposit at exactly all cash fits. |
| Deltas | Deposit: cash −A, bank +(A − F). Withdraw: cash +A, bank −(A + F). Drop: cash −A. Pickup: cash +A. Opening: cash +A. Bank never changes on a drop or a pickup. |
| `PostCash` with a stale `before` (not the ready instance) | Refused, and nothing is written. |
| The same receipt with the same content, posted twice | `Repeated`, and the balance moves once. With different content: `Refused`. |
| A write that throws (`WriteOverride`), then a reload | The row is either fully there or absent. The balance matches the rows. Retry after reload gives `Repeated` or `Applied` once. |
| A torn row (partial JSON) on disk | Replay stops or refuses as for v3/v4 rows. Never a half-applied cash change. |

## 3. ATM: deposit, withdraw, transfer

| Check | Expected |
|---|---|
| Amount 0, a negative amount, above `BankMaxPerTransaction`, and above `int.MaxValue` when the client sends it as text | Each refused with its reason code, and nothing written. |
| Daily limit (`BankDailyLimit`, withdrawals + transfers sent, UTC day) | The sum up to the limit passes; the next one is refused. A new UTC day resets it. Deposits never count. Rows carry `Time`. |
| Fees at 0% and at a set percent | Rounded down. A deposit fee comes out of the deposit; a withdraw and transfer fee is charged on top. A fee that makes the move not fit is refused, not clamped. |
| Out of range of every configured ATM, no ATM configured, and a dead actor | Refused before any journal call. The range is measured on the host from the caller's own pawn. |
| A caller acting for another session | Refused: the actor is the RPC caller's own ready session. |
| Transfer to self, to an offline player and to an unknown account | Refused with a reason. |
| Transfer journal recovery: sender quits after the intent and before either leg; after one leg; after both | On recovery both legs are applied or neither is. Money is conserved (sender −(A + F), recipient +A). Replaying recovery twice is a no-op. This reuses `TransferRecovery`'s "before", "partial" and "lost reply" write modes. |
| Rate limit and duplicate request ID | A second identical request is answered once. |

## 4. Shop: cash first, then bank

| Check | Expected |
|---|---|
| Cost ≤ cash | Only cash moves. |
| cash < cost ≤ cash + bank | Cash goes to 0 and bank pays the rest, in one row. The total spent is the cost. |
| Cost > cash + bank | Refused, and nothing moves. |
| Purchase recovery (`PurchaseRecovery`) with the new row | The split is replayed exactly. A retry never charges twice. |

## 5. Give cash

| Check | Expected |
|---|---|
| Within give range, alive, amount ≤ cash | Sender −A and recipient +A in cash, in one all-or-nothing entry. Both banks are unchanged. |
| Out of range, dead giver or receiver, to self, amount ≤ 0, amount > cash, receiver not ready | Refused, and nothing moves. |
| Crash between the legs | Recovery completes both legs or neither (same modes as section 3). |

## 6. Death drop and pickup (on by default, all carried cash)

| Check | Expected |
|---|---|
| Death at the default share | One DeathDrop row for all carried cash, and one pickup holding exactly that amount. Bank is unchanged. |
| Death at a set percentage (for example 25%) | The dropped amount is the rounded share and the rest stays carried. At 0%, no row and no pickup. |
| Death with 0 cash | No row and no pickup. |
| Bank never dropped | With bank > 0 and cash = 0, nothing drops. With both, only cash moves. |
| Pickup credited exactly once | The host claims the drop before writing the Pickup row (Reference = drop id). A second Use by the same player gives nothing. A replayed Pickup row with the same Reference is `Repeated`. |
| Two players race for the same pickup | Exactly one Pickup row is written, and the other player gets a reason. The sum over both players equals the drop. The claim is atomic on the host (source contract: claim, then post, then destroy). |
| The Pickup write fails after the claim | The drop is not lost: it is released for another claim, or credited on recovery. Never both. |
| The DeathDrop write throws after it may have committed | The unpublished drop is destroyed: that cash may be lost, never duplicated. This is documented as accepted (Banking 882c8ae, Banking.md "If storage fails mid-write"), and pinned by the BankingDied order in `BankingChecks.HostOrder`. |
| Despawn after the configured time | The pickup is removed, and its cash goes where Banking documents. Nobody is credited after the despawn. A pickup claimed at the same moment is credited once or not at all. |
| Merge of drops close together | The merged pickup's amount is the sum. Each source drop is consumed once, and a later claim on a merged-away drop is refused. |
| The dropper picks up their own cash | Allowed or refused as configured, and credited once at most. |

## 7. Activity and HUD

| Check | Expected |
|---|---|
| `RecentActivity` | Newest first, at most `count` rows, only the caller's own account. Every row version maps to a kind. A transfer leg shows the counterparty. Rows without a time show 0. |
| Wallet push | `LocalHudEconomy.Wallet` stays bank. Cash is pushed separately after every cash row. |

## Seams needed

- **From Server:** `Profiles : IBankLedger` on `TestJournal`. The v5 row and the cash transfer intent must be reachable from Gameplay, the same way existing rows are.
- **From Banking:**
  - pure rule functions (fee, daily-limit window, range check, drop share, merge) callable without the scene;
  - a claim method on the drop that the test can call twice;
  - reason-code constants for every refusal.
- **From Settings:** `RpSettings.Bank.Server.cs` already compiles in Gameplay (626288d).

## Manual and rendered checks

These are in [UI-Matrix.md](UI-Matrix.md) (the ATM screen, and HUD cash and bank) and in [LocalRun-Checklist.md](LocalRun-Checklist.md), rows 47–53.
