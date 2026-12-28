# CORE-06 through CORE-08 · Journal measurements

Run from the project root with .NET 11 in PowerShell.

```powershell
dotnet run --project ServerTests/Gameplay --artifacts-path "$env:TEMP/drn-gameplay" -c Release
dotnet run --project ServerTests/Gameplay --artifacts-path "$env:TEMP/drn-gameplay" -c Release -- --benchmark
```

## Method

Each sample seeds two opening balances, N transfers and N ordinary credits per account outside the timed region. The benchmark exercises the production journal, JSON validation and session operations against strings in memory. After warmup it reports medians of nine fresh samples. The first login on a new store measures restart recovery. The second login opens the linked peer. The first transfer posts one unit and the repeat sends one unit back under a fresh receipt. A retry reuses the first receipt after the reverse payment and must fail.

## Results

Times in milliseconds from one baseline run before CORE-07 and one indexed run after CORE-08. Each cell shows baseline → indexed.

| N | Restart | Peer login | First transfer | Repeat transfer | Retry |
|---:|---:|---:|---:|---:|---:|
| 0 | 0.009 → 0.004 | 0.006 → 0.005 | 0.033 → 0.015 | 0.048 → 0.014 | 0.032 → 0.002 |
| 32 | 0.639 → 0.515 | 0.624 → 0.032 | 0.607 → 0.060 | 0.637 → 0.048 | 0.420 → 0.011 |
| 256 | 5.089 → 4.865 | 4.585 → 0.332 | 5.235 → 0.316 | 4.979 → 0.318 | 3.157 → 0.111 |
| 1024 | 17.410 → 20.498 | 19.168 → 1.224 | 20.377 → 1.078 | 18.683 → 1.109 | 13.638 → 0.368 |

At N = 1024 the repeat transfer still read 3,076 files. JSON decoding fell from 3,076 rows to one. Current-thread allocation per repeat fell from 5,063.8 KiB to 742.7 KiB. Cold recovery still decoded all 3,074 rows. It took longer on the final run and allocated 5,272.9 KiB versus 5,056.3 KiB before indexing. Timings vary, so the regression suite checks decoded rows and resulting balances instead of elapsed time.

## Integrity and limits

- The single writer compares filenames and complete text on every access to the relevant records. Warm operations avoid rebuilding unchanged entries. Same-length edits, missing rows and conflicting postings fail closed. Ambiguous appends require replay from storage. A restart creates fresh indexes.
- The global transfer index retains intent texts, postings and peer links. Account indexes retain credit texts, receipts and balances. The account cache clears at 256 entries. Large linked groups can cause repeated rebuilds. Memory grows with journal length.
- Global intents and linked credit files still require linear synchronous reads. The engine filesystem offers no reliable generation counter for these records. A corrupt global intent blocks recovery until repaired. Keep both journal directories together. A complete tail removed before a cold start can be indistinguishable from a shorter valid journal.
- These measurements exclude process startup, disk latency, engine I/O, RPCs and multiple simultaneous players. Temporary OS files exercise restart correctness separately. Measure on a disposable dedicated server before setting operational limits. No transfer command is enabled.
