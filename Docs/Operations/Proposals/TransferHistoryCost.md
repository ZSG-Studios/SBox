# Proposal: payment cost that doesn't grow with history

Status: steps 1–3 **on main** in 4c48a3c (Server v2, D-78), measured in [Performance.md](../Performance.md): payment reads at 1,024 transfers 3,075 → 1; 64-player load reads per operation ~700 → 1. Step 4 not done; the measurements recommend it (directory listings are the cost that still grows with history), and recommend budgeting the rolling verifier per second rather than per tick. Originally a proposal from Ops & Performance to Server v2 (owner of `Code/Roleplay/Core`), 2026-12-19. The Coordinator ruled the rolling verifier delay acceptable (2026-12-19, [Rulings.md](../../Team/Rulings.md)); Server v2 owns the implementation.

## Problem

Every payment re-reads every transfer file and every cached profile row of the accounts it touches, and compares each byte for byte with what the writer already verified this session ([JournalReplay.md](../../Persistence/JournalReplay.md#what-the-index-proves)). Reads per payment are about the size of the whole history, so cost grows linearly:

| Transfers | Payment (append) median | Reads per payment |
|---:|---:|---:|
| 256 | 0.40–0.42 ms | 771 |
| 1,024 | 2.83–5.42 ms | 3,075 |

At this rate a payment passes the 4 ms budget ([Performance.md](../Performance.md#server-dedicated-host-tickrate-50-so-20-ms-per-tick)) at roughly 750–1,450 transfers and costs tens of milliseconds (missed ticks) at 10,000, which a busy city reaches in days. Login and receipt retries grow the same way.

## Prototype measurement

In a throwaway copy of efb3e10 (`%TEMP%/drn-ops/proto-efb3e10`, never on main), two lines changed:

- `TransferJournal.Replay`: for an index below `contents.Count` (already verified by this writer this session), `continue` without reading the file. The file name is still required to exist.
- `ProfileJournal.Replay`, cached account: keep `files.Contains( name )`, drop `Read( ... ) != json`.

QA's Gameplay benchmark (`--benchmark`, medians of 9, same PC, Release):

| 1,024 transfers | Today (ab8a616) | Prototype | Reads today → prototype |
|---|---:|---:|---:|
| Payment (append) | 2.830 ms | 0.884 ms | 3,075 → 1 |
| Repeat payment | 1.953 ms | 0.713 ms | 3,076 → 1 |
| Warm login | 2.310 ms | 0.678 ms | 3,074 → 0 |
| Receipt retry | 0.703 ms | 0.283 ms | 1,026 → 0 |
| Cold restart | 70.6 ms | 64.4 ms | 3,074 → 3,074 (unchanged by design) |

The remaining ~0.9 ms still grows with history (0.21 ms at 256): directory listing (`Files( directory )`) and in-memory checks per payment. A writer-maintained name set would remove most of it (step 4 below).

The Gameplay suite fails on the prototype at `SamplerChecks.cs:108` ("unexpected sampler work"), which pins today's exact read counts. That is expected: those checks encode the current design and would change with it. The runner stops at the first failure, so other pinned checks may follow.

## What changes, and what it costs in safety

Today a byte edit to an old file **while the server runs** is caught at the next payment touching it. With the prototype alone it would be caught only at the next restart. The proposal keeps detection, bounded in time instead of per payment:

1. **Cold paths unchanged.** Startup, `ReplayCold`, first login after a restart and every recovery after a failed write keep the complete byte-for-byte validation.
2. **Warm path trusts what this writer verified this session.** A payment reads only rows it hasn't verified (the new suffix) and checks that every expected file name still exists.
3. **Rolling verifier.** Each server tick, re-read and compare the next K verified rows (transfers, then profile rows), wrapping around. With K = 32, a 1,024-transfer, 2,048-row history is fully re-checked about every 96 ticks (≈ 2 s at 50 ticks); the prototype's per-row read cost puts that near 30 µs per tick. A mismatch takes today's fail-closed path (stop spending, `RosterBlocked`, log), so tampering is still caught, within seconds instead of at the next payment.
4. **Writer-maintained name sets** instead of listing directories per payment (the writer creates every row; the rolling verifier also checks the listing).
5. **Tests**: re-pin the read counts; add checks that an interior edit is caught within N/K ticks, that a restart still validates everything, and that a failed write still invalidates the warm cache.

**Trust question for the Coordinator:** the window between an on-disk edit and its detection grows from "the next payment" to "at most a few seconds". Editing those files needs write access to the server's data folder, which already allows replacing the server's code. I think that window is acceptable; it is a policy call, not mine.

## Data and rollback

No data format change, no migration. Rolling back is a code-only rollback, the safe `-InstallOnly` case in [Rollback.md](../Rollback.md#keeping-todays-data--installonly).

## Reproduce

```powershell
# today
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Measure-DrnServerCost.ps1
# prototype: apply the two edits above in a git archive copy, then from that folder
dotnet run --project ServerTests/Gameplay --artifacts-path "$env:TEMP/drn-ops/gameplay-proto" -c Release -- --benchmark
```
