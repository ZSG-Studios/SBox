# Property payment intents

The server can record agreed terms for later reconciliation. An intent alone never reserves funds, moves money, grants rights or authorizes a title change. There is no startup hook, command or sale. Keep sales disabled until a coordinator can durably reserve and settle funds, recover both sides and enforce access during recovery.

## Exact identity

Use one server-issued, nonempty transaction GUID for the entire attempt. Store these immutable values together before any commercial effects. Compare strings ordinally. Reject noncanonical input instead of repairing it during replay.

| Intent field | Trusted source and constraint | Historical title receipt |
| --- | --- | --- |
| TransactionId | Fresh GUID retained across retries | TransactionId |
| Buyer | Positive account ID from the current authenticated session | Buyer |
| MapId | Canonical map package or decimal Workshop ID | Key.MapId |
| GroupId | Exact lowercase namespaced group on that map | Key.GroupId |
| VacantRevision | Observed vacant, non-world title revision from 1 through Int64.MaxValue − 1 | VacantRevision, one below the acquisition revision |
| Price | Positive Int32 agreed from the approved server quote | Absent. Compare against the intent and future funds record |

To reconcile, reconstruct the [title request](../Property/README.md) from the first five fields and query `AcquisitionStatus`. A matching GUID alone is insufficient. A changed price conflicts even when the title matches. Current prices, display names, door instances and subsequent owners cannot reconstruct historical terms. Preserve entries for unavailable maps and removed groups. Different GUIDs are different attempts, even for the same vacancy. The intent journal provides no mutual exclusion between buyers.

## Required future coordination

1. Before enabling requests, recover and reconcile the complete installation under one writer. Block unresolved accounts and affected titles from spending, use and further sales. Verify storage continuity before trusting an empty result.
2. Recheck the connected buyer, exact door and group binding, live quote, enabled modules, balance and current ownership cap. Reserve the observed vacancy through the existing title reservation. Dispose that handle on every exit. Persist the exact intent and durably associate its GUID with the pending attempt before reporting progress.
3. A future funds ledger must place an idempotent durable hold for those exact terms before the title write. It must prevent competing spends and survive disconnect. The current profiles have no such operation. Never substitute a transfer, purchase or in-memory balance check.
4. Revalidate the reservation, active session, current limit and approval immediately before title commit. Pass the same five-field request to the existing acquisition operation. A changed quote requires ending the old attempt safely and obtaining fresh consent. Never rewrite an intent.
5. After a matching historical acquisition, settle the matching hold exactly once. Release access and acknowledge completion only after both durable outcomes reconcile. Persist terminal outcomes for recovery. Replaying a settled purchase cannot restore ownership subsequently transferred away.

## Offline funds model

`PropertyIntentFunds.Server.cs` implements an immutable calculation for simulations. It has no storage, callbacks, account sessions, title writes or gameplay entry points. Nothing in this model establishes that a real hold exists. Never pass simulated outcomes to a live recovery coordinator.

### Inputs and state

Call `PropertyIntentFunds.Start(opening, priorPostings)` at a trusted point before any property funding. Supply one valid `AccountPosition` per participating account and the complete distinct set of prior nonempty posting IDs. Include a shared transfer ID once. Invalid positions, duplicate accounts, duplicate or empty posting IDs and missing last receipts on advanced positions return null. The model copies these inputs. It cannot prove their completeness or import existing holds from balances. Never restart a simulation halfway through using only the latest balances.

`Balance(account)` returns null for an unknown account. Otherwise the position contains the posted balance, last receipt and sequence. `Reserved` totals active holds and `Holds` counts them. `Spendable` equals posted minus reserved. `Lookup(transactionId)` returns the latest simulated funds evidence or a missing result within this model.

### Proposing a transition

Call `Transition(expected, terms, intent, title, phase, posting, out next, cancellationFinal)`. Use the original six terms, verified intent and historical title evidence for the same GUID, and a stable nonempty posting ID for this phase. The model obtains funds evidence from its own state and calls the single-transaction classifier. A new phase requires the exact current account position. A retry can use the original position because an exact prior outcome is checked before advancing the sequence.

| Phase | Required decision and conditions | Effect |
| --- | --- | --- |
| Held | PendingHold and sufficient spendable funds | Reserve the full price. Posted balance stays fixed. |
| Settled | PendingSettlement with the exact historical receipt | Remove the hold and reduce posted balance by its price once. |
| Cancelled | PendingTitle or PendingHold with `cancellationFinal` explicitly true | Release any hold and retain a terminal cancellation. Posted balance stays fixed, including abandonment before a hold. |

The caller must establish actual reservation, trusted price, authority, exclusion and cancellation finality. The model cannot infer them from a disconnected player, timeout or missing receipt. Do not use a current owner as historical acquisition evidence.

| Result | Meaning |
| --- | --- |
| Applied | `next` is a new state, advancing the buyer's sequence once. |
| Repeated | The exact transaction, phase and original posting already exist. Use `next.Lookup(id)` for the latest outcome, including a terminal outcome after an old hold retry. |
| Unavailable | Required evidence was unavailable. Recollect the complete set. |
| Conflict | Evidence contradicts the requested terms, is orphaned, reuses an identity or attempts an incompatible terminal outcome. |
| Rejected | Invalid inputs, stale position for new work, missing prerequisites, insufficient spendable funds or insufficient sequence capacity. |

Only Applied creates a successor. All other results return the original state by reference. A new posting cannot replace an accepted phase's posting. A cancelled attempt that never held funds has no hold posting to retry. Use a separate ID for each new phase. Do not reuse transaction IDs as posting IDs, even across accounts.

### Competing postings

`Purchase(expected, price, receipt)` models the debit only. Product approval, stock and inventory remain outside its scope. `Credit(expected, amount, receipt)` checks incoming posted capacity. `TransferTo(sender, recipient, amount, receipt)` checks both current positions, then uses `Transfer.Plan` to advance both sides together. These methods return a new state or null on refusal. Require positive amounts and fresh posting IDs. Check credits against the posted Int32 ceiling even when a hold lowers spendable funds.

After each operation, the account sequence plus outstanding hold count must fit within Int32.MaxValue − 1. The opening row consumes one collection slot. This reserves a terminal posting for every hold, including on both sides of a competing transfer. A future writer must also enforce its actual storage limits.

Always evaluate the second request against the first accepted successor. Two successors independently computed from the same starting state are alternative histories. Never merge them. Copying the account and receipt indexes per successor is intended for small offline cases. A future production writer needs exclusive access, complete history validation and the recovery blocks described below.

### Offline QA matrix

Link the new file with the existing intent, reconciliation and transfer types in an isolated fixture. Keep the original state for comparison after every case.

- Start at 500 and hold 300. Expect 500 posted and 200 spendable. Try a purchase and a transfer of 201 separately. Both must fail. Reverse the order and expect a successful 201 debit to prevent the hold. Try 200 exactly, then settle or cancel on separate branches. Expect zero or 300 posted respectively. Verify the recipient receives exactly one transfer credit.
- Add a second hold for 200. Refuse another unit. Settle the first and keep the second reserved. Cancel the second and verify no new money appears.
- Replay each phase with its original posting, then change the posting or one term. Retry a hold after settlement. Expect the original terminal result and no extra debit. Reuse an unrelated credit or transfer receipt on another account and expect refusal.
- Try missing, mismatched and unavailable acquisition evidence, release without finality, cancellation after acquisition and settlement after cancellation. No successor may be applied. Test abandonment before holding as a separate terminal path.
- At Int32.MaxValue posted, reserve the full balance and reject a one-unit incoming transfer or credit. At sequence Int32.MaxValue − 3, accept one hold and reject competing postings that consume the final reserved slot. Settlement and cancellation must each still fit on separate branches.

## What the existing journals establish

`ProfileJournal.Replay` merges local rows and paired transfer legs at each account’s logical sequence. The opening position is sequence zero with an empty receipt. A v1 credit or v2 purchase takes one local slot. A transfer takes one slot on each participant and has no separate local file at either slot. A gap in local filenames can therefore be legitimate. Require continuity **after** merging. Verify each local row’s account, sequence, amount, resulting balance and receipt against the preceding position. A local file and a transfer leg at the same sequence conflict.

`TransferJournal.Replay` validates contiguous zero-based file indices against the index inside each intent. `Transfer.Valid` recomputes the pair. `TransferHistory` keeps this order, the receipt set and both leg positions. Preserve this relative order even for disjoint pairs. An acquisition receipt, a property intent sequence and a profile posting are separate identities. Their sequence numbers cannot order events in different journals.

### Minimum evidence for ordering

1. Verify one installation and recovery boundary with complete source inventories and independent counts. Include all accounts, offline peers, original openings, trusted closing positions and all changes through the same cut. A verified empty collection differs from an unavailable source. A directory listing alone cannot rule out a lost suffix.
2. Validate every source operation under its own rules. Preserve exact before and after account positions, including balances and posting receipts. Require a unique posting identity across the exported history, except the two sides of the same transfer. Local per-account duplicate checks alone cannot establish uniqueness across unrelated accounts. Preserve the transaction GUID separately from the posting receipt for each property phase.
3. For each transfer, retain the original journal index and complete validated pair with opposite amounts, both account identities and both transitions. Cross-check against both account histories. Reject missing participants, conflicting leg positions, repeated IDs and local rows taking a transfer’s identity. Do not invent a balancing leg.
4. To verify the actual cross-account order, obtain independent evidence of the original ordering of otherwise unconstrained operations. For the ordered verifier this means a complete, independently attested sequence of posting receipts with one occurrence per pair, bound to the same source histories and trusted endpoints. Check every dependency against it. A list derived from the candidate being checked is circular evidence.

Current sources provide local order and the transfer subsequence. File timestamps, GUID sorting, directory traversal, cached dictionary order and unrelated journal counters cannot establish the remaining order. Without independent evidence, use the compatibility analysis only. Never backfill a sequence, rewrite old receipts or promote an inferred order into a trusted manifest.

## Offline order compatibility

`PropertyOrderPlan.Build(accounts, postings, transfers)` in `PropertyIntentOrder.Server.cs` answers whether the supplied dependencies admit an ordering of posting receipts. It never reads or changes storage. Use three complete, independently counted `PropertyRecoverySnapshot<T>` inputs under one nonempty collection boundary.

| Snapshot element | Required projection |
| --- | --- |
| `PropertyReplayAccount` | One distinct account with its valid sequence-zero opening and verified closing position. Include idle accounts and every transfer participant. |
| `PropertyOrderPosting` | One transition per account slot after opening. Preserve exact Before and After positions. Mark both sides of each transfer with IsTransfer. Project a local operation once and a transfer twice. |
| `PropertyOrderTransfer` | One validated Transfer pair at its original zero-based Index. Include the complete transfer history, even for disjoint accounts. |

An adapter must validate the underlying operation first. The planner checks position continuity and paired transfer arithmetic. It cannot verify a local credit, purchase entitlement, hold or settlement from position data alone. It does not infer an unreported account or a missing suffix when the supplied counts and endpoints also omit it.

The planner groups the two exact legs under one transfer receipt. It links each account’s consecutive receipts and links consecutive transfers by journal index. The same dependency can appear on both accounts and in the transfer journal. It counts once. Each step chooses the smallest ready GUID in .NET order for a reproducible candidate. The first choice between two or more ready events establishes ambiguity if the graph can finish. A cycle anywhere rejects the whole plan, including any independent prefix.

| Status | Interpretation |
| --- | --- |
| Unavailable | A collection is unavailable or boundaries differ. No candidate. |
| Rejected | Invalid positions, duplicate accounts or posting identities, sequence gaps, transfer index gaps, missing or conflicting legs, or cyclic dependencies. No candidate. |
| Unique | Exactly one order satisfies the supplied constraints. A verified empty history has one empty order. |
| Ambiguous | At least two orders satisfy the supplied constraints. Candidate shows one reproducible possibility. |

For example, A receives credit X, then pays B in transfer T, then B purchases Y. The only compatible order is X, T, Y. Add a credit Z on unrelated C and there are four possible insertion points. The planner still respects the recorded order between T and any later indexed transfer, even if that transfer involves only C and D.

Use `plan.Compatible(postingOrder)` to check an independently supplied snapshot of receipt GUIDs from that boundary. It requires every operation exactly once, one occurrence per transfer and every dependency in order. On an ambiguous plan, a compatible order may differ from Candidate. An unavailable or rejected plan accepts no order.

**Neither Unique nor Ambiguous proves the actual global sequence.** Both describe only the supplied constraints. Even a compatible externally supplied order needs trustworthy provenance before use with `PropertyFundsReplay.Verify`. Never use Candidate as its own independent evidence. No plan authorizes spending, establishes a durable hold or changes a title.

### Ordering checks for QA

- Shuffle the three input collections without changing account sequences or transfer indices. Expect the same classification and candidate. For an ambiguous case, test two different valid orders and one that moves a debit ahead of its prerequisite.
- Remove either transfer leg, mark it local, change one position, duplicate an index, skip a local slot or reuse a local receipt across accounts. Reject each entire plan. A transfer between two independently active accounts must appear once in Candidate.
- Give two accounts opposing dependencies on the same two transfers. Also reverse the original transfer indices against a shared account’s sequence. Reject both cycles even with an independent valid prefix.
- Check a verified empty collection against a missing or mixed-boundary collection. For small complete fixtures, enumerate permutations and keep only those preserving all account subsequences and the transfer subsequence. Compare the count and membership with the plan.

## Ordered offline replay

`PropertyIntentReplay.Server.cs` verifies one supplied history using the immutable model above. It does no storage I/O. It defines no file format, upgrade, account import, purchase command or live funds authority. Existing profile, transfer, intent and title bytes stay unchanged.

### Required inputs

Use `PropertyFundsReplay.Verify(accounts, steps, postingOrder, expectedTransactions)`. Capture all three collections through `PropertyRecoverySnapshot<T>.Capture` under the same fresh INT-31 boundary ID with independently verified counts.

| Argument | Contract |
| --- | --- |
| accounts | One `PropertyReplayAccount` per account, including offline participants. Supply independently verified Opening and Closing positions for the same account. Begin at sequence zero with an empty receipt and no prior holds. Include accounts with no activity. |
| steps | One `PropertyReplayStep` per operation after opening. Supply contiguous one-based Order values in original order. Each step has a typed `PropertyPosting`. |
| postingOrder | An independent ordered list of posting GUIDs, one per step. Count a paired transfer once. Exclude opening positions and agreement GUIDs. |
| expectedTransactions | The independently verified number of distinct property agreements with a funds phase. Count a hold and its settlement once. Include cancellation without a prior hold. Exclude ordinary postings and intents that never reached a funds phase. |

The existing profile and transfer histories establish per-account positions and paired transfers. They do not establish a unique global order across unrelated accounts or provide property funds records. An offline fixture must supply the trusted order and endpoints independently. Sorting files, renumbering an export or deriving the expected list from the steps under test defeats this check. The verifier cannot authenticate a consistently rewritten fixture. Do not infer a production recovery order or a verified empty funds ledger from these inputs.

### Operation checks

- `Credit` and `Purchase` replay a positive credit or purchase debit. Validate the source product grant and inventory independently before using the financial projection. Replay cannot create an entitlement.
- `Pair` uses the complete existing `Transfer`. Verify both original positions, opposite amounts, shared receipt, affordability, recipient headroom and both resulting positions together. Never replay one side separately.
- `Phase` uses the original terms and **evidence at that step**. A hold needs an exact intent and verified absent title receipt. Settlement needs the matching historical acquisition. Release or abandonment uses Cancelled with verified absence and explicit final cancellation. Set the finality flag only on cancellation. Do not substitute today's owner or a later acquisition for an earlier observation.
- Every new posting must advance exactly from its modeled position to the supplied result, including account, sequence, posted balance and receipt. Repeated requests are safe in the transition model, but any second occurrence in the history invalidates replay. Every declared closing position must match.

### Using a verified result with INT-31

Verification returns null on invalid or incomplete input. There is no partial balance or funds export. A successful result provides `Balance(account)` and a detached `Capture(boundary.Id)` with one latest Held, Settled or Cancelled receipt per agreement, ordered by GUID. Capturing under another ID returns unavailable evidence. Use this example only in offline simulations with a paused installation fixture.

```csharp
// Capture accounts, steps and postingOrder using this boundary.Id.
var replay = PropertyFundsReplay.Verify( accounts, steps, postingOrder, expectedTransactions );
var funds = replay?.Capture( boundary.Id ) ?? default;
var plan = boundary.Assess( funds );
if ( plan.BlocksAll || !boundary.IsCurrent ) return;
// Inspect plan.BlockedAccounts and plan.BlockedKeys before any dependent simulation.
```

INT-31 checks intent and title generations. The caller remains responsible for the funds source generation, independent counts, continuity and exclusion across collection and assessment. A captured copy cannot detect subsequent external changes. Discard every result after a source changes or collection throws. Never retain a previous successful plan as a fallback.

### Interrupted replay matrix

| Interruption or change | Expected result |
| --- | --- |
| Empty verified accounts, steps and order with zero transactions | Present empty evidence. Omitting any source instead makes replay unavailable. |
| Collection throws after the final yielded item, a step is missing, or the closing position includes an omitted suffix | Discard the attempt. Do not publish an earlier valid prefix. |
| Swap unrelated postings and renumber their ordinals | The independent receipt order rejects the swap. Also reject gaps, repeated ordinals and reused receipts. |
| Change a before position, an after balance, a transfer leg or the agreed price between phases | Reject the entire history. Neither party receives a partial outcome. |
| Verified boundary after hold, before acquisition | Export Held. Exact intent with no title is PendingTitle. |
| Verified boundary after acquisition, before settlement | Export Held. Matching historical acquisition is PendingSettlement even after a later transfer. |
| Settlement or cancellation acknowledged late | A single complete posting yields the terminal receipt. Reject a duplicate posting. Never release against a matching acquisition. |
| Wrong boundary, unavailable source, title replay or intent append during assessment | Block globally and repeat collection under a fresh boundary. |

For a mixed fixture, open A at 500 and B at zero. A holds 300 and sends B 150. B holds 75. A purchases for 50. Credit B 20, settle A, release B’s 75 and place a new B hold for 25. Expect eight steps and three funds receipts. A closes at zero. B closes at 170 posted and 145 spendable. With only A’s historical acquisition, the plan blocks B and the final pending key. Replay and assessment must leave all journal bytes unchanged.

## Proposed funds integration for ProfileJournal

This is a design for review. No funds writer, new row format, migration or player sale is enabled. The proposed authority is the buyer's existing ordered account history. Keep each funds transition and its financial effect in one immutable account operation. A separate independently written balance and hold file would leave an interruption window between the two.

### Current constraints

`ProfileJournal.Validate` accepts v1 opening balances and credits and v2 debits that grant one product. `Save` handles credits. `TryPurchase` changes inventory. Neither can express a property hold, settlement or release. `TransferJournal` records one pair consuming one logical position in each account. Its debit and credit must stay paired. Do not manufacture a product, recipient, reward or zero-delta transfer to represent property funds.

`AccountPosition` carries account, sequence, balance and last receipt. Preserve that meaning for historical transfers. Keep the recorded balance as the posted balance. Derive spendable money as posted balance minus the sum of active holds. Use checked integer arithmetic, reject negative spendable money and verify the entire set of obligations at each replay step. Never add a release to posted balance.

### Transition rules requiring approval

Bind every transition to the original transaction GUID, buyer, map, group, vacant revision and agreed price. Track the previous funds state and exact prior account position. The stable transaction GUID identifies the agreement across phases. Each new account operation needs its own nonempty, unique posting receipt because the existing account index rejects repeated receipts. Reserve those identities against collisions with transfer and profile receipts. Keep an authoritative transaction index across accounts so the same GUID cannot fund two buyers.

| Recovered state and request | Required evidence | Effect on posted balance and hold |
| --- | --- | --- |
| No funds record, request hold | Exact intent, verified absence of title receipt, exclusive reservation, current approval, live buyer and enough spendable money | Keep balance unchanged. Reserve the full agreed price once. |
| Held, request settlement | Exact matching historical acquisition and held terms | Subtract the price once and remove that hold in the same operation. Spendable money stays unchanged. |
| Held, request release | Confirmed absence of acquisition under exclusive control, no in-flight title write and a final cancellation decision | Keep balance unchanged. Remove that hold once and retain a terminal Cancelled outcome. |
| No hold, abandon an intent | Proven absence of both acquisition and funding under the same safeguards | Require a durable terminal cancellation before unblocking. No money moves. |
| Settled or Cancelled, repeat request | Same transaction and exact terms | Return the existing terminal outcome. A request for the opposite outcome conflicts. Never reopen the hold. |

A repeated hold while Held returns the existing reservation. A stale hold request after settlement or cancellation returns the terminal outcome. A changed identity, price or posting linked to another transition must stop recovery. Neither settlement nor release requires a connected buyer. A subsequent title transfer leaves the original settlement obligation intact. A timeout, disconnect, price change or title lookup failure alone cannot authorize release.

### Writer and replay requirements

1. Route future operations through `Profiles` under its exclusive writer guard and `ProfileJournal` under its existing reentry guard. Keep the coordinator's cross-journal exclusion across validation and the dependent commit. Prevent callbacks from spending, resolving the same attempt twice or reviving a detached session. Rebuild a stale profile from storage before considering any new request.
2. Check for an existing exact outcome before allocating a receipt. For a new transition, require the current account position and recovered hold state. Advance exactly one logical sequence even when posted balance is unchanged. Reserve enough remaining sequence and collection capacity to finish every active hold, including the candidate. Apply that headroom check to all intervening credits, purchases and both transfer legs. Reject new work before exhaustion can strand settlement.
3. Gate all outgoing spends, including `Purchase.CanBuy`, `ProfileJournal.TryPurchase`, `Profiles.TryTransfer`, transfer append, other holds and future debit paths. Recheck spendable money at the durable writer after reloading linked accounts. UI quotes never reserve money. During recovery, enforce the stronger plan blocks even when some money appears available. Only the coordinator may advance the matching recovery operation through a block.
4. Extend ordered replay to reconstruct held totals and terminal outcomes alongside balances, receipts and holdings. Preserve exact sequence interleaving with transfer legs. Check each historical debit against the spendable amount **at its position**, including `ProfileJournal.Apply` when advancing a cached transfer cursor. Incoming transfers and credits must still fit the posted integer balance. Validate both linked histories before accepting a transfer. Preserve existing product holdings on every funds transition.
5. Require create-only append, flush, close and exact readback before publishing. On ambiguity invalidate affected indexes, plans and session snapshots. Block dependent access, replay the complete histories, and query the original transaction before retrying. A complete write with a lost response survives. A partial row stops recovery. Publish updated state only to the still-current session, never to a disconnected lease or an observer.
6. Recover **all** account histories before constructing funds evidence, including offline buyers and linked peers. The current bounded account cache and on-demand login replay cannot establish completeness. Fold verified transitions into one latest receipt per transaction and independently count distinct transactions during replay. Export under the same checked boundary as intents and titles. Never treat a missing adapter as a verified empty source.

For example, a posted balance of 500 with 300 held leaves 200 spendable. A competing 201 debit must fail. If a permitted 200 debit wins, the remaining posted balance is 300 with zero spendable. Settlement then leaves zero posted. Alternatively, proven cancellation leaves 300 posted and spendable. A repeated terminal request changes neither result. Test the reverse order too. If a 201 debit posts first, the 300 hold fails.

### Compatibility and rollback gates

- Obtain separate approval for a versioned representation and compatibility plan before implementing any writes. Keep every prior credit, purchase, paired transfer, property intent and title byte readable without rewriting. Require readers to reject unknown operations and malformed or duplicate phases. A legacy reader can reject an unfamiliar version or ignore extra fields on a known version. Never hide a hold in optional fields of a legacy row.
- Fence incompatible binaries and old writers **before** the first new operation. Stage a complete backup and rehearse recovery on a separate installation. Before new writes, rollback may return to the verified original installation. After any new write, stop writers and retain a compatible reader until all later activity is reconciled. An older executable, a partial restore or deleting hold rows can expose reserved money. Any downgrade or conversion needs an independently approved offline procedure.
- Treat business cancellation, storage rollback and refunds as separate operations. Never undo a settled charge by releasing an old hold. A commercial reversal would need a separately authorized compensating transaction and title policy. Keep sales closed until the coordinator verifies the release gates.

### Funds acceptance cases for QA

Run competing purchase, transfer, hold and reward sequences in both orders. Include exact balance, overflow, final sequence capacity, stale profile positions and linked peers with a reused receipt. Compare warm replay, cold restart and a consistent restored backup for posted and spendable balances, active holds, inventory, terminal receipts and both sides of every transfer. Interrupt before creation, during write and after readback at each phase, including between title acquisition and settlement. Exercise repeated cancellation, disconnect, transfer to a later owner, mixed-version readers and a skipped or corrupt transition. Record equivalent before/after reads and latency before approving storage changes.

## Read-only decision contract

Call `PropertyIntentReconciliation.Decide(transactionId, intent, title, funds, originalTerms)` on the server. It returns one `PropertyPaymentDecision` for one nonempty transaction GUID. It reads only its arguments. It does not recover journals, authorize a retry, change ownership or move money.

Collect all three lookups at one verified recovery boundary under exclusive control. If any source changes while collecting evidence, discard the set. Use the [whole-installation recovery plan](#whole-installation-recovery-plan) to include orphaned acquisitions and funds records outside the intent index.

For each `PropertyEvidence<T>`, use `default` for unavailable evidence, `Missing(id)` for a verified absence, `Conflict(id)` for contradictory evidence or `Found(id, value)` for one verified result. Even a missing result must carry the requested GUID. A timeout, stale snapshot, incomplete recovery, missing mount or absent funds implementation is **unavailable**. Never infer absence from one of those conditions.

| Input | Evidence to supply |
| --- | --- |
| `intent` | The recovered `PropertyIntent`. An exact `AlreadyRecorded` lookup can confirm the original terms. A proposed quote alone proves nothing. |
| `title` | A `PropertyTitleReceipt` with the five identity fields. Use `PropertyTitleReceipt.From(terms)` only after the matching historical request returns `AlreadyCommitted`. Map a verified missing receipt to missing and a conflicting or rejected request to conflict. A current owner lookup cannot substitute for receipt history. |
| `funds` | A future `PropertyFundsReceipt` containing all six immutable terms and one durable state. `Held` means funds remain reserved. `Settled` means the charge posted once. `Cancelled` means terminal cancellation with no outstanding hold or charge. A cancellation request, disconnect or expired reservation proves none of these. |
| `originalTerms` | Supply the complete original agreement on every retry. For recovery without a request, omit this argument. The classifier compares the recovered intent and funds directly and can identify an unpriced orphan title. |

An unavailable source takes precedence and yields `Unavailable`. With all sources available, explicit conflicts, different lookup IDs, invalid fields, unknown funds states and any mismatch in overlapping terms yield `Conflict`. A cancelled payment with an acquisition receipt also conflicts. The table covers the remaining combinations and repeats that cancellation rule for clarity.

| Intent | Historical acquisition | Funds missing | Held | Settled | Cancelled |
| --- | --- | --- | --- | --- | --- |
| Missing | Missing | Missing | Orphaned | Orphaned | Orphaned |
| Missing | Found | Orphaned | Orphaned | Orphaned | Conflict |
| Found | Missing | PendingHold | PendingTitle | Orphaned | Cancelled |
| Found | Found | Orphaned | PendingSettlement | Settled | Conflict |

## Whole-installation recovery plan

`PropertyRecoveryPlan.Build(intents, titles, funds)` is a server-only, read-only calculation in `PropertyIntentRecovery.Server.cs`. It indexes every transaction in the three snapshots, including title-only and funds-only IDs, then calls the single-transaction classifier for each ID. It performs no storage reads or writes. No gameplay path consumes a plan yet.

### Storage adapter contract

1. Stop concurrent mutations and invalidate any previous plan. Verify the installation, mounts, backup manifest and continuity of all three histories. Recover all sources under the same exclusive boundary. Assign one fresh nonempty GUID to this collection attempt, separate from the transaction IDs. Never reuse the token after a restore, retry or source change.
2. Obtain an independent count of the logical records that each recovered source must export. Stream the complete rows for each source once into `PropertyRecoverySnapshot<T>.Capture(boundary, expectedCount, source)`. Capture detaches the rows. Do not derive the expected count from a filtered export. Equal counts and matching tokens alone cannot establish storage authenticity, prevent rollback or detect a same-size substitution.
3. Pass all three snapshots to `Build`. A null source, invalid token, negative count or length mismatch produces an unavailable snapshot. A throwing enumeration propagates the error without returning partial data. On exceptions discard all results and keep every dependent operation paused. Only a verified empty ledger may supply zero rows with count zero.
4. Recheck the exclusive boundary before using a result. Discard it if any source changed or became uncertain. Never combine a fresh source with a cached one or fall back to an older clear result. Keep the evidence and plan private to trusted host code.

| Source | Required logical export |
| --- | --- |
| Intent | Use the existing writer’s `Capture(boundary, generation)` for every original `PropertyIntent`, including abandoned attempts and absent maps. See the generation checks below. |
| Title | One `PropertyTitleReceipt` per historical commercial acquisition, including transferred and subsequently sold titles. Export the transaction ID, original buyer, canonical map and group and preceding vacant revision. Exclude provisioning, grants and ordinary transfers. Per-ID lookup and current owners cannot enumerate orphan acquisitions. |
| Funds | One `PropertyFundsReceipt` per transaction with its full original terms and latest durable state. The funds adapter must validate transitions and terminal uniqueness during replay. Never collapse contradictory records by taking whichever row appears last. |

PROP-51 supplies the [complete historical acquisition export](../Property/README.md) through `PropertyJournal.CaptureAcquisitions`. INT-31 retains the title generation and maps the detached list using its independent logical count. It checks both journal generations before and after collection. Real durable funds and verified storage continuity remain prerequisites for live assessment. Without them, treat recovery as unavailable.

### Intent writer generation

Use the **same** `PropertyIntentJournal` instance that owns recovery and appends. Run on its single host game thread. Before collecting any sources, retain `writer.CurrentGeneration`. A null token blocks the attempt. Supply the common boundary GUID separately. The token identifies this writer's published state, while the boundary identifies the whole collection attempt.

```csharp
var generation = writer.CurrentGeneration;
var intents = writer.Capture( boundary, generation );
// Collect the other verified exports under the same exclusive boundary.
var plan = PropertyRecoveryPlan.Build( intents, titles, funds );
if ( plan.BlocksAll || plan.Boundary != boundary || !writer.IsCurrent( generation ) )
    return; // Keep dependent operations paused and discard this plan.
```

The coordinator must also recheck both other sources and the collection boundary before consuming the plan. Keep exclusivity through that check. Apply account and key blocks even on a valid plan. A detached copy is never a continuing guarantee of freshness.

- `generation.LogicalCount` comes from the validated sequence prefix. Version 1 has exactly one distinct transaction per row. Capture compares that count with the transaction index and the actual export length. The legacy `Snapshot()` array alone lacks an independent count and freshness check.
- Empty verified history returns a present zero-length list. A cold, busy, failed or inconsistent writer, an empty boundary, or a null, stale or foreign generation returns the default unavailable snapshot. Never replace that result with an empty list.
- Every successful recovery issues a new token, even for identical bytes. A newly acknowledged append also replaces the token. Invalid requests, exact retries and changed-term refusals leave an unchanged generation current after the operation. A storage exception invalidates it until full recovery.
- An old detached list stays readable after an append. Discard it if `IsCurrent` fails. Never persist the token, manufacture one from a count, or reuse it after replacing a writer. This in-memory check cannot detect an external edit, a mount swap or a cold rollback. It does not replace replay, independent backup validation or the common boundary.

### Interpreting the plan

| Status | Effect |
| --- | --- |
| `Unavailable` | At least one snapshot is unavailable or boundaries differ. Pause all dependent operations. |
| `Rejected` | Evidence is invalid or contradictory. Pause all dependent operations and investigate the complete source set. |
| `Blocked` | At least one pending or orphaned transaction remains. Block spending by each affected buyer and commercial use of each affected map/group pair, including when the current owner has changed. |
| `Clear` | All three verified exports are empty or every ID is settled or cancelled. Normal authorization and current title checks still apply. |

Use `BlocksAccount(account)` and `BlocksKey(new PropertyRecoveryKey(map, group))` together. Either match blocks the affected operation. For both global failures, `BlocksAll` is true, the boundary is empty and no partial decisions or block lists are published. Empty lists on a failed plan never imply clearance.

A complete plan retains its boundary. Entries follow .NET GUID order. Blocked account IDs are unique and ascending. Keys are unique and ordered by ordinal map ID then ordinal group ID. PendingHold, PendingTitle, PendingSettlement and Orphaned contribute blocks. Settled and Cancelled never remove a block contributed by another transaction. A historical buyer remains the account under review after a transfer.

An ID may appear in each source once. Even identical duplicates within one source reject the entire plan. A historical acquisition occupies the vacant revision and the following owner revision on its exact key. Two acquisitions cannot overlap those revisions. Independent intents may compete for the same vacancy. Their presence grants neither attempt priority.

### Recovery planner QA matrix

| Fixture | Expected result |
| --- | --- |
| Three verified empty exports, then one default snapshot | Clear, then Unavailable with both blocking queries true |
| Changed token, count too high or low, null export, interruption on the final enumeration step | No usable result. A thrown read must leave the coordinator paused |
| Intent only, title only and held funds only under three different IDs | PendingHold and two Orphaned entries. Include all three buyers and keys |
| Exact settlement and cancellation plus a pending entry for the same account | Keep that account blocked. Keep only unresolved keys blocked |
| Valid entries followed by a duplicate, changed price, cancelled acquisition or malformed identity | Rejected with no partial entries even if the bad ID sorts last |
| Same key with two acquisitions at vacancy revisions 1 and 1 or 1 and 2 | Rejected. Revisions 1 and 3 may coexist after a valid intervening sale |
| Same group on different maps, shuffled exports and a mutated source array after capture | Distinct map keys, identical plan order and unchanged captured values |
| Transferred title with outstanding original hold | PendingSettlement blocks the original buyer and that property key. Preserve the subsequent owner |

## Safe retry after interruption

- **Unavailable, Conflict or Orphaned** — Block affected operations and preserve the evidence. Reconcile against a consistent backup. Never automatically refund, assign ownership or replace the GUID.
- **Missing** — Verify continuity and the original authorization before considering the same attempt. No payment has been established.
- **PendingHold** — Only the agreement is durable. Revalidate the attempt or durably abandon it. Never execute a purchase automatically on restart.
- **PendingTitle** — A hold exists. Rule out an in-flight commit and require fresh buyer, vacancy, price, approval and capacity checks before trying the same title request. Otherwise arrange durable cancellation and release the hold once.
- **PendingSettlement** — The historical acquisition and hold match. A future coordinator can finish settlement once against the original price, even if the player disconnected or the title later transferred. Never attempt a second title handover.
- **Settled or Cancelled** — Preserve the terminal outcome. Do not post another charge, restore a former owner or reopen a cancelled attempt. Present access requires an independent current title check.

After any lost acknowledgement, recover all sources again before interpreting the result. Changing a retry from 500 to 501 conflicts even if the title receipt still matches. A newly listed price of 501 has no effect on a historical settlement for 500. Do not supply current listing data as original terms.

## Storage and recovery

Use a single `PropertyIntentStore` for all maps. Its server-only implementation lives in `Modules/Economy/Server/PropertyIntents`. It reuses the canonical map and namespaced ID validators without loading live rules. Validation establishes format only. Verify the actual quote, binding and authority at the host boundary.

- Call `Recover()` on the host game thread before use. It validates the entire directory privately before publishing anything. Any replay or storage failure throws and disables the journal. Nested requests see `Unavailable`. A nested recovery or unavailable `Snapshot()` throws.
- `Record(request)` returns `Recorded` only after create-only write, flush, close and exact readback. A valid retry checks every historical byte. An identical request returns `AlreadyRecorded` without appending. A changed valid tuple under the same ID returns `Conflict`. Malformed terms return `Invalid`. Never treat conflict as a new attempt.
- `Status(request)` compares against the last published state without disk reads. It can return `Missing`, `AlreadyRecorded`, `Conflict`, `Invalid` or `Unavailable`. Use `Snapshot()` for a detached list of all historical terms when reconciling. Neither operation verifies the mount. Do not trust a prior snapshot after a fault.
- On any write exception, retain the original terms and stop dependent work. After checking storage, call `Recover()` and query the same request. An exact completed row survives a lost acknowledgement. No row can mean failure before creation. A torn row, changed prefix or unexpected replacement of an uncertain write must remain unavailable. Preserve files for investigation. Never truncate and retry.

Each direct file in `FileSystem.Data/drn_property/intents` is one canonical UTF-8 JSON entry, starting at `0000000001.json` and increasing by one. Version 1 hashes the serialized Data object with SHA-256. Data contains Version, Sequence, Previous (empty bytes for the first row, otherwise the prior digest) and Intent. The envelope contains Data and Digest. Recovery reconstructs and compares every byte. Extra files, gaps, repeated transaction IDs, duplicate JSON keys, noncanonical representations, damaged links and unsupported versions prevent publication. The in-process prefix additionally detects shortening and replacement. Memory use grows with retained rows. The digest chain cannot authenticate a rewritten directory or detect a valid suffix removed before a cold start.

## Backup consistency

1. Stop all writers together. Capture `drn_property/intents`, `drn_property/titles`, `drn_profiles`, `drn_transfers` and any future funds and outcome records at one boundary. Keep the server version, selected configuration, catalog versions, row counts and independent file hashes with the protected backup. Record intentionally absent directories explicitly.
2. Preserve failed data separately. Restore a complete generation to an isolated installation. Verify its mount and external manifest before recovery. Missing directories may appear empty. Never mix generations or regenerate prices from today's catalog.
3. Replay all journals with compatible readers. Match every commercial title receipt to its exact intent, verify agreed prices against independent funding records and account for every unresolved attempt. Check for later activity after the backup. Keep commercial operations offline until discrepancies are resolved. Neither `rp_property_recover` nor a price reload recovers intents.

## Isolated measurements

For CORE-39, an optimized .NET 11 memory fixture recovered 1,024 intent rows, then compared the original array plus generic capture against direct generation-checked capture. Both read 1,024 rows during replay and zero more during capture. Median milliseconds per capture were 0.06369 before and 0.06170 after. Reversing run order gave 0.06440 before and 0.06276 after. Each median used nine batches of 200 after four warmup batches. These timings describe the copy only, with no claim of a live speedup.

The shipped path has zero additional reads because no startup or purchase path invokes this journal. To estimate integration cost, a temporary optimized .NET 11 harness used the actual title and intent journals on identical synthetic histories. Each distinct group had a first vacant title, one acquisition and one intent. Before measured fresh title replay plus every receipt lookup. After repeated that work and added fresh intent replay, a snapshot and every exact intent lookup. These are independent recovery calls in the harness. No production title or profile code changed.

Each cell gives **row reads / median milliseconds** across nine timed passes after three warmups, reversing operation order on alternate passes. Disk used restored temporary Windows files with normal OS caching. Times include enumeration and validation. Counts exclude directory listings. The last two columns isolate intent work.

| Acquisitions and medium | Before | After | Warm exact Record retry | Fresh intent replay and one Status |
| --- | ---: | ---: | ---: | ---: |
| 64 memory | 128 / 1.565 | 192 / 2.948 | 64 / 0.063 | 64 / 0.763 |
| 64 disk | 128 / 11.282 | 192 / 15.811 | 64 / 2.593 | 64 / 4.325 |
| 1,024 memory | 2,048 / 24.024 | 3,072 / 33.351 | 1,024 / 0.497 | 1,024 / 5.071 |
| 1,024 disk | 2,048 / 128.892 | 3,072 / 170.947 | 1,024 / 45.215 | 1,024 / 59.764 |

A separate single new append on restored disk read 65 rows in 7.708 ms and 1,025 in 47.039 ms respectively, including one readback. Restart found each new ID once. All 192 and 3,072 restored files matched the source bytes before appending. A warm retry avoids JSON decoding but still scans every row. The synchronous cost can stall gameplay. Measure real host storage and frame latency before integration. These observations establish neither power-loss durability nor live capacity.

## QA cases

- Include `PropertyIntentRecovery.Server.cs` and `PropertyIntentReconciliation.Server.cs` alongside `PropertyIntentJournal.Server.cs` and the real configuration validators for decision tests. Use `PropertyIntentStore.Server.cs` only for adapter checks. Gameplay's top-level Economy wildcard does not cover the nested folder.
- Retain a generation from one writer. Try a different writer with the same count, a same-bytes replay, an append and a lost acknowledgement. The old token must fail each time. Capture during enumeration, creation and readback must return unavailable. After recovery, verify the independent count against all original terms, including unmounted maps. Change the writer after collecting the other exports and reject the old plan even if its lists remain readable.
- Cover all 16 decision cells with and without matching original terms. Repeat the same inputs after each simulated interruption. Verify identical decisions, zero storage calls and no profile, reservation or title changes.
- Replace each source individually with unavailable, explicit conflict and a verified absence under another GUID. Check unavailable precedence. Change each identity field independently, vary only the agreed price, try a malformed title without an intent and an unknown funds state. Expect conflicts when evidence is available.
- Simulate an acquisition followed by a transfer and replay. Verify a held payment still yields PendingSettlement and a posted payment yields Settled for the original buyer. Change only the retry price and expect Conflict. Confirm the new owner keeps the title.
- Recover empty, record one valid tuple, retry after restart and compare file bytes. Change buyer, map, group, revision and price separately under that GUID. Expect conflict on every valid change and no extra row. Try noncanonical IDs, empty GUID, overflow revision and zero price. Expect invalid.
- Interrupt before creation, during creation, after flush and during readback. Expect unavailable until recovery. Verify missing, damaged and exact outcomes separately. Try recursive writes and recovery from callbacks. Verify no partial snapshot escapes.
- Recompute a valid digest chain with a duplicate transaction ID. Also test unknown versions, duplicate JSON fields, filename aliases, changed middle bytes and missing tails. Require strict rejection on replay where detectable. Demonstrate that only the independent manifest catches a valid cold rollback.
- Exercise a restored installation with a transferred title, missing map, changed price and matching historical receipt. Compare both journals by GUID and all identity fields. A second buyer must never win the same vacancy. Keep contention, cap changes, disconnect, settlement and owner-only acknowledgement as future integration gates.
