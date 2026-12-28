# Property settlement debits (CORE-117–119)

The adapter has no gameplay caller. Keep it disconnected until recovery can prove continuity across the complete profile roster, transfers, property intents, titles and funds. The internal authority is a contract between trusted server components. It cannot authenticate a settlement or determine the agreed price independently.

## Coordinator contract

1. Reconcile the exact intent, title and settlement evidence under a single writer. Match buyer, transaction ID, agreed price and the distinct settlement posting ID. Reserve both IDs across all journals. A held or cancelled transaction gets no profile debit. The funds hold advances a separate sequence. Save the buyer's exact **profile** position from before settlement, including its receipt.
2. Keep the exact block from `Profiles.TryBeginProperty` through reconciliation, including disconnects. Restore unresolved blocks with `TryRestoreProperty` before admitting players after restart. A conflict stops admission. The block binds account and transaction. Always rebuild the same request from trusted evidence.
3. Construct `PropertyDebit(AccountPosition Before, Guid TransactionId, Guid PostingId, int Price)`. Use `ProfileJournal.CheckPropertyDebit(request)` for read-only recovery. `Profiles.PostPropertyDebit(block, request)` checks the block and repeats recovery before any write. A fresh debit requires the current persisted position and any attached ready profile to match. An offline blocked account can settle. The adapter never releases the block.
4. Reconcile all journals and refresh any stale session from storage before explicit release. Never use an old receipt to rewind a newer balance.

| Result | Meaning |
| --- | --- |
| Applied | One row created and verified. The same attached profile advances one sequence, pays the price and retains job and holdings. |
| Repeated | Exact debit already exists, including after later credits or transfers. No write or profile replacement. |
| Missing | Lookup found neither identity. Require independent continuity and settlement proof before posting. |
| Rejected | Invalid request, block, authorization or prior position. |
| Conflict | A requested identity is already used inconsistently. Stop and reconcile. |
| Unavailable | Busy or unsupported store. Keep the block. |

An exception can mean a complete write with lost acknowledgement. The session adapter evicts the affected live profile and retains the exclusion. Stop mutations, restore trustworthy evidence and replay cold. Accept only the exact complete row. Investigate partial files, missing generations, conflicts or lost continuity before retry. Never mint a replacement ID or assume absence proves a write failed.

Property checks enumerate every numeric account directory, including offline accounts, then replay their histories and the shared transfer journal. Test stores must override `PropertyAccountDirectories()` with complete canonical child names. Its default disables posting. LocalStore uses nonrecursive directory enumeration. A missing directory tree or incomplete listing cannot independently prove absence. Ordinary writes guard reserved v3 IDs after roster validation. Global ID allocation and independent roster checks remain coordinator obligations.

## Format and rollout

Version 1 openings and credits and version 2 purchases retain their existing representation. No rewrite or migration. Version 3 adds a create-only profile row with the next sequence, settlement receipt, resulting balance, zero credit, positive debit, PropertyTransaction, PropertyBefore and PropertyDigest. It carries no product and grants no item. Replay requires canonical JSON and verifies the reconstructed row. PropertyDigest is Base64 of SHA-256 over the serialized PropertyDebit request. This unkeyed checksum detects accidental changes. Authenticate snapshots and track continuity separately.

Quiesce all writers and back up the complete matched data set with independent generation evidence. Upgrade every reader, recovery utility and standby before allowing a first write. Verify a restored copy including linked accounts and a full roster scan. The prior reader rejected a linked peer in the scratch v3 fixture. Once v3 exists, keep a compatible reader during rollback or restore an entire matched pre-v3 backup under maintenance and reconcile every subsequent effect before reopening. Never delete debit files, roll back one account alone or replay only one transfer leg.

## Isolated verification and QA reproduction

Use synthetic storage only. Open balances 500 and 100, purchase one product for 10 and send 5 to the peer. Block the buyer and debit 125 once. Expect 360 with one item. Retry immediately, then release, credit 7 and receive 2 from the peer. Reacquire the block for historical replay. Expect Repeated, balances 369 and 103, unchanged holdings and unchanged earlier bytes. Substitute the block, price, posting ID, prior position or another offline account's receipt. None can append.

Inject failure before create, a short write, lost readback, a throw after create and disconnect during create. Check block retention, cold restart and exact retry. Corrupt individual v3 fields, duplicate keys or add a product. Linked recovery must fail. Restore the matched backup and check both balances and the historical receipt. The scratch harness passed 56 assertions.

Separate .NET 11 Release samples used identical in-memory histories with two 500 openings. Each round credited both accounts 2 then transferred 1 from the first to the second. Each sample used a fresh journal, cold then warm LoadMany, then a blocked debit of 125, retry and cold restart on the new reader. Median milliseconds over 11 samples after three warmups per size. Read counts exclude directory listings.

| Rounds | Reads per legacy load | Prior cold / warm ms | Updated cold / warm ms | Post / retry / restart ms |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 2 | 0.008 / 0.005 | 0.016 / 0.005 | 0.043 / 0.013 / 0.037 |
| 32 | 98 | 0.426 / 0.042 | 0.680 / 0.072 | 0.134 / 0.100 / 0.662 |
| 1,024 | 3,074 | 15.789 / 1.522 | 24.515 / 2.916 | 3.232 / 3.907 / 24.177 |

Both readers used identical legacy read counts. Post, retry and restart each used one additional read. Only post wrote once. The largest restart returned 1,399 and 3,572. Updated legacy replay measured slower in this run. Separate process scheduling and synthetic directory scans limit timing comparisons. Profile real dedicated storage and large unrelated rosters before activation. No live filesystem, durability or frame budget claim.

## Interleaved follow-up (CORE-120–122)

The earlier 15.789 to 24.515 ms jump did not recur under matched scheduling. Three .NET 11 Release assemblies ran in one process with tiered compilation off. Rotate the starting assembly each round, skip five rounds and take 21 samples per reader. The table shows median elapsed milliseconds and current-thread allocated bytes for that sample. The memory store lists names with an ordinal prefix computed once per directory. Compare within this table only. The earlier harness used separate processes and different directory scanning overhead.

| Operation | Before v3 (ms / bytes) | CORE-119 (ms / bytes) | CORE-122 (ms / bytes) | Reads / writes each |
| --- | ---: | ---: | ---: | ---: |
| Cold paired | 9.578 / 5,183,248 | 9.591 / 5,265,504 | 8.939 / 4,839,104 | 3,074 / 0 |
| Warm paired | 0.632 / 477,824 | 0.612 / 477,904 | 0.603 / 477,904 | 3,074 / 0 |
| Cold 64 accounts | 5.084 / 1,647,984 | 5.118 / 1,738,176 | 4.489 / 1,298,880 | 2,112 / 0 |
| 64 salary settlements | 4.541 / 474,928 | 4.529 / 480,048 | 4.448 / 466,736 | 2,176 / 64 |

Use the same 1,024-round paired fixture above, expecting 1,524 and 3,572 before any debit. For payroll, open 64 independent accounts at 500 with 32 credits of 2 each. Load and open profiles before timing settlement. Start the schedule at zero and pay at 60 seconds with gross 101 and 1,250 basis points tax. Check each final balance is 653 after an immediate duplicate tick.

Required init properties remove constructor argument buffering for profile rows. The paired cold sample saved 426,400 bytes against CORE-119. The smaller salary timing differences varied between runs. Scratch replay restored the earlier mixed backup, regenerated identical v1/v2/v3 bytes and rejected each missing required opening field. No migration or change to rollback constraints.

### Paused debit verification

Use internal `ProfileJournal.CheckPropertyDebits(params PropertyDebit[] requests)` on the single writer during paused recovery. Supply 1–256 entries. Null, empty and oversized batches throw ArgumentException. The read-only results correspond to input order, including duplicate requests. Each valid request compares independently with persisted evidence. Invalid entries are rejected, reentry returns Unavailable and a corrupt replay throws without publishing results. Check proposed IDs against one another separately before any posting.

One call validates the full roster and transfer history once, comparing up to 256 requests per account. The bound limits comparisons per account. Roster size, storage latency and history length remain unbounded. Keep external writers and admission paused throughout reconciliation. Discard observations on any mutation, unpause or lost continuity. Every later call and every actual post independently revalidates storage. No returned object retains a write capability or a reusable journal snapshot.

For 64 synthetic profiles with 32 credits and one completed property debit each, alternate 64 single lookups and one batch on the same warm journal. After two warmups per method, 11 samples gave medians of 223.437 ms and 47,230,976 allocated bytes for singles versus 3.367 ms and 741,312 bytes for the batch. Reads fell from 139,264 to 2,176 with zero writes. All results were Repeated. Additional checks verified Missing then Repeated across an intervening post, a pre-fix unrelated receipt causing Conflict, rejection of a changed row and nested mutation refusal. This remains an isolated storage simulation. Validate real directory coverage, storage latency and recovery pauses on a dedicated host before integration.

## Cross-account reservations (CORE-129–131)

A v3 row reserves its transaction ID and settlement posting ID across the profile writer. Later credit receipts (including salary), purchase receipts and paired transfer receipts cannot reuse either ID, even on an offline buyer's unrelated peer. Save throws InvalidOperationException on collision. TryPurchase returns null and TryAppend returns false. No row is created. An exact property retry still uses full debit recovery.

The writer accumulates both IDs as it validates or publishes v3 rows. Reservations survive the 256-account cache clearing and consume memory proportional to distinct property IDs. A completed full roster replay establishes coverage. If no such replay has occurred, the first nonempty ordinary receipt on a roster-capable store triggers one, even on a legacy-only directory. A failed sweep or uncertain v3 append requires another complete scan before ordinary posting. Malformed unrelated history can therefore block that first write. The guard permits empty opening receipts. A store with no roster support is for legacy-only fixtures and cannot establish property safety.

**Recovery boundary.** Use one writer instance for a complete, append-only directory. Keep the same instance from paused recovery through subsequent writes. Independently verify roster and journal continuity, including when the settlement manifest is empty. A warm lookup cannot see files inserted behind the writer. Stop all writers before restoring or replacing a backup, then instantiate a fresh journal and repeat full reconciliation. A conservatively retained ID from a failed replay may remain blocked until that restart. Existing collisions require reconciliation and are never automatically repaired.

Intent and title journals each enforce transaction uniqueness within their own history. Funds replay reserves its supplied prior postings, transaction IDs and phase receipts. INT-64 compares each approved settled transaction and posting with the expected debit. Accounts sees the two IDs in v3 rows. A hold, cancellation or transaction that has no profile row is invisible to this index. The coordinator must still reconcile those IDs, every prior posting, the independent approved positions and the exact shared settlement identity before admission. Keep property gameplay disconnected.

### Scratch evidence

Start with 64 profiles. Account 1 buys one item for 10, sends 25 to account 2 and settles 125 from an opening of 500. Account 2 also opens at 500. Accounts 3–64 each start with 500 and receive 32 credits of 2. Account 3 sends account 4 thirty-two payments of 1. Use the same backup for each probe.

Try both reserved IDs as a credit, purchase and transfer on accounts 3/4 before and after a full recovery check. The previous implementation accepted 12 of 12, then reported Conflict or failed transfer replay. The updated writer accepted zero. Also checked a new debit, lost acknowledgement, partial create, invalid unrelated row, roster loss, cache eviction, a previously conflicting backup and a restored clean backup.

Two .NET 11 Release assemblies alternated in one process using identical synthetic in-memory files, directory enumeration, tiered compilation disabled, five warmups and 21 timed samples per implementation. Medians include validation. The unswept credit used an independent journal with account 5 loaded. Other rows follow the table order on another fresh writer.

| Operation | Prior reads | Updated reads | Prior ms | Updated ms |
| --- | ---: | ---: | ---: | ---: |
| First credit without full recovery | 67 | 2,150 | 0.075 | 6.316 |
| Cold paired restore 1/2 | 37 | 37 | 0.404 | 0.423 |
| Full debit recovery | 2,083 | 2,083 | 6.159 | 5.865 |
| Warm transfer 3 to 4 | 100 | 100 | 0.186 | 0.133 |
| Warm credit to 5 | 68 | 68 | 0.104 | 0.103 |

Each successful mutation wrote once. After the transfer of 1 and credit of 3, cold replay returned balances 340, 525, 531, 597 and 567 for accounts 1–5 and retained the buyer's item. Warm appends added no reads. Timing differences are local samples. The extra 2,083 reads on the unswept path are real work. Measure the cold pause on dedicated storage before rollout and include roster validation in paused recovery wherever possible.

## Paused startup verification (CORE-132–134)

The coordinator owns activation. This internal method performs no writes and has no startup hook.

1. Keep admission and all mutations paused. Create one LocalStore and retain that exact instance as the Profiles writer. Obtain the complete expected account list from an independently trusted checkpoint. Preserve positive 64-bit IDs. Never derive approval from the directory listing being checked. Supply an empty array only for a confirmed empty store.
2. Call `journal.TryVerifyPropertyRoster(long[] expectedAccounts)` on the idle writer. Require true. The method checks exact directory membership, distinct expected IDs, a real opening for every account, transfer endpoint coverage, replay validity and collisions involving v3 IDs. The scan temporarily tracks distinct receipt and transaction IDs. Only the writer's existing reservation and journal indexes remain afterward.
3. Complete independent continuity, settlement and unresolved-block recovery before admitting anyone. The roster establishes membership and reserves existing IDs. It cannot detect an otherwise valid truncated tail without independent evidence. Keep the writer exclusive across these checks and gameplay. Creating another instance loses the preparation. Preserve the existing full debit checks for settlement reconciliation.
4. On false or exception keep admission closed. Reentry returns false without disturbing the outer operation. Missing roster support or a membership mismatch returns false. Malformed rows, invalid directory names and storage errors can throw. Investigate and correct the underlying failure, then run the complete verification again. Use a fresh writer for any backup replacement.
5. After opting in, failed verification, failed roster recovery or an uncertain v3 write blocks mutations. Save throws, purchase returns null, transfer returns false and property posting returns Unavailable. Read-only checks can still diagnose durable outcomes. They cannot reopen a blocked writer. Keep the affected account excluded until successful explicit verification and exact independent settlement reconciliation. A verified complete debit retries as Repeated. Never assume a missing acknowledgement means no debit was written.

The method relies on the coordinator for the admission pause. Loading an existing profile remains possible during investigation. Writers that never opt in retain the lazy first-write behavior. A successful scan moves work to the pause and leaves normal affected-history checks intact.

### Local disk evidence

The same 64-profile backup described above was materialized into fresh directories for each mode. A .NET 11 Release harness used production Profiles and journals, directory enumeration, text reads, exclusive file creation and flushed streams. Tiered compilation was off. Five measured rounds rotated the order of three modes after one warmup per mode. Medians below exclude fixture creation. Cold means a new journal instance. The operating system file cache remained available.

| Step | File reads | Roster listings | Median ms |
| --- | ---: | ---: | ---: |
| Lazy first credit, account 5 already open | 2,150 | 1 | 143.814 |
| Paused verification before opening profiles | 2,083 | 1 | 152.403 |
| First credit after verification | 67 | 0 | 9.675 |
| Second credit | 68 | 0 | 10.775 |
| Transfer 3 to 4 | 100 | 0 | 10.935 |
| Transfer 4 to 3 | 101 | 0 | 12.631 |
| Explicit warm verification after four writes | 2,087 | 1 | 131.046 |
| Injected exception on read 100 | 100 attempted | 1 | 8.738 |
| Complete retry after failure | 2,083 | 1 | 135.787 |
| First credit after successful retry | 67 | 0 | 9.190 |

The two credits added 3 each. The two payments moved 1 each way. Every successful mutation wrote one file. Verification wrote none. Fresh paired replay recovered balances 340, 525, 532, 596 and 570 for accounts 1–5, the original item and account 5's latest receipt. Dedicated filesystem and frame timing remain open.

For QA, repeat with null, empty, duplicate, nonpositive, missing and extra expected IDs. Remove roster support after success, leave transfer endpoints outside the roster, introduce a historical collision and corrupt an unrelated interior row. Require closed writes through failed retries. Inject a readback failure after creating a v3 debit of 77 on account 6 at 564. Verify eviction, retained exclusion, read-only Repeated, blocked writes, successful full verification and one durable debit at 487 after retry. The scratch harness passed 57 checks.

## Trusted profile checkpoints (CORE-135–138, INT-71)

For installation recovery, the coordinator supplies independent evidence to the **same paused writer** used by Profiles. Choose the complete check directly. It already includes roster and position verification. No additional scan is required for these comparisons.

| Internal ProfileJournal method | Required evidence |
| --- | --- |
| `TryVerifyPropertyRoster(long[] expectedAccounts)` | Legacy membership check only. A valid older history can have the same account names. |
| `TryVerifyProfileCheckpoint(AccountPosition[] expectedPositions)` | Every account's exact logical last position, including both transfer endpoints. |
| `TryVerifyProfileCheckpoint(AccountPosition[] positions, PropertyDebit[] approved)` | All positions and the complete historical set of v3 profile debits, including those preceding later postings. |

Use one authenticated, current checkpoint generation for the installation. Preserve the expected account, sequence, balance and receipt after each committed change. Include offline accounts. Count transfers as a logical sequence on each endpoint with the same receipt. An opening has sequence zero and an empty receipt. Every later position requires a nonempty receipt. An approval binds the entire pre-debit profile position, transaction ID, settlement posting ID and price. Supply each committed profile debit exactly once. A pending settlement without a committed profile row must be reconciled by the coordinator under the corresponding recovery plan.

Never infer expected positions or debit approvals from the candidate backup. Protect the external evidence against rollback independently of the journals. A stale checkpoint paired with its own stale backup could still agree. Position equality and exact v3 membership cannot authenticate every earlier legacy byte or prove that other property journals are current. Preserve independent continuity checks for intents, funds and titles, and authenticated backup integrity.

Input order is immaterial. Null evidence fails. Empty approvals explicitly assert zero v3 rows. Empty positions only match an empty roster with no transfer endpoints. The scan compares every replayed final position and removes each exact historical debit from a private copy of the approvals. Unexpected rows, repeated transaction IDs, changed terms or approvals left over fail verification. The scan writes nothing. Independent coordinator checks and admission remain separate.

On the first non-reentrant attempt the writer requires at least that verification level thereafter. A weaker call fails and closes writes. After a mismatch, storage exception or uncertain v3 posting, keep admission closed until trustworthy recovery and a successful check at the required level. A read-only receipt lookup cannot reopen the gate. Use a fresh writer with complete verification after a backup replacement. Never retry with downgraded evidence.

### Paired replay and disk comparison

The scratch harness passed 180 assertions. Remove the last credit of account 5, the v3 row of account 1 or the last paired transfer of accounts 3 and 4 from separate copies of the 64-account fixture. Each prefix passed names-only recovery and failed the original positions. A complete older backup also failed against newer evidence. Tests covered mismatched balances, receipts and sequences, mixed transfer endpoints, unsupported rosters, lost readback, blocked mutations, and exact recovery. After a second debit and a later credit to account 1, omitting either debit failed despite a matching latest position. Reversing the two complete approvals passed.

The local disk harness alternated three checks on identical copies of the fixture above. Five measured rounds per mode followed a warmup. Each scan used one directory roster listing, 65 journal listings, 2,083 file reads and zero writes. The position and full comparisons used expected values fixed in the synthetic fixture before opening each copy. The fresh writer ran cold then warm before any mutations.

| Verification | Cold median ms | Warm median ms | First credit reads |
| --- | ---: | ---: | ---: |
| Names | 141.806 | 113.305 | 67 |
| Positions | 169.803 | 130.513 | 67 |
| Positions and all v3 debits | 136.900 | 113.397 | 67 |

Two credits and two opposite transfers still read 67, 68, 100 and 101 files respectively with no roster enumeration. The complete check then rejected the outdated checkpoint and accepted the updated one, each reading 2,087 files. Five local samples establish the matching read counts. Timing differences include filesystem cache and scheduling variability. Dedicated host startup latency and the external checkpoint authority remain unverified.

## Non-postable property IDs (CORE-139–141)

The coordinator can supply a third independent input to the same paused checkpoint on the same writer.

```csharp
internal bool TryVerifyProfileCheckpoint( AccountPosition[] positions,
    PropertyDebit[] approved, Guid[] nonPostableIds )
```

Supply the full position and v3 approval arrays described above. Include each additional identity that must remain unavailable for profile postings, such as hold receipts, cancellation receipts and intent IDs that cannot become a v3 transaction. Use the independently authenticated intent and funds history for the same installation and generation. Do not include either ID of a v3 debit or an ID intended for a later authorized profile debit. This overload provides no promotion or release mechanism. Keep still-unresolved transactions under the coordinator's separate exclusion and reconciliation controls.

The third array must be present, contain no duplicates or empty GUIDs, and include every ID already accepted under this overload. An empty array explicitly asserts no reservations. The writer copies the proposal before storage callbacks and publishes it only after checking positions, exact v3 membership, all profile receipts, transaction IDs and the recovered transfer history, including new transfer rows. The caller must establish completeness and coordinate other pending work outside the journal. No file format changes or persisted reservation list are involved. Resupply independent evidence on every restart.

A failed proposal closes writes and preserves the previously published set. A successful retry may extend that set. Weaker checkpoints, missing evidence, omission of a prior reservation and read-only debit lookups cannot clear the gate. Reserved IDs reject ordinary credits, purchases and transfers before creation. A proposed debit using one as transaction or posting ID returns Conflict. Unrelated valid debits and exact historical Repeated results keep their existing semantics. A conflicting new row discovered during later replay raises an exception and blocks further writes until successful full verification.

### Isolated verification

The scratch suite passed 284 checks including earlier checkpoint cases. For QA, supply a historical credit, purchase, transfer, property transaction or settlement receipt as a proposed reservation. Expect failed verification and no newly published reservation. Retry with a clean set, mutate the input array during a read, then attempt to post each original ID through all account mutation paths. Check reentry, a newly appended transfer suffix, failed extension, blocked downgrade, exact debit retry after a lost acknowledgement and recovery on a fresh writer.

The same 64-profile local disk harness rotated three modes over five measured rounds after warmup. All cold and warm scans below used 2,083 file reads, one roster enumeration and zero writes. The failure mode injected an exception on read 100, checked blocked writes and retried on the same writer.

| Mode | First successful scan median ms | Warm scan median ms | First credit median ms |
| --- | ---: | ---: | ---: |
| Positions and all v3 debits | 149.495 | 119.822 | 9.400 |
| Plus 192 non-postable IDs | 156.505 | 128.166 | 9.503 |
| Plus 192 IDs after injected failure | 158.567 | 133.325 | 8.872 |

All modes used 67 and 68 reads for two credits and 100 and 101 reads for two opposite transfers. Each mutation made one write and no roster listing. After those mutations the stale checkpoint failed in 140.744 ms median and the updated retry passed in 124.027 ms median, each reading 2,087 files. These measurements cover synthetic local storage. Coordinator integration, independent evidence generation and dedicated timing remain open.
