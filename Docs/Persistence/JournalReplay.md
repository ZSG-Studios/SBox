# Journal replay at 1,024 transfers

CORE-21 to CORE-23 · PERF-JOURNAL

**Decision.** Keep exact historical validation and the current backup format. For a warm account that missed several transfers, advance its in-memory position through the intervening intents once. The previous implementation compared all cached profile files and then opened and decoded them again. After two unrelated payments, the first measured transfer now uses 3,086 reads instead of 5,136. An ordinary repeat still uses 3,076 reads. No migration or persisted checkpoint was added.

## What the index proves

The single writer enumerates the transfer journal and checks every cached intent against its stored text. It checks each linked profile's filenames and text before reusing its index. If those files are unchanged, the account cursor visits the remaining intents in journal order. It checks receipt collisions even for payments between other accounts. A posting for this account must start at its exact prior position. When new profile files require ordered replay, the reader reuses only the text already verified during that call.

The transfer index keeps the receipt set and an ordered list of references to the same immutable postings. Failed writes invalidate speculative state. Recovery rebuilds from the persisted rows. Login after a process restart still validates the complete relevant history.

**Why reads remain linear.** A checkpoint next to the files cannot establish whether an old file was replaced while its name, length and newest receipt stayed identical. Hashing each file still requires reading it. The installed public filesystem surface has no authoritative generation token for the whole journal. Neither a cached tail nor an asynchronous file notification can prove the prefix is unchanged. Skipping prefix reads requires a stronger storage guarantee and a separately approved recovery and rollback design.

## Release memory fixture

Run from the project root with .NET 11 in PowerShell.

```powershell
dotnet run --project ServerTests/Gameplay --artifacts-path "$env:TEMP/drn-gameplay" -c Release -- --benchmark
```

The existing benchmark uses two opening balances, 1,024 transfers and 2,048 additional credits. Values are medians from nine samples before and after the change. KiB measures allocations on the current thread during an operation. The read and decode counts were identical across revisions for this workload.

| Operation | Reads | Decodes | Before ms | After ms | Before KiB | After KiB |
|---|---:|---:|---:|---:|---:|---:|
| First open | 3,074 | 3,074 | 21.597 | 14.878 | 5,385.2 | 5,260.9 |
| Peer login | 3,074 | 0 | 1.419 | 0.701 | 737.5 | 625.4 |
| First payment | 3,075 | 1 | 1.456 | 0.919 | 758.6 | 662.5 |
| Reverse payment | 3,076 | 1 | 1.196 | 0.823 | 742.8 | 630.6 |
| Earlier receipt retry | 1,026 | 0 | 0.409 | 0.252 | 230.0 | 230.0 |

## Local disk comparison

A temporary measurement harness used the existing Gameplay DiskJournal adapter with a counter on Read and optimized .NET 11 compilation for both revisions. It used fresh copies of the same audit fixture, replaying the same nine one-unit payments and receipt IDs. Files were opened with File.ReadAllText and created with CreateNew and Flush(true). The original audit data was read-only. The first pair ran before then after. The second pair ran after then before. Each cell below reports the median of nine warm payments in that run.

| Workload | Before reads | After reads | Before decodes | After decodes | Before ms, runs 1 / 2 | After ms, runs 1 / 2 | Before / after allocated KiB, run 1 |
|---|---:|---:|---:|---:|---:|---:|---:|
| Alternating A and B | 3,079 | 3,079 | 1 | 1 | 180.729 / 207.929 | 122.854 / 142.061 | 29,226.3 / 29,114.2 |
| Two unrelated payments before each A to B | 5,148 | 3,098 | 2,051 | 1 | 254.709 / 221.446 | 143.711 / 155.426 | 48,769.0 / 29,313.5 |

For the first workload, reads grow from 3,075 through 3,083 as each transfer adds a file. The second call matches the existing 3,076-read case. For the second workload, create accounts C and D with 100 each. Before each measured A-to-B transfer, post two one-unit transfers between C and D. The first measured call reads 5,136 versus 3,086 files, increasing by three each round. The removed 2,050 reads equal the two original accounts' stored profile files.

Approximate managed heap growth across both profile opens was 2,658.9 / 2,670.9 KiB before and 2,656.3 / 2,661.3 KiB after, using full collections. This includes runtime overhead. First-open latency on newly copied files varied from 6.3 to 7.1 seconds across the four runs. An earlier baseline-only pass measured 136.426 ms for warm transfers, illustrating machine variability. The earlier audit reported 127.09 ms. The robust change is the reduced work after unrelated transfers. Ordinary payment timings alone do not establish a reliable speedup.

## Recovery and QA handoff

- After nine alternating payments, copy both journal directories while quiescent. Restore to a fresh empty root and load the peer first. Both revisions restored all 3,083 files byte-for-byte against the audit fixture. Balances were 1,523 and 3,573. Retrying the first receipt was rejected. After nine further A-to-B transfers a cold reader recovered 1,514 and 3,582.
- Change an interior credit from 2 to 3 without changing file length in a disposable restored copy. Reading the linked peer failed on both warm and cold readers. Restoring the exact original row restored access.
- The Gameplay suite simulates failures before, during and after creation. If creation fails before a row exists, retrying the same receipt is safe. A partial row blocks recovery. A complete row after a lost reply applies once and rejects reuse. The Commerce simulations cover lost purchase and transfer acknowledgements and private replies. These do not simulate physical power loss.
- For additional QA coverage, separate two payments by unrelated transfers, insert a previously used profile receipt in that interval and validate the affected profile. The collision must block replay. Also exercise a newly appended profile file while a cached history is behind. Compare the warm result with a fresh reader.

Keep the writer stopped during backup or restore. Preserve `drn_profiles` and `drn_transfers` as one consistent snapshot. Never remove a damaged row or restore just one side. A missing complete tail may be indistinguishable from a valid shorter history after restart. Continue to use readers supporting v2 purchases.

These measurements exclude s&box FileSystem.Data, actual dedicated frame time, simultaneous players and network delivery. Measure those with the target population before making a capacity claim.

## Proposed reconnect barrier for existing profiles

CORE-235 · Offline design only. The host still opens players individually. Keep batching off until a coordinator explicitly approves activation and the checks below pass.

### Admission and creation

The installed engine calls connection acceptance before activation. In `SceneNetworkSystem.OnJoined`, platform join chat precedes the synchronous `OnActive` listeners. That announcement does not establish profile readiness. The current GameManager disables client spawning, opens the profile, welcomes the owner, creates player data, posts the joined event, spawns and checks achievements and friend status. A queue would defer everything after disabling client spawning. Other listeners continue immediately. Audit their assumptions about player data before changing this order.

1. Collect only active, authenticated connections in the current host manager and scene after recovery and policy checks. Bind each pending claim to the exact connection object, nonempty session ID, positive account and a fresh attempt token. Deduplicate repeated activation of the same claim. Reject conflicting claims without disturbing an incumbent. Pending players cannot issue profile commands, spawn, earn or observe a ready session. `AfterLoad` must respect pending claims and avoid issuing a second open or join event.
2. Use a trusted, reconciled roster maintained by the exclusive writer to distinguish returning accounts from verified first joins. Only existing accounts enter `Profiles.TryOpenExisting`. Run verified creation separately through ordinary `Open` with the host starting balance outside the batch. A missing history, blocked account, failed read or ambiguous write never authorizes creation. Stop and reconcile unknown cases. Preserve ordinary idempotent opens for sessions already admitted.
3. Freeze up to 64 claims in arrival order on the serialized owner. Fence all competing admissions, profile mutations and reentrant drains. Hold later arrivals for the next pass or reject overflow privately without evicting anyone. Validate every claim before the single recovery and immediately after it. No snapshot crosses batches. A false result or exception publishes no new gameplay sessions. On invalidation after storage succeeds, close every exact claim in the batch before any callback. Keep existing players intact.
4. Publish only after all checks pass. For each player, bind the exact session, send the private welcome and recheck the manager, scene, connection, session and readiness after every callback. Continue the normal player data, joined event and spawn sequence once. If callbacks invalidate ownership, suppress further work and release only that attempt. Once external callbacks start, their effects cannot be rolled back as one transaction. Never replay an already delivered join.

### Cancellation and timing

Use a finite monotonic deadline per claim, fixed at enqueue. A candidate collection window is one host update. The overall timeout and pending capacity need host measurements and operator approval. Reject invalid clocks or expired claims at or beyond the deadline before dispatch and after recovery. A synchronous disk read cannot be interrupted by that deadline. Do not start a second writer or retry from a timeout. After failure, require a fresh validated attempt.

On disconnect, remove the exact queued claim or revoke a loading claim with `Profiles.Close(account, session)`. Keep its ID reserved until the serialized operation unwinds. An old close must never target a replacement. After publication use normal exact-session teardown. The installed `OnLeave` dispatches host disconnect only with an active scene, so manager disposal, scene replacement and shutdown must independently invalidate pending work and close owned claims. Do not depend on disconnect delivery for cleanup.

### Evidence required before activation

In a single .NET 11 offline run with 64 existing profiles, 32 credits each and 1,024 transfers, the dormant method read 3,136 rows for either topology. Sequential opens read 200,704 rows for a ring and 69,760 for 32 separate pairs. The batch still occupied the calling thread for 219–423 ms across fresh and warm runs. This can block an entire update even with a short collection window.

Before any opt-in, establish the authoritative creation roster, prove the pending gate on every entry point, and test active/disconnect order, replacement during welcome, save restore, disposal, timeout and capacity on an isolated dedicated host. Measure frame stalls and complete join latency using engine storage. Require an accepted stall budget and a safe path back to individual admission after all pending work drains. No storage migration is required.

## Reconnect groups on one connected history

CORE-237 and CORE-238 · Keep the host queue dormant. Group size limits how many admissions a failed attempt affects. It cannot bound the time needed to verify a connected history.

The private .NET 11 Release harness used the same 64-account ring as CORE-229. Each account had an opening row, 32 credits and 32 transfer legs. Every call to `TryOpenExisting`, including a group of one, validated all 1,024 transfer files and 2,112 profile files. The benchmark used production Profiles, LocalStore and journal code with a counting filesystem over disposable local files. Each burst started with a fresh writer and no preliminary sweep. Earlier groups stayed open through the last group. Each account finished at balance 564, sequence 64 and its independently modeled receipt.

| Players per call | Calls per burst | Total row reads | Median summed call time (ms) | Largest measured call (ms) |
|---:|---:|---:|---:|---:|
| 1 | 64 | 200,704 | 14,608.89 | 344.26 |
| 8 | 8 | 25,088 | 2,041.63 | 350.22 |
| 32 | 2 | 6,272 | 498.02 | 276.67 |
| 64 | 1 | 3,136 | 250.23 | 268.08 |

Four passes rotated the starting size in the order 1, 8, 64, 32. The separate 64-player warm-up took 565.07 ms and is excluded from the table. Times cover the synchronous method only. Collection, scheduling gaps, welcome, spawn and engine frame time are excluded. OS caching was uncontrolled. The maximum is an observation over unequal numbers of calls, with no guaranteed upper bound.

### Scheduling decision

- **One bounded group at a quiescent point** minimizes total reads when everyone is already waiting. A disconnect during recovery cancels the entire group. Require an approved pause budget and a fresh admission decision for survivors.
- **One smaller group per update** lets earlier valid groups finish independently. At size eight a lost claim affects at most eight pending players, but eight complete scans still run. Seven scheduling gaps add to total latency. Even a single admission traverses this ring. Use smaller groups only for failure isolation if the host can tolerate a full scan.
- **Slicing one replay across updates** would require an exclusive storage and admission fence until final validation, revocable claims, bounded waiting and rollback on timeout, shutdown or scene change. A mutable history cannot be reused across updates based on file counts or timestamps. No production support or timing evidence for this option was established here.

For each size, revoke a claim on read 3,136. The pending group must publish nothing and release all claims. Then separately change version 1 to 9 without changing length in transfer 512 and profile 1 row 16. Both warm and fresh writers rejected each edit, including a linked peer outside the requested group where applicable. Exact restoration allowed successful retry. Existing earlier groups retained their original positions in the simulation. If corruption is detected, stop further admission and spending pending reconciliation. No scheduling strategy can turn a failed check into permission to create or repay an account.
