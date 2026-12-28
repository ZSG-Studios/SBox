# Performance budgets and measurement

UI-Plan §35 asks for measured menu opening time, frame cost, allocations, network requests and response-time percentiles on representative workloads, and no performance claim without comparative evidence. It sets no numbers; this page does. Owner: Ops & Performance. Budgets live in [Tools/Ops/Perf/budgets.json](../../Tools/Ops/Perf/budgets.json); the tools print PASS / OVER against them.

## Budgets

### Client (one player's machine)

| Measure | Budget | Why |
|---|---|---|
| Frame time p95, HUD only and with the M menu open | ≤ 16.7 ms | 60 fps on the reference PC; DarkRP Next UI must not be what drops it |
| Managed allocation per frame, HUD only | ≤ 16 KiB average | §35 "avoid full rebuilds every frame": a steady HUD should allocate close to nothing |
| Managed allocation per frame, menu open | ≤ 64 KiB average | A page may rebuild rows it shows, not the whole menu |
| Gen-2 garbage collections during a 10 s window | 0 | A gen-2 pause is a visible hitch |
| Exceptions during any window | 0 | An exception per frame is both a bug and a large cost |
| M menu visible after the key | ≤ 100 ms (first open and p95 of 10) | Feels immediate (about 6 frames at 60 fps) |
| M menu settled (panel count stable for 3 frames) | ≤ 250 ms p95 | Content arrives within a quarter second, loading state shown before that |
| Worst single frame while opening | ≤ 50 ms | No hitch longer than three frames |
| Panels after 10 open/close cycles | no growth over the HUD-only baseline | §35 "prevent retained panels from accumulating after closure" |
| Messages sent per second, HUD idle and menu open | recorded | No baseline yet; the engine counter includes engine traffic. Budget set after the first two runs |

### Server (dedicated host, `TickRate` 50, so 20 ms per tick)

| Measure | Budget | Why |
|---|---|---|
| Any single synchronous DarkRP Next persistence operation (payment, repeat, warm login, receipt retry) at 1,024 transfers | ≤ 4 ms median | One fifth of a tick; several can land in the same tick on a busy server |
| Cold restart open at 1,024 transfers | ≤ 1 s | Startup only, but blocks the first joins |
| DarkRP Next share of the server tick, 64 players | ≤ 5 ms average, ≤ 10 ms p99 | Leaves the engine, physics and networking the rest of the 20 ms. Measured offline by the load harness (economy work, `Load` budgets: working tick p99 ≤ 10 ms, worst tick ≤ 20 ms, payment median ≤ 4 ms, 64-account restart ≤ 1 s, 0 errors); inside the engine it needs a dedicated host with real clients |

## Tools

| Script | Measures | Where it runs |
|---|---|---|
| [Perf/Measure-DrnServerCost.ps1](../../Tools/Ops/Perf/Measure-DrnServerCost.ps1) | Server persistence cost: runs QA's `ServerTests/Gameplay --benchmark` (production journal code, 0/32/256/1,024 transfers, medians of 9) on a `git archive` copy of a commit and checks the Server budgets | Any machine with the .NET SDK; no editor, no lock |
| [Load/Run-DrnLoad.ps1](../../Tools/Ops/Load/Run-DrnLoad.ps1) | 64-player load, `-Lane Economy` (default) or `-Lane Building`: DarkRP Next work per tick, per-operation latency, reads and allocation, growth with history, restart, then a cold reopen of every account. `-Commit` measures a committed tree; `-Record` saves the JSON in `Docs/Team/evidence/ops/` | Any machine with the .NET SDK; no editor, no lock |
| [Perf/DrnPerfProbe.cs](../../Tools/Ops/Perf/DrnPerfProbe.cs) | Client frame time (avg/p50/p95/p99/max), engine main-thread timing categories, managed allocation per frame, GC counts, exceptions, panel counts per UI component, messages sent, M-menu open time (visible and settled), worst frame while opening, retained panels over 10 open/close cycles, host and connection stats | Inside the editor in play mode (`run_csharp`) |
| [Perf/Invoke-DrnPerf.ps1](../../Tools/Ops/Perf/Invoke-DrnPerf.ps1) | Drives the probe in a running master editor through sbox-cli only (dev session, play, optional `rp_dev_viewport`), saves `perf-<commit>-<time>.json` in `Docs/Team/evidence/ops/` | Whoever holds the editor (MAIN) |
| [Perf/Show-DrnPerf.ps1](../../Tools/Ops/Perf/Show-DrnPerf.ps1) | Prints a result against the budgets; `-Baseline <older result>` adds a before/after column | Anywhere |

### Editor turn procedure

1. Open this checkout's project in the master editor (`sbox-dev.exe -project <darkrp_next.sbproj>`), in the background, and note its process id.
2. `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Invoke-DrnPerf.ps1 -EditorPid <pid>` (about 3–5 minutes). The script refuses any process that was not started on this project, so it never reaches another editor. Add `-Viewport "1920 1080"` for a fixed layout size.
3. Close the editor if you started it only for this.

### Real server and client (no editor)

`Perf/Invoke-DrnPerfClient.ps1` runs the same probe on client A and then on the dedicated server of a two-player run, and saves `perf-client-*.json` and `perf-server-*.json`. Server frame time is tick cost with two players, not 64. The client runs on a hidden desktop, so its frame times are not a focused window's. `Perf/Test-DrnPerfProbe.ps1` compiles the probe offline. Not yet run against the game.

### Reading the probe's numbers honestly

- The editor runs minimised and unfocused (CLAUDE.md "Safety"). Engines usually throttle unfocused windows, so **frame time** there is an editor number, not a player's. The **timing categories, allocations, GC, exceptions, panel counts and open times** are CPU-side and still compare run to run. A player-machine frame-time check belongs to the Coordinator's local client run.
- The dev session is one local host with no other players; it shows UI cost, not server load.
- If the M menu needs window focus to open, the probe reports "menu not seen" and skips the menu windows instead of guessing.
- Compare runs only on the same machine. A change "improves" performance only when two runs before and two after differ by more than the run-to-run spread.

## Results

### Server persistence (Measure-DrnServerCost)

| Commit | Payment @1,024 | Repeat @1,024 | Warm login @1,024 | Retry @1,024 | Payment @256 | Cold restart @1,024 | Verdict |
|---|---:|---:|---:|---:|---:|---:|---|
| ba1f442 (first run, other roles building) | 5.418 ms | 4.985 ms | 5.607 ms | 3.182 ms | 0.401 ms | 142.2 ms | 3 OVER |
| ab8a616 ([evidence](../Team/evidence/ops)) | 2.830 ms | 1.953 ms | 2.310 ms | 0.703 ms | 0.416 ms | 70.6 ms | PASS |
| 4c48a3c, D-78 warm path ([evidence](../Team/evidence/ops)) | 0.717 ms | 0.650 ms | 0.576 ms | 0.246 ms | 0.196 ms | 116.7 ms | PASS; reads per payment 3,075 → 1 |
| facf3ac7, D-78 step 4 and paced verifier ([evidence](../Team/evidence/ops)) | 0.644 ms | 0.606 ms | 0.595 ms | 0.223 ms | 0.186 ms | 63.2 ms | PASS |
| a885dbe0, no read-back reopen, flat warm replay ([evidence](../Team/evidence/ops)) | 0.048 ms | 0.027 ms | 0.004 ms | 0.002 ms | 0.038 ms | 23.3 ms | PASS; 0 reads per payment |

**Finding: payment cost grows linearly with the whole transfer history.** Reads per payment are about 3 × the transfer count (771 at 256, 3,075 at 1,024), as [JournalReplay.md](../Persistence/JournalReplay.md#what-the-index-proves) explains: every payment re-verifies the journal prefix. At about 2.8–5.4 µs per transfer on this PC, a payment crosses the 4 ms budget somewhere between roughly 750 and 1,450 transfers, and would take on the order of 30–50 ms (a missed tick or two) at 10,000. A busy city reaches that in days. The run-to-run spread is also large (2× between runs on a loaded machine). Sent to Server v2 as a capacity finding; not a correctness bug. A prototype that skips re-reading rows this session already verified cuts a payment at 1,024 transfers from 3,075 reads and 2.83 ms to 1 read and 0.88 ms: [Proposals/TransferHistoryCost.md](Proposals/TransferHistoryCost.md).

### 64 players, economy load (Tools/Ops/Load)

`Tools/Ops/Load/Run-DrnLoad.ps1 -Players 64 -Minutes 20 -Record` runs production `Profiles` and the transfer journal over a real folder under `.data_drn\runs\ops`, ticking at 50 per second, with every player paying (0.33/min, 30% with a fee, so intent v4), buying (0.2/min), picking up items (0.1/min), delivering (0.25/min), reconnecting (1 per 30 min) and salary every 300 s (one settlement per tick, as `SalaryRotation` does), plus one restart halfway. Budgets: the `Load` section of `budgets.json`; `Show-DrnPerf.ps1 -Result <load json>` prints them.

| Commit | Transfers | Payment median / p99 | Reads per payment | Working tick p50 / p99 / max | Ticks over 20 ms | Restart (64 reopen) | Errors | Verdict |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| 571958b ([evidence](../Team/evidence/ops)) | 439 | 50.4 / 174.8 ms | 711 | 49.7 / 176.8 / 226.1 ms | 1,138 of 1,353 | 4,420 ms | 0 | 4 OVER (tick p99, worst tick, payment, restart) |
| 4c48a3c, D-78 warm path ([evidence](../Team/evidence/ops)) | 463 | 14.3 / 193.5 ms | 1 | 13.6 / 214.1 / 465.1 ms | 537 of 1,605 | 1,717 ms | 0 | 4 OVER on a heavily loaded machine (see below) |
| facf3ac7, D-78 step 4 and paced verifier ([evidence](../Team/evidence/ops)) | 463 | 4.2 / 25.2 ms | 1 | 4.1 / 33.6 / 204.4 ms | 34 of 1,605 | 124 ms | 0 | 3 OVER (tick p99, worst tick, payment); restart and verifier PASS |
| a885dbe0, no read-back reopen, flat warm replay ([evidence](../Team/evidence/ops)) | 463 | 0.49 / 1.04 ms | 0 | 0.44 / 1.32 / 16.5 ms | 0 of 1,605 | 85 ms | 0 | **PASS, all 6** |

**Finding: with 64 players who pay each other, every economy operation replays the whole economy.** Payments link accounts, so after a few minutes all 64 accounts are one linked group, and every payment, purchase, pickup, delivery, salary and login re-reads that whole group's rows (about 700 reads each at 439 transfers, growing with every transfer). The payment median rises from 6 ms at 48 transfers to 74 ms at 439 (growth curve in the evidence JSON), and a restart that reopens 64 accounts takes 4.4 s. This is the same cause as the benchmark finding above, but much stronger: the benchmark pays between two accounts, the load harness between 64. Within 20 minutes of a full server the DarkRP Next work alone is 2–10 ticks per operation. Server v2's accepted fix (skip warm re-reads of the transfer prefix and of cached profile rows, plus a rolling verifier, [Proposals/TransferHistoryCost.md](Proposals/TransferHistoryCost.md)) addresses exactly this; re-measure with `Run-DrnLoad.ps1 -Commit <fix>` when it lands.

**After D-78 (4c48a3c), measured 2026-12-19 on a heavily loaded machine.**
- **Fixed:** reads per operation fell from about 700 to 1.
- **Fixed:** the payment median no longer grows with history: 13–15 ms from minute 11 to minute 20, where it had been 50–107 ms.
- **Fixed:** restart fell from 4.4 s to 1.7 s.

It is still over budget here, for two reasons. Both are measured by counts that don't depend on the machine:

- **Directory listings.** Each operation still lists 40–55 folders: the transfer journal and each linked account's profile folder.
  - In a split run they took 6–11 ms of a 12 ms operation.
  - Listing the transfer journal is the part that still grows with history. In the benchmark a payment takes 0.20 ms at 256 transfers and 0.72 ms at 1,024. At that rate it reaches 4 ms at about 5,600 transfers, or 4–5 hours of a full server at the harness's rates.
  - Step 4 of the proposal (writer-maintained name sets) removes these listings.
- **The rolling verifier.** It checks 32 rows on every roleplay tick, which is 1,600 reads a second.
  - Here that averaged 5.3–6.4 ms per tick (p99 55–101 ms), by itself more than the 5 ms average-tick budget.
  - Budgeting it per second, or by time per tick, still checks a full city within well under a minute. A 64-player city after 20 minutes has about 1,100 rows.
  - The new `Load` row "rolling journal verifier per tick" (≤ 1 ms average) tracks it.

Absolute times in this section come from a dev PC with Defender scanning and other roles compiling. During these runs, a payment that took 19 ms in the earlier 571958b run took 40 ms at the same point. A dedicated host will be faster, but the counts stay the same.

**After D-78 step 4 and the paced verifier (facf3ac7), measured 2026-12-19.** Server v2 made two changes: payments read the writer's own name sets, and the verifier re-reads 200 rows a second (at most 16 per tick) and lists one folder a second.
- **Listings:** none per operation, down from 40–55.
- **Restart:** 124 ms, down from 1.7 s.
- **Verifier:** 0.51 ms per tick on average, down from 5–6 ms. Both are within budget.

A payment now takes 4.2 ms at the median, almost all of it one file open:
- **The open:** the journal reads back the row it has just written, to check the write. Opening that new file averaged 4.5 ms per payment. Over the whole run, 9.1 s of the 9.6 s spent reading went on opening files.
- **The rest:** listing, writing, existence checks and in-memory work together come to about 0.8 ms.
- **Old files open fast:** the rolling verifier reads older, unchanged rows, 4 per tick, and averages 0.51 ms per tick.
- **Likely cause:** that pattern, with Windows Defender real-time scanning on, points to the scanner checking each newly written file on its first open. This is an inference: the scanner was not turned off to confirm it.
- **Back-to-back payments:** 200 of them between two players, outside the tick loop, took 5 ms at the median. So the cost isn't how operations are spread over ticks.
- **The benchmark:** it measures 0.64 ms with the same read-back. Why its first opens are cheap isn't known yet.

Payments still cost slightly more as history grows (benchmark: 0.19 ms at 256 transfers, 0.64 ms at 1,024). The warm transfer replay still copies the whole name set and checks every `<index>.json` on each payment. Starting those checks at the first unverified row would remove this.

(Superseded by a885dbe0 below, which no longer reopens the file it has just written.) Host guidance followed from this at facf3ac7: on a Windows host with on-access antivirus, every journal write cost one extra scan when it was read back. Whether to exclude the data folder from scanning is the server owner's security decision. A code change that avoids reopening the new file is the better fix.

**After a885dbe0 (no reopen after writes, flat warm replays, 4 folder listings a second), measured 2026-12-19: every Load budget passes.**
- **Writes are no longer reopened:** the journal keeps the text it serialized, and the rolling verifier re-reads every row from disk within one cycle.
- **Per operation:** 0 reads and 0 listings.
- **Payments:** median 0.49 ms, p99 1.04 ms. 200 back-to-back payments: 0.50 ms median.
- **Ticks:** working-tick p50 0.44 ms, p99 1.32 ms, worst 16.5 ms. No tick over 20 ms.
- **Restart:** 85 ms. **Verifier:** 0.23 ms per tick, at 200 rows and 4 folder listings a second.
- **Benchmark:** a payment takes 0.048 ms at 1,024 transfers and 0.038 ms at 256, so it no longer depends on history.
- **Crash cuts:** 40 of 40 open 64/64 ([crash-cuts-a885dbe0-20261219.md](../Team/evidence/ops/crash-cuts-a885dbe0-20261219.md)). The write order is unchanged, so a one-instant copy is still a valid backup.
- **How the cuts are placed:** cuts are made only between files with different write times. File times resolve to about 1 ms, and a cut between two files written in the same millisecond is not a real instant. One such cut, placed by file name, put a profile row in the copy without the intent written just before it, and did not open.

Earlier, before the salary was staggered, one tick paid all 64 salaries and took 7.5 s: production's `SalaryRotation` settles at most one per update, so the harness now does the same.

**Limits: this is not the 64-client qualification.** It measures only DarkRP Next's own economy code, offline: no engine, scene, physics, networking, snapshots or RPC layer, no real clients, one thread standing in for the main thread, local disk instead of s&box `FileSystem.Data`, and only the actions listed above. Passing it is necessary, not sufficient; qualifying 64 players still needs the real dedicated-server run with 64 clients.

Reading these numbers: local disk on a dev PC with Defender real-time scanning and other roles building (one warm read is about 0.1–0.2 ms here), one thread, no engine work. Absolute numbers move between runs; the reads per operation and the growth with transfers do not.

**2026-12-22, with layout and equipment saves: over budget.** The harness now also saves hotbar layouts and equipment (0.25 of each per player-minute, an assumed rate) through the production `DrnRevisionStore`.

| Run | Save median (layout / equipment) | Working tick p99 / max (budget 10 / 20 ms) | Payment median |
|---|---:|---:|---:|
| Without saves, same day | â€” | 1.0 / 15.7 ms | 0.50 ms |
| With saves, busy machine | 21.8 / 21.6 ms | 45.5 / 172.2 ms | 0.89 ms |
| With saves, quieter machine | 10.7 / 10.3 ms | 19.8 / 36.6 ms | 0.64 ms |

Each save does about 4.7 file reads (both slots before the write and again after), and most of the read time is opening files. Reported to the owner of `DrnRevisionStore`; re-run `Run-DrnLoad.ps1` after a change. These runs are on uncommitted harness code and a dev PC with on-access scanning.

### 64 builders, building load (Tools/Ops/Load, Building lane)

`Tools/Ops/Load/Run-DrnLoad.ps1 -Lane Building -Record` runs production prop protection (ownership ledger, access checks, the once-a-second grace sweep), the dedicated-host spawn audit (`DrnSpawnAudit`: paste policy, model policy, burst budget, attribution) and Sandbox's `UndoSystem` with Protection's undo check, on QA's Protection doubles, at 50 ticks per second. Each of 64 players spawns props (4/min), pastes dupes of 2–20 props (0.3/min), grabs props with the physgun (20/min; 10% someone else's, which must be refused), undoes (1.5/min) and reconnects within the grace period (1 per 30 min), capped at 50 props each. Budgets: the `LoadBuilding` section of `budgets.json`.

| Commit | Props at end | Tick p99 / p99.9 | Spawn median | Paste p99 | Physgun check median | Undo median | Disconnect median | Sweep p99 | Errors | Verdict |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 21d2599 ([evidence](../Team/evidence/ops)) | 3,121 | 0.55 / 3.44 ms | 0.081 ms | 5.87 ms | 0.004 ms | 0.073 ms | 2.01 ms | 0.44 ms | 0 | PASS (9 of 9) |

- All 2,451 physgun grabs of someone else's ungranted prop were refused, and none of a player's own were.
- No spawn hit the burst limit (50 roots per 5 s) at these rates.
- Disconnect is the heaviest operation, about 2 ms with 3,100 props on the server; it grows with the number of props.
- **Worst tick is not budgeted.** In three runs with the same seed and the same operations, the ticks over 20 ms (2 to 28 per run, up to 181 ms) landed on different ticks and different operations each time. One was a single access check whose median is 0.004 ms, and one tick spent almost nothing inside any timed operation. They line up with this machine being busy, not with any operation, so the worst tick is recorded only. The first call of each operation includes JIT compilation (up to 450 ms) and is reported separately as warm-up.

**Limits: not the 64-client qualification.** It runs DarkRP Next's building rules only. QA's doubles stand in for the scene and objects. There is no physics, so Physics Safety's guards (ghosting, throw limits, unfrozen caps, lag guard) are not run; they are engine components and need the editor probe or a real server. Sandbox's own spawn path, `LimitsSystem` and networking are not run, and everything runs on one thread.

### Client (editor probe)

Not yet run: waiting for an editor-queue turn. Results will be listed here per commit.

### Review of the measurements (23 December, U5-63)

| Budget | Measured | Standing |
|---|---|---|
| Server persistence, single operations | `a885dbe0`: all under budget (table above) | Pass for that commit; not re-measured since |
| 64-player server share (offline harness) | Three traced runs on `8d4b7c92`, seeds 1 to 3: working tick p99 18.4 / 9.2 / 12.1 ms, worst 600 / 47 / 132 ms, 19 / 6 / 15 ticks over 20 ms, payment median 0.45 to 0.52 ms, 0 errors | Not a budget verdict: other chats were building and testing on this PC |
| Client frame time, allocation, menu timing, panels | Nothing | Not measured: needs `Invoke-DrnPerfClient.ps1` or `Invoke-DrnPerf.ps1` |
| Network message rates | Nothing | Not measured: same two scripts; 64 players need real clients |

**What the slow ticks are.** `-TraceTicks` puts the cause in the JSON (`tickTrace`, the first 64 over budget). In all three runs the garbage collector paused for 0 ms in every one. Apart from each run's first payments (first-call compilation, about 20 to 26 ms), the time is in a single file call: a write stream (`delivery`, `pickup`, `pay`), a read (`layout-save`, `equipment-save`) or an existence probe. That points at the disk, not at CPU work. `layout-save` and `equipment-save` each read one file per call, and that read is where their time goes; whether the read can be avoided is a question for the owner of that code.

## Not yet measured

- DarkRP Next's share of the dedicated server tick with 64 players inside the engine, and network message rates per player: needs a dedicated host with real or bot clients. The load harness measures DarkRP Next's own economy work offline; the probe's network fields record what the editor host sees.
- Economy-lane actions not simulated yet: hunger and stamina updates and property purchases. Prop spawns are in the Building lane.
- s&box `FileSystem.Data` cost (the benchmark uses local disk through the same journal code).
- Frame time on a player machine with focus (Coordinator's local run).
- Q menu, scoreboard and inventory open times: they open on held keys, which the probe can't press without focus.
