# Dedicated journal profiling

PERF-JOURNAL · CORE-54–59

[JournalProfiler](../../Code/Roleplay/Modules/Economy/Server/Diagnostics/JournalProfiler.Server.cs) measures synchronous profile recovery through the production ProfileJournal.Load algorithm on a separate read-only index. The only entry point is internal compiled server code. No command, RPC, setting, startup hook or background sampler activates it. It never opens a gameplay session or appends a receipt. It cannot measure a payment commit, write latency or end-to-end join.

## Isolated run

1. Use a disposable dedicated host with a private synthetic dataset. Keep both journal directories from one consistent snapshot. Stop other writers. Never point this at a live world. Use the same build, storage, frame rate target, hardware, workload and warm-up for each pair. Record the number of accounts, linked peers, profile rows, transfers and purchases. Keep unrelated traffic fixed.
2. Have the coordinator attach a temporary same-assembly server harness to one fixed host game-thread frame phase. After host initialization call `var probe = JournalProfiler.Start();` once. A null result means the dedicated host guard failed. Use only synthetic positive account numbers selected inside the harness. Do not accept client requests. Destroy the harness and drop the probe on stop, host loss, scene change or reload.
3. Pass a monotonically increasing host frame ordinal from that callback. It must advance by one each frame, including unsampled frames. Never substitute a sample number, a simulation tick or elapsed seconds. At frame F call either `probe.BeginIdle(frame)` or `probe.BeginLoad(frame, syntheticAccount)`. Load runs synchronously. At the same point on F+1 call `probe.FinishFrame(frame)` before other work. Allow a quiet frame between pairs. Abort the series on false and record a rejected interval separately. An early finish leaves the sample pending, a missed frame or lost host discards it. Only one sample can be pending.
4. Stop at 128 completed samples or earlier. Further begins fail before storage access. Read `probe.Snapshot()` outside the timed loop. It returns a detached array in completion order. Keep only sample values and aggregate run conditions. Never report identifiers, filenames, row contents, exception details or raw storage. Release the instance to discard its private journal cache. The cap bounds telemetry only. Recovery work and cache memory still scale with history.

## Explicit paired sampler

Use [JournalSampler](../../Code/Roleplay/Modules/Economy/Server/Diagnostics/JournalSampler.Server.cs) for paired idle and read frames in the isolated setup above. It owns its own probe. It registers nothing and has no timer callback. Start once per trial in compiled host code.

```csharp
var trial = JournalSampler.Start( syntheticAccount, 16 );
```

A null result means the dedicated host guard failed, the synthetic account was nonpositive or the requested pair count was outside 1–64. Retain the instance across callbacks. On the game thread call `trial.Tick(frameOrdinal)` exactly once per consecutive host frame at the same phase. Supply an actual nonnegative frame ordinal. Do not loop through synthetic ticks on a host or fill in missing frames. The synchronous load occurs inside the third tick.

| Relative frame | Work |
| --- | --- |
| 0 | Begin idle |
| 1 | Finish idle |
| 2 | Begin profile load |
| 3 | Finish load and check outcome |

The next pair begins at frame 4. A complete 16-pair run needs 64 callbacks. Stop ticking on any return other than `JournalSampler.State.Running`. Call `trial.Cancel()` on teardown, interrupted frame delivery, reload or scene change. Cancellation is idempotent and takes effect between callbacks. It cannot interrupt synchronous storage work. Host loss detected on a valid tick cancels the trial. Duplicate, backward, invalid or skipped ordinals stop the trial as Skipped. No retries occur. A terminal trial drops the reader and ignores later ticks. Restart with a fresh instance.

Read `trial.Summarize()` outside the timed loop after stopping. It returns null while running. Requested and Paired count planned and successfully matched idle/load pairs. Failed, Missing, Skipped and Cancelled are separate zero-or-one terminal counts. A frame gap counts as one rejected interval regardless of gap length. Unattempted pairs remain uncounted. A pending interval lost before its finish has no confirmed load outcome. An orphan idle or rejected load contributes neither time nor reads to successful groups.

First covers the first successful pair on the fresh index. Repeats covers subsequent pairs. Empty groups are null. Each group gives Pairs, TotalReads and distributions for LoadMs, IdleFrameMs, ReadFrameMs and FrameDeltaMs. FrameDeltaMs subtracts each matched idle interval from its read interval **before** sorting. Keep negative differences. Median averages the middle two for even counts, P95 uses nearest rank and Maximum is the largest value. First has just one observation per trial. Use repeated trials to assess variability. This comparison combines storage work and host scheduling effects. Use the independent outer controls below to estimate instrumentation overhead.

## Baseline and overhead

Use a separate outer monotonic timer at callback entry in **all** arms. Compare entry to next entry for the same frame phase. Keep its recording cost identical. Run each arm repeatedly and alternate order to reduce cache and scheduling bias.

| Arm | Work at F | Comparison |
| --- | --- | --- |
| A | Outer timing alone | Host frame baseline |
| B | BeginIdle | B minus A estimates idle instrumentation overhead |
| C | Direct Load on a separate uninstrumented LocalStore, read-only calls only | Recovery baseline including the same validation |
| D | BeginLoad on the probe | D minus C estimates added measurement cost on recovery |

Use the same outer timing around C and D calls for operation overhead and compare matched frame intervals separately. Avoid timing construction, snapshots and reporting. Keep the first load on a fresh instance separate from steady-state repeats on that instance. A fresh index does not guarantee cold OS caches. For restart runs restore the identical fixture and restart between trials. Verify matching outcomes before pairing. Record counts, median, p95, maximum and paired differences with sample size. Report failures and missing profiles separately. Repeat at representative histories and host loads before drawing capacity conclusions.

## Reading a sample

- Result is Idle, Loaded, Missing or Failed. A failed load discards the reader so the next replay starts fresh. End that trial and investigate the synthetic fixture separately.
- Reads counts attempted ReadAllText calls including a throwing call. Directory enumeration and physical device reads are excluded from this counter. ElapsedMs measures the entire synchronous Load with enumeration, validation and decoding using Stopwatch. Idle reports zero for both.
- FrameIntervalMs spans begin to next-frame finish and includes journal time, other host work and scheduling waits. Do not add it to ElapsedMs or attribute the full difference to storage. The probe relies on the harness to supply correct frame boundaries.

## Verification scope

A temporary .NET simulation used the real profile and transfer journals with in-memory files and simulated host flags. Two opening rows linked by one transfer gave three reads on both first and repeat loads. A missing unrelated account read the single global transfer. A throwing first read returned Failed with one attempt, followed by successful recovery after storage restoration. All 20 assertions passed including host gating, overlap, skipped frames, detached results, unchanged rows and the 128-sample stop. The expanded simulation passed 43 checks including the original 20. A full 256-tick trial produced one first pair with three reads and 63 repeats with 189 reads. A failed second load preserved only the first pair. Additional cases covered host loss, explicit cancellation, missed and repeated ticks, signed deltas and percentile ranks. No actual FileSystem.Data timing, engine frame measurements or throughput claims follow from this simulation.

## PERF-JOURNAL · CORE-108–110 paired recovery

`ProfileJournal.LoadMany(params long[] requested)` returns an `IReadOnlyDictionary<long, Profile>` for the requested accounts only. A missing profile has a null value. Empty, null, duplicate and nonpositive requests fail. Use on the single writer's thread with exclusive data access. The guard prevents nested operations on that journal instance. It provides no filesystem lock against external writers.

One call validates the global transfer log once and traverses each requested connected component once, including unrequested peers. New profile indexes and transfer suffixes are provisional until all peers pass. An exception returns no results and discards staged growth. Results are detached snapshots, never write authorization. Single-account `Load` delegates to this path. Existing separate session opens still validate separately. No lifecycle caller was changed.

### Local comparison

The paired restart after two more transfers and one salary took **3,077 reads instead of 6,154** when requested together. Both versions validated each mutation independently. The reverse transfer still required 3,076 reads and its observed median increased. Budget for the full write cost. These results do not justify enabling automatic settlement.

| Operation | Original reads | Revised reads | Creates each | Original median ms | Revised median ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| First pair load | 6,148 | 3,074 | 0 | 456.12 | 282.49 |
| Warm pair load | 6,148 | 3,074 | 0 | 355.28 | 211.51 |
| Transfer | 3,075 | 3,075 | 1 | 178.78 | 194.44 |
| Reverse transfer | 3,076 | 3,076 | 1 | 178.02 | 219.46 |
| Duplicate transfer | 1,026 | 1,026 | 0 | 60.57 | 60.91 |
| Salary on sender | 3,077 | 3,077 | 1 | 198.88 | 195.09 |
| Immediate salary retry | 0 | 0 | 0 | 0.01 | 0.01 |
| Fresh journal reopening pair | 6,154 | 3,077 | 0 | 417.88 | 256.50 |

Independent salary bursts used the [CORE-105 history sizes](SalarySettlement.md). Each due account created one file. Immediate retries had zero reads and writes.

| Accounts | Prior credits each | Reads in either version | Original median ms | Revised median ms |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 0 | 2 | 6.45 | 5.94 |
| 1 | 32 | 34 | 7.91 | 7.23 |
| 8 | 0 | 16 | 40.48 | 41.14 |
| 8 | 32 | 272 | 57.84 | 60.16 |
| 64 | 0 | 128 | 298.43 | 320.04 |
| 64 | 32 | 2,176 | 431.12 | 454.25 |

- Six trials per version, alternating which version ran first in each round. Separate .NET 11 Release processes used a small excluded warmup and the same local synthetic input files. Original journal sources were captured before editing. Timed serial calls used Stopwatch. Counts include whole-file reads and readbacks. Pair directory listings fell from six to three. Writes used create-new, flush and disposal. Fresh journal instances had empty indexes and could still benefit from OS caching.
- Each paired account opened at 500. Repeat 1,024 times, crediting both 2 and transferring 1 from the first to the second. Verify 1,524 and 3,572. Compare two independent loads against one batch, repeat warm, then open sessions outside timing. Transfer 1, reverse 1, retry the original receipt, then settle 101 gross less 12 tax and retry at the same instant. Reopen and verify 1,613 and 3,572, sequences 2,051 and 2,050 and both exact receipts. Reset only synthetic output rows between trials.
- A separate QA fixture pays 25 without tax and verifies 1,549 and 3,572 with the same read counts. The local restart ranges were 401.58–607.35 ms originally and 227.34–266.79 ms revised. Reverse transfer ranges overlapped at 157.03–245.35 and 194.60–237.38 ms. Small samples, OS caching and competing work limit latency conclusions. Neither dedicated FileSystem.Data nor frame cost was measured.

### Failure and storage checks

Scratch checks included duplicate and missing inputs, nested writes and loads, tampered same-length interior rows before credit, purchase and transfer, duplicate historical receipts, truncation, and a 270-account request crossing the retained index limit. To reproduce rollback, warm both profiles, append a candidate credit or transfer to the fixture, corrupt a later peer and request both accounts. Expect an exception with no result. Restore the original fixture and retry on the same journal. Both prior balances must recover. Also test a case-only edit of a cached profile field alongside a valid transfer suffix. The edit must still fail before the new suffix is accepted.

Keep full text comparisons between operations. A faster cross-call path would require a storage-enforced snapshot or authoritative generation covering all profile and transfer contents, names and deletions, including outside edits and backup restoration. The generation must remain bound to the read or conditional write through completion, with no reuse after restart or rollback. Fall back to full validation whenever that guarantee is absent. The inspected local engine BaseFileSystem.GetCrc opens and streams an individual file. Counts, timestamps, watcher notifications and per-file CRCs cannot prove a consistent unchanged journal. No trusted generation was found. No format or migration change was made.
