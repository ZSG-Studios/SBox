# Update, rollback and backup on the local dedicated server

Status rows: H1-17 (updates and rollback tested), U5-64 (backup, rollback and installation against the candidate), and the dedicated-host half of H1-08 and H1-09.

This is the real-engine version of [Rehearse-DrnUpgrade.ps1](../../Tools/Ops/Rehearse-DrnUpgrade.ps1), which runs only on engine-free copies. It uses Platform & Release's disposable local server ([LocalMultiplayer.md](../Release/LocalMultiplayer.md)). That server's data goes to `<engine>/data/local/drnlocalmp/`, never to darkrp_next's data or `.drn-data`. Every step below touches only that test folder and Platform's staged copies under `%TEMP%\drn-platform\localmp\`.

## Scripted run

`Invoke-DrnServerRehearsal.ps1 -From <old commit> -To HEAD -Record` starts the old build, backs up its data, updates, checks, restores the data and starts the old build again, printing PASS or FAIL for each. The steps below remain for a run by hand, where a player joins and looks. Tested against a stand-in server only.

## Before you start
- **Who runs it:** Ops, or the Coordinator in its local run. One client (A) is enough. Steps 3 and 7 need A to join, which is a real client (Start-LocalClient.ps1).
- **Two commits:**
  - `NEW` is the candidate (HEAD).
  - `OLD` is the newest commit before the last `DataFormatGuard.CurrentFormat` bump whose `Assets/` equals NEW's, so the same compiled resources serve both. Check with `git diff --quiet OLD NEW -- Assets`. Format 2 began at 590b6623.
  - If no such commit exists, use any older commit with equal `Assets/`. The format steps (4–5) then show "format N -> N" only; say so in the result.
- **Staging an older commit:** `Start-LocalServer.ps1 -Commit <sha>`. Compiled resources are matched against that commit's own sources.
- **Variables:**
  - `$D = <engine>/data/local/drnlocalmp`
  - `$OldStage` and `$NewStage` are Platform's stage folders.
  - `$Out = .data_drn\runs\ops\dedicated`

## Steps
| # | Do | Pass rule |
|---|---|---|
| 1 | Delete or rename `$D` (test data only). `Start-LocalServer.ps1 -Start -Commit OLD` | `game.load success`. A fresh folder gets `drn_format.json` with `"Format": <OLD's format>`. The log has "New data folder: save format N" (only if OLD has the guard) and "Data folder claimed by this server" |
| 2 | A joins, takes a job, deposits cash at an ATM, buys one item at the shop, then leaves. Note A's cash, bank and inventory | the purchase and payment succeed |
| 3 | While the server runs: `Tools/Ops/Backup-DrnData.ps1 -Source $D -OutDir $Out -Label live -Live` | `BACKUP OK`, consistent on some pass. `drn_writer.lock` isn't in the backup |
| 4 | `Start-LocalServer.ps1 -Stop`. Then `Tools/Ops/New-DrnRollbackPoint.ps1 -InstallRoot $OldStage -DataRoot $D -OutDir $Out -Label before-update` | point created, data check clean |
| 5 | `Start-LocalServer.ps1 -Start -Commit NEW` within 20 s of the stop in step 4 | **H1-09 on a real host:** the log says "Saved data upgraded from format X to Y. Backup of the previous data: drn_backups/pre-upgrade-fX-fY-…". `$D/drn_backups/` holds one folder whose `files/` lists the whole data folder (this confirms the root listing with ""; if it's empty, tell Server). **H1-08:** writes may be refused for up to 20 s, then "claim went stale … Writes resume" |
| 6 | `Tools/Ops/Restore-DrnData.ps1 -Backup $D/drn_backups/<that folder> -Target $Out/restored-pre-upgrade` | `RESTORE OK`, data check clean |
| 7 | A joins NEW | cash, bank and inventory are as noted in step 2. A payment works |
| 8 | Stop, start NEW again | no second pre-upgrade backup |
| 9 | Stop. `Tools/Ops/Invoke-DrnRollback.ps1 -Point <point> -InstallRoot $NewStage -DataRoot $D -InstallOnly` | if the format changed: refused ("today's data is save format Y…"), nothing changed. If it didn't: allowed |
| 10 | `Tools/Ops/Invoke-DrnRollback.ps1 -Point <point> -InstallRoot $NewStage -DataRoot $D`, then start the restored install (`$NewStage` now holds OLD; start it as Platform's script allows) | install and data back at the point, today's kept aside. A sees the step-2 state |
| 11 | While it runs, start a second server on the same `$D` (`Start-LocalServer.ps1 -Instance two -Start`) | the second server logs "Another DarkRP Next server is using this data folder" and refuses payments. The first is unaffected |
| 12 | `Tools/Ops/Test-DrnInstall.ps1 -InstallRoot <running stage> -DataRoot $D` | `INSTALL CHECK OK` |

Record the server log lines for steps 1, 5, 8 and 11, plus each script's last line, in `Docs/Team/evidence/ops/dedicated-<OLD>-<NEW>-<utc>.md`.

## Not covered here
- 64 real clients, tick share and network rates (H1-16, D-80): this run has one or two clients. Note the tick and HostStats only as a single-client baseline.
