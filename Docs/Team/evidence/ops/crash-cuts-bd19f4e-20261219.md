# Crash-point cuts: does the journal open at any instant?

2026-12-19, harness data from `Tools/Ops/Load/Run-DrnLoad.ps1 -Players 64 -Minutes 5` on bd19f4e (+ working-tree harness): 393 files, 104 transfers. Files ordered by write time; for each of the last 40 positions k, a copy holding only the first k files (the data as a crash or a point-in-time copy at that instant would leave it) was cold-opened with the harness's `--verify` (every account, full replay).

Result: **40 of 40 cuts open 64/64 accounts**, including cuts between a transfer intent and its profile rows. A point-in-time copy is therefore a valid backup; what a live copy must avoid is a mix of instants (a later file without an earlier one) and half-written files.

| k | next file not included | result |
|---:|---|---|
| 353 | drn_profiles/76561190000000048/5.json | opens 64/64 |
| 354 | drn_transfers/89.json | opens 64/64 |
| 355 | drn_profiles/76561190000000021/7.json | opens 64/64 |
| 356 | drn_profiles/76561190000000052/6.json | opens 64/64 |
| 357 | drn_profiles/76561190000000015/9.json | opens 64/64 |
| 358 | drn_profiles/76561190000000028/6.json | opens 64/64 |
| 359 | drn_profiles/76561190000000010/9.json | opens 64/64 |
| 360 | drn_profiles/76561190000000013/7.json | opens 64/64 |
| 361 | drn_profiles/76561190000000042/9.json | opens 64/64 |
| 362 | drn_profiles/76561190000000018/7.json | opens 64/64 |
| 363 | drn_transfers/90.json | opens 64/64 |
| 364 | drn_transfers/91.json | opens 64/64 |
| 365 | drn_profiles/76561190000000034/5.json | opens 64/64 |
| 366 | drn_profiles/76561190000000036/7.json | opens 64/64 |
| 367 | drn_transfers/92.json | opens 64/64 |
| 368 | drn_profiles/76561190000000041/10.json | opens 64/64 |
| 369 | drn_transfers/93.json | opens 64/64 |
| 370 | drn_transfers/94.json | opens 64/64 |
| 371 | drn_profiles/76561190000000035/9.json | opens 64/64 |
| 372 | drn_profiles/76561190000000036/8.json | opens 64/64 |
| 373 | drn_profiles/76561190000000050/7.json | opens 64/64 |
| 374 | drn_profiles/76561190000000050/8.json | opens 64/64 |
| 375 | drn_profiles/76561190000000004/4.json | opens 64/64 |
| 376 | drn_transfers/95.json | opens 64/64 |
| 377 | drn_transfers/96.json | opens 64/64 |
| 378 | drn_transfers/97.json | opens 64/64 |
| 379 | drn_profiles/76561190000000059/3.json | opens 64/64 |
| 380 | drn_profiles/76561190000000026/8.json | opens 64/64 |
| 381 | drn_profiles/76561190000000048/6.json | opens 64/64 |
| 382 | drn_profiles/76561190000000053/7.json | opens 64/64 |
| 383 | drn_profiles/76561190000000010/10.json | opens 64/64 |
| 384 | drn_transfers/98.json | opens 64/64 |
| 385 | drn_profiles/76561190000000061/8.json | opens 64/64 |
| 386 | drn_profiles/76561190000000007/9.json | opens 64/64 |
| 387 | drn_transfers/99.json | opens 64/64 |
| 388 | drn_profiles/76561190000000022/4.json | opens 64/64 |
| 389 | drn_transfers/100.json | opens 64/64 |
| 390 | drn_transfers/101.json | opens 64/64 |
| 391 | drn_transfers/102.json | opens 64/64 |
| 392 | drn_transfers/103.json | opens 64/64 |

Limits: profiles and transfer journal only (what the harness writes); not engine storage; a whole missing file at a cut, not a half-written one.
