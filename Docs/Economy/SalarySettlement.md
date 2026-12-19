# Salary settlement · internal host adapter

The adapter registers no timer. The INT-73 lifecycle caller uses the rotation below and remains disconnected from gameplay. Only a verified salary policy with `PayAutomatically` explicitly true can settle. Omission or false resets eligibility and leaves the policy available for previews.

## Contract

Create one `SalarySettlement(IProfileSession profiles)` per ready host session using the existing account writer. Discard it on disconnect, eviction, session replacement or restart. The adapter retains a schedule and never stores a profile snapshot.

```csharp
internal bool TrySettle( long account, Guid session, Profile expected, string jobId,
    SalaryPolicy salaries, SalaryTaxPolicy tax, IReadOnlySet<string> activeJobIds,
    bool eligible, double now, out SalaryBreakdown credited )
```

Call on the host game thread. Supply the authenticated account, session and exact current profile reference on each observation. A fresh profile after a legitimate balance update is valid. An old reference or a value-equal copy fails. Resolve the current job through `Rp.Jobs.TryGetCurrent` and supply a trusted active job snapshot and both references from the same verified policy publication. The host must verify the actual addon assignment because a Citizen profile also backs session-only addon jobs. Active catalog membership alone cannot establish that assignment.

Report every eligibility interruption with `eligible = false`, including disabled modules or loss of job approval. Use finite monotonic seconds. Salary or tax policy replacement requires a fresh interval, even if values are unchanged. No offline accrual or catch-up occurs.

## Outcomes and recovery

- True confirms a successful profile commit. Only then does `credited` report gross, tax and net. Tax rounds down to whole units. The net credit advances the existing profile sequence with a fresh receipt and retains the inventory reference.
- False leaves `credited` at default. A due interval is consumed before attempting the write. Zero net, overflow and rejected commits never authorize retry. A disconnect during save can leave a durable credit even though the method returns false.
- A storage exception propagates unchanged. The existing profile writer closes the affected session on an ambiguous save. The lifecycle owner must invalidate that session, discard its settlement tracker and recover from storage before resuming. Never replay the disputed interval or issue a compensating credit from memory.

## Isolated QA cases

Start with automatic pay omitted and then explicitly false. Expect no write after a full interval in either case. For the enabled cases set `PayAutomatically` to true and use a ready Citizen with balance 100, nonempty holdings, gross 101, tax 1,250 basis points and a 60-second interval.

1. Observe at 0, 59.99, 60 and 60 seconds. Expect one write, tax 12, net 89, balance 189, one new receipt and unchanged holdings. Reenter during save and expect no second commit.
2. Supply a value-equal copy at the deadline, change the account, replace the session or reload a policy. Expect no immediate credit. Restore eligibility and require a full interval.
3. Test full tax, maximum balance and maximum sequence separately. Expect no write or confirmed credit.
4. Save the row and throw before acknowledgement. Verify exception identity, profile eviction and one recovered credit after restart. Repeat with a disconnect during save. Expect false, no session resurrection and one durable credit. Both fresh trackers must wait a full interval.

## PERF-JOURNAL · isolated salary burst baseline

**INT-55 recommendation.** Keep automatic settlement disconnected. For the next isolated host trial, spread due accounts across frames in fair rotation. Start with at most one synchronous settlement attempt per frame and a provisional 2 ms salary target. Measure total salary time and the host frame interval separately. A single synchronous write cannot be preempted and even the fastest single-account sample exceeded that target. Treat overruns as a reason to investigate storage cost before activation. Defer untouched work before consuming its interval, revalidate the session and policy when served, and never retry a consumed interval to clear a backlog.

### CORE-105 · independent accounts

Each row summarizes five fresh sets on local scratch storage. Counts are per complete burst and were identical across trials. Reads count whole-file reads including the new row's readback. Writes count create-only files. Lists count directory enumerations separately.

| Due accounts | Prior credits each | Reads | Writes | Lists | Median ms | Min–max ms |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 0 | 2 | 1 | 2 | 3.95 | 3.81–4.77 |
| 1 | 32 | 34 | 1 | 2 | 6.90 | 5.35–8.24 |
| 8 | 0 | 16 | 8 | 16 | 35.15 | 33.98–39.99 |
| 8 | 32 | 272 | 8 | 16 | 54.30 | 48.87–60.12 |
| 64 | 0 | 128 | 64 | 128 | 290.61 | 256.40–295.26 |
| 64 | 32 | 2,176 | 64 | 128 | 394.68 | 376.82–466.74 |

The journal rereads every cached profile row to detect changes. With 32 prior credits each salary reads the opening row, 32 credit rows and one readback. Any optimization should preserve detection of altered interior rows, paired balances, receipt uniqueness and restart recovery. Repeat these histories under equivalent storage and build settings before comparing changes.

### CORE-106 · one paid account with a linked peer

Both opened at 500 and received 32 credits of 2 each. The paid account sent its peer 32 transfers of 1 each. A single salary then raised the sender from 532 to 621 at sequence 65. The peer remained at 596 at sequence 64. Reopening both accounts with new journal and session instances preserved balances, sequences and final receipts in all five trials.

| Operation | Reads | Writes | Lists | Median ms | Min–max ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| One sender settlement | 99 | 1 | 3 | 11.41 | 9.55–12.24 |
| Cold journal opening both accounts | 198 | 0 | 6 | 13.73 | 10.85–17.21 |

The sender settlement checked 32 transfer files and 33 rows on each side, then read back the new credit. Each fresh open validated both linked histories. The OS file cache remained available. Across all 35 measured bursts, immediate same-time retries issued zero reads, writes or listings and took at most 0.033 ms per burst. A fresh tracker after restart also issued no duplicate credit.

### CORE-107 · reproduction and limits

- Used a temporary .NET 11.0.1 Release harness with production `SalarySettlement`, `SalarySchedule`, policy parsing, `Profiles`, `ProfileJournal` and transfer code. A counting storage adapter used local directory enumeration, `File.ReadAllText`, and `FileMode.CreateNew` with stream flush and disposal. No live data or engine storage was used.
- Prepared synthetic histories through the journal in memory, copied the resulting bytes to separate fresh directories, opened all sessions and armed each tracker at time 0 outside timing. Used 32 prior credits as a short history for comparison with the existing journal benchmark. No production history distribution was assumed.
- Excluded one small warmup per run series. Alternated history order between rounds. Timed the serial due loop at 60 seconds with `Stopwatch`, including current profile lookup and commit. Used enabled Citizen pay of 101 and 1,250 basis points of tax, yielding 89 net. Checked each account's balance, sequence and distinct nonempty new receipt. Timed retries and paired cold opens separately.
- Five samples per condition describe local variability only. The measurements exclude engine scheduling, catalog discovery, notifications, event observers and competing gameplay. Stream flush did not request a physical disk barrier. Verify actual `FileSystem.Data` cost, longer connected histories, tail latency, queue delay and frame intervals on a dedicated host before setting any capacity limit.

## Bounded salary rotation (CORE-126–128)

INT-73 integrates this helper in the dormant salary caller. The helper registers no callbacks, creates no timers and changes no storage. It limits synchronous settlement attempts to one per update. It still checks the current sessions in memory each time and validates the complete required journal history on every commit.

### Coordinator integration contract

Use one `SalaryRotation<Session>` per dedicated manager on the single host game thread. Retain the existing per-session `SalarySettlement`. Call `rotation.TryAdvance(now, sessions, Resolve, out var attempt, out var credited)` once per update with the live session dictionary and one monotonic timestamp. Use this as the sole settlement path. Repeated timestamps and reentry do no work. Never drain overdue salaries in a loop.

- Resolve each `(Guid id, Session session)` into `SalaryCandidate(settlement, account, before, jobId, salaries, tax, activeJobs, eligible)`. Supply the exact authenticated account and current profile, canonical job and verified policy pair. Use a side-effect-free resolver. Recheck manager, scene, policy and catalog identity, dedicated authority, module gates, connection registration, readiness and current job. Share a trusted job set within an update while its generation remains current.
- The helper observes every interval including those waiting for a turn. It picks the next due GUID after the last selection, wrapping at the end regardless of dictionary order. It resolves that session again, checks session and profile reference identity and advances the cursor even on rejection or exception. A deferred deadline stays due until serviced or invalidated. A successful or rejected attempt consumes one interval before storage. The next interval starts at the attempt timestamp. No missed intervals accrue.
- Pass false eligibility with the current tracker on interruption or discard it immediately. A default candidate skips observation and is appropriate only after discarding the tracker. Preserve lifecycle resets on policy or catalog replacement, job changes, disabled states, authority loss, disconnect and replacement, including changes between observations. New sessions always get fresh trackers. If the resolver fails, discard affected eligibility state before resuming.
- Publish only on true after rechecking the exact `attempt.Id`, `attempt.Session`, `attempt.Before`, current account, next sequence, new receipt and net delta. Use `attempt.JobId` for the completed work. Keep the post-event session and receipt check before private delivery. False can include an old session disappearing during a durable write.
- On a write exception the out attempt identifies the selected session. Evict only that exact owner if still current. Reload from the journal, discard the old tracker and require a new full interval. Never retry an uncertain interval. An exception before selection has no attempt and must never evict an unrelated player.

### Matched local disk measurements

Each .NET 11 Release trial used the same synthetic bytes in a fresh directory, one opening at 500 plus 32 prior credits of 2 for each of 64 independent accounts. Tiered compilation was disabled. The counting adapter enumerated directories, read text and created rows exclusively with a flushed stream. Each trial armed at 0, sampled at 59.99 and started all due work at 60. The unbounded loop used the existing TrySettle calls. The rotation used a fresh profile lookup for each observation and selected recheck. Five measured trials per mode alternated order after one warmup each. Timing excludes setup, immediate duplicate probes and cold verification.

| Median per trial | Burst | Rotation |
| --- | ---: | ---: |
| Updates to pay all 64 | 1 | 64 |
| Peak reads / writes in one update | 2,176 / 64 | 34 / 1 |
| Peak update work | 396.851 ms | 10.745 ms |
| Range of trial peaks | 357.212–549.206 ms | 6.776–15.447 ms |
| Total timed work | 396.851 ms | 409.149 ms |
| Salaries per second of timed work | 161.27 | 156.42 |

Both paths read 2,176 rows and wrote 64. Each gross 101 paid 89 after 1,250 basis points of tax. Cold recovery verified 64 distinct new receipts, balances of 653 and sequence 33. Duplicate probes at the same timestamp performed zero I/O.

The timestamps modeled 60 updates per second without sleeping. At that cadence the rotation starts the last settlement 1.05 seconds after the first, with a maximum sustained rate of 60 attempts per second. INT-73 now applies the one-second throttle only while idle. During a burst, the next distinct update can serve the next account. Longer linked histories can still stall an individual update. Measure actual dedicated storage, frame intervals, resolver and event cost before activation.

### QA reproduction

Use two accounts inserted in reverse GUID order. Arm both together and check exactly one attempt at the deadline, no second attempt at the same timestamp and the other account on the next update. Reorder the dictionary, skip multiple intervals and verify one credit per due session. Reject a blocked commit, then release and require a full new interval. Replace the session under the same GUID during selection, replace the profile with an equal copy, withdraw approval and change tax policy. No stale selection may commit. Disconnect or replace during save and suppress stale success. Inject pre-create failure, lost readback and failure after creation. Verify exact eviction, independent progression and cold recovery before retry. The isolated harness passed 32 checks including rollback, nonfinite time, reentry and disabled eligibility.

## INT-73 dormant caller verification (CORE-142–144)

**Keep automatic settlement disconnected.** A single attempt still replayed 2,240 files on the last update of the connected trial. Even with the complete startup checkpoint, a connected group can stall the host game thread.

### Timing and delivery

The coordinator's staged `GameManager.AdvanceSalaries` has no runtime caller. In the isolated harness it used the following cadence.

- On an idle manager with sessions, the caller samples at most once per second. It skips repeated timestamps. Eligibility still needs a full interval. If the deadline falls between idle samples, payment waits until the next accepted scan.
- A selected attempt with a non-null session enables another scan at the next distinct update, including after a rejected or uncertain attempt. At most one settlement is attempted per accepted update. Calls reentered during settlement are ignored. A scan with no selected session ends the burst and starts the next idle wait from that scan.
- The caller checks the stored profile delta and receipt before publishing. After observers run it rechecks the exact session, receipt, manager, scene and host before sending a private notice. A disconnect after commit can suppress delivery without reversing the credit.

With a 60-second interval armed at 0, scans at 59 and 60 paid the first worker exactly at 60. An alternate trial sampled at 59.75. Calls at 60 and 60.749 did no work. The first credit arrived at 60.75. After 64 adjacent attempts the next empty update ended draining. A call 0.99 seconds later skipped the scan and one at 1.00 seconds resumed it. A later observer disconnected the credited owner during publication. The row survived cold replay and no stale notice was sent.

### Matched linked-account trials

A scratch .NET 11 Release harness called the unmodified production manager method, job lookup, settlement, salary event publisher, Profiles and LocalStore. Civic engine doubles provided connections, scene, clock and RPC filtering. A disposable filesystem substitute counted directory listings, disk reads and flushed create-only writes. Tiered compilation was disabled. Three trials per layout followed a paired warmup. Timings are medians with the OS file cache available.

Each of 64 accounts opened at 500 and received 32 credits of 2. Each sent 1 and received 1. In one layout the transfers formed 32 independent pairs. In the other they formed a single ring. Both layouts used the same opening and credit bytes, transfer IDs, amounts and 64 transfer files. Only the peer links and resulting positions differed. Before admission, a fixture manifest specified all 64 final positions including the expected last paired receipts, no property debits and one synthetic non-postable ID. The same writer passed the complete checkpoint and opened every profile at sequence 34 and balance 564. This was synthetic approval, with no production authority or data involved.

| Operation | Separate pairs | Connected ring |
| --- | ---: | ---: |
| Startup checkpoint reads | 2,176 | 2,176 |
| Startup checkpoint ms | 146.972 | 160.837 |
| 64 profile opens, reads | 8,320 | 139,264 |
| 64 profile opens, ms | 426.405 | 8,866.270 |
| First due update, reads | 131 | 2,177 |
| First due update, ms | 11.426 | 127.226 |
| Peak reads in an update | 132 | 2,240 |
| Median of trial peak updates, ms | 16.421 | 181.969 |
| Range of peak updates, ms | 13.229–27.195 | 172.579–196.478 |
| Total salary reads | 8,416 | 141,344 |
| Total timed salary work, ms | 819.055 | 8,661.817 |
| Modeled time through last notice at 60 Hz, ms | 1,061.335 | 8,661.817 |

Each update reread 64 transfer rows and every profile row in the selected worker's connected group, then read back one new salary row. In pairs, the second payment also read the first peer's new row. In the ring, each subsequent payment read every earlier salary row. There were no roster enumerations during payment. The cost comes from validating linked histories on each mutation.

The harness supplied timestamps 1/60 second apart and repeated each one. Timed work includes job resolution, commit, two observers and private reply capture. The completion model starts each attempt at the later of its scheduled timestamp and the previous completion, then adds measured work. It excludes profile opening, duplicate probes and other gameplay. It predicts a lower bound under that schedule. It does not measure actual host frame intervals.

Each layout produced 64 writes, 64 distinct confirmed receipts, 64 owner-filtered notices and no broadcast. The first observer tried another salary tick at a slightly later time and recursively published the same fact. The second observer saw one committed fact per worker. Repeated timestamps caused no extra I/O or delivery. Cold paired replay recovered 653 and sequence 35 for each worker, matching the observer's receipt. Native transport, UI privacy and dedicated frame timing still need independent live evidence.

## Offline review after an uncertain batch

`SalaryReconciliation.TryReview(before, original, attempted, result, verifiedCold, out suffix)` compares evidence in memory. It never opens storage, posts credits or authorizes a retry.

Before an offline batch, independently retain the verified full roster and the approved ordered plan of 1–64 postings. Each posting includes its exact prior account position, net amount and unique receipt. Preserve a separate snapshot of the actual submission and bind both to the same installation, checkpoint and attempt. Keep this evidence outside the profile backup and protect it from substitution or rollback. Preserve the returned result with that attempt. A balance cannot establish the order or price of unpaid entries. If evidence is missing or cannot be authenticated, keep recovery paused.

After a `Reconcile` result, retire the old writer and keep admission paused. Obtain the complete positions from independent cold verification with the required continuity, debit and reservation checks. Supply both rosters in the same account order. The plan can have its own order. The helper compares every posting against the approved plan, checks the uncertain receipt at the reported index and requires all unrelated positions to remain unchanged. This comparison cannot authenticate inputs or distinguish a restored backup from a genuinely absent write with identical positions. Establish continuity separately before review.

For example, after four confirmed postings and an uncertain fifth, only the exact first four or first five credits may appear. Each paid position must advance once with the expected balance and receipt. The detached suffix starts at posting five or six respectively. A successful empty suffix means the last uncertain credit landed. A false return also yields an empty array and requires investigation. A normal `Completed` result is outside this recovery path.

Keep the suffix for separate explicit review. Never resubmit it automatically. Any later decision requires current authorization and a fresh checkpoint. This helper has no lifecycle caller.

## Offline review of a confirmed clean stop

Use `SalaryReconciliation.TryReviewCleanStop(before, original, attempted, confirmedCount, verifiedCold, out suffix)` only when independent evidence ties the count to this exact attempt and establishes that the writer stopped between postings with no create or readback outstanding. Retain the same authenticated full roster, approved plan, submitted order and cold verification evidence described above. Select the review method from that evidence before comparing balances. A shutdown request, timeout or missing acknowledgement alone cannot establish a clean stop.

A clean stop after four payments requires exactly the first four credits. A fifth credit, a missing earlier payment, a changed unpaid instruction or an unrelated account change fails review. If the fifth receipt was explicitly uncertain, use the original `TryReview` with its retained `Reconcile` result. If neither condition is proven, keep recovery paused.

A confirmed zero returns the whole detached plan for review. A confirmed count equal to the plan length returns an empty suffix on success. Always check the boolean result. Neither path approves payment. The sliced writer remains a scratch experiment.

Isolated simulation covered every clean boundary for plans of 1–64 postings, including zero and full completion, every five-posting paid subset, off-by-one counts, gaps, altered unpaid terms and ordering, changed bystanders and detached output. These checks exercise evidence comparison only. They do not establish durable retention or safe live scheduling.

## Binding offline evidence to one salary attempt

Use `SalaryRecoveryEvidence` for cross-record review. It copies the full before roster, approved plan, actual submitted order and verified cold roster. The two lower-level comparisons above check positions and receipts. They cannot establish which installation or attempt supplied them.

1. Independently authenticate the installation, unique attempt ID and before-checkpoint ID as a `SalaryBatchIdentity`. Preserve that identity on the approval, submission, stop record and cold verification when each is produced. Retain the actual submission separately from the approval, including every unpaid row. Never relabel an older record with the current identity.
2. Retain the stop kind, confirmed count and any uncertain receipt with that attempt. Use `BetweenRows` only with positive evidence that no create or readback was outstanding. Use `UncertainReceipt` only for the recorded next receipt. An unknown outcome without that receipt cannot be reviewed.
3. Independently establish that the original writer can no longer append and keep other writers excluded. The `WriterQuiescent` flag attests to this later barrier for both stop kinds. A drained writer can still have an uncertain earlier write. Obtain a newly identified cold verification even when zero positions changed. Its ID identifies the verification event, so it must differ from the before-checkpoint ID. Verify the complete roster, continuity, debit and reservation evidence before supplying positions.
4. Call `TryReview(expected, expectedColdCheckpointId, out suffix)` with the current attempt and cold verification ID from a trusted source outside the envelope and rollback domain. For example, a stop after four credits in an earlier attempt fails review even if the current attempt has the same four receipts. On failure keep recovery paused. On success the detached suffix is for explicit review only.

The envelope checks consistency in memory. It cannot authenticate issuers, guarantee ID uniqueness, prove a writer stopped, detect relabeled records or prevent rollback of both the evidence and the expected IDs. Protect the exact records and current references independently of the profile backup. No persistence, automatic retry or live caller is provided.

## Offline sizing and the first activation gate

Keep automatic posting disabled. **Before the first create, prove that only one writer can post for the installation and that a restart cannot admit a replacement until it has reconciled any outstanding attempt.** The gate must cover every account operation. Retain independently authenticated attempt, roster, plan and checkpoint evidence before writing. Exercise interruption on both sides of create and show that the old writer, a replacement and a stale submission cannot duplicate a payment. A process-local busy flag ends with the process. This prerequisite alone does not establish safe scheduling.

For the next isolated qualification run, limit the fixture to one outstanding batch, 64 total accounts in one linked group, one opening plus 32 credits per account, 64 paired transfers and at most 64 distinct salary postings. Measure any larger roster, longer history, larger rows or additional property records separately before expanding the fixture. Never truncate a roster or skip history to fit these bounds. Only the 1–64 payee limit is enforced by the batch API. Neither directory enumeration nor the full history nor the two aligned evidence rosters have a fixed byte ceiling.

The scratch disk adapter used .NET 11 Release with tiering disabled, one warm-up and five fresh rings on one paused writer. The opening balance was 500, each credit added 2, each account sent and received 1, and the final net salary was 89. All cold restarts verified sequence 35, balance 653 and the exact receipt for each account.

| Stage | Reads | Managed bytes allocated | Median elapsed ms |
|---|---:|---:|---:|
| Cold checkpoint | 2,176 | 21,779,472 | 123.565 |
| Salary through entry to first create | 2,176 | 20,442,840 | 93.221 |
| Full salary including 64 creates and readbacks | 2,240 | 21,367,600 | 223.218 |

The last row includes the preceding preflight and first serialization. Checkpoint plus payroll allocated 43,147,072 bytes in total on the calling thread. Approximate managed heap growth after forced collection with the writer retained was 910,992 bytes after verification and 930,896 bytes after payroll, relative to the same starting point. Neither figure measures peak memory. The adapter uses local file reads. Its allocations include stream buffers, decoded text and replay structures. The median payroll alone exceeded thirteen 60 Hz update intervals. No engine storage, live timing or player capacity is established.
