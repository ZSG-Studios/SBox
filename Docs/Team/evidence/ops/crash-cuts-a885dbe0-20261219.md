# Crash-point cuts on a885dbe0

2026-12-19, harness data from `Run-DrnLoad.ps1` on a885dbe0 (1778 files; last 400 skipped). Files ordered by last write time; cuts only between groups of equal write time (file times resolve to about 1 ms, and a cut inside a group is not a real instant). Each cut is a copy holding only the files written before it, cold-opened with the harness's `--verify`. Made by `Tools/Ops/Tests/Test-CrashCuts.ps1`.

Result: **40 of 40 cuts open.**

| k | next file not included | result |
|---:|---|---|
| 739 | drn_profiles/76561190000000010/13.json | opens 64/64 |
| 754 | drn_profiles/76561190000000053/12.json | opens 64/64 |
| 766 | drn_transfers/218.json | opens 64/64 |
| 780 | drn_profiles/76561190000000006/16.json | opens 64/64 |
| 796 | drn_profiles/76561190000000002/12.json | opens 64/64 |
| 810 | drn_profiles/76561190000000013/16.json | opens 64/64 |
| 824 | drn_profiles/76561190000000026/25.json | opens 64/64 |
| 840 | drn_profiles/76561190000000041/20.json | opens 64/64 |
| 859 | drn_profiles/76561190000000059/12.json | opens 64/64 |
| 876 | drn_profiles/76561190000000063/13.json | opens 64/64 |
| 887 | drn_transfers/239.json | opens 64/64 |
| 903 | drn_profiles/76561190000000016/10.json | opens 64/64 |
| 917 | drn_transfers/251.json | opens 64/64 |
| 934 | drn_transfers/255.json | opens 64/64 |
| 949 | drn_profiles/76561190000000050/19.json | opens 64/64 |
| 962 | drn_transfers/268.json | opens 64/64 |
| 976 | drn_profiles/76561190000000024/16.json | opens 64/64 |
| 992 | drn_profiles/76561190000000035/19.json | opens 64/64 |
| 1008 | drn_profiles/76561190000000016/15.json | opens 64/64 |
| 1021 | drn_profiles/76561190000000039/28.json | opens 64/64 |
| 1037 | drn_profiles/76561190000000045/18.json | opens 64/64 |
| 1053 | drn_profiles/76561190000000054/18.json | opens 64/64 |
| 1067 | drn_transfers/309.json | opens 64/64 |
| 1084 | drn_profiles/76561190000000036/20.json | opens 64/64 |
| 1099 | drn_transfers/322.json | opens 64/64 |
| 1113 | drn_profiles/76561190000000007/25.json | opens 64/64 |
| 1129 | drn_profiles/76561190000000016/17.json | opens 64/64 |
| 1145 | drn_profiles/76561190000000018/19.json | opens 64/64 |
| 1164 | drn_profiles/76561190000000058/28.json | opens 64/64 |
| 1179 | drn_profiles/76561190000000005/16.json | opens 64/64 |
| 1192 | drn_transfers/359.json | opens 64/64 |
| 1208 | drn_profiles/76561190000000013/22.json | opens 64/64 |
| 1225 | drn_profiles/76561190000000030/24.json | opens 64/64 |
| 1242 | drn_profiles/76561190000000047/26.json | opens 64/64 |
| 1257 | drn_profiles/76561190000000062/26.json | opens 64/64 |
| 1274 | drn_profiles/76561190000000030/26.json | opens 64/64 |
| 1287 | drn_profiles/76561190000000044/25.json | opens 64/64 |
| 1303 | drn_transfers/373.json | opens 64/64 |
| 1316 | drn_profiles/76561190000000054/22.json | opens 64/64 |
| 1333 | drn_transfers/384.json | opens 64/64 |
