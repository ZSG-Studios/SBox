# Operations

How a server owner backs up, restores, rolls back, checks an install and measures performance. Owner: Ops & Performance. Scripts: [Tools/Ops](../../Tools/Ops). They run in Windows PowerShell 5.1 (built into Windows) and PowerShell 7.

| Task | Script | Guide |
|---|---|---|
| Back up server data or the game install | `Backup-DrnData.ps1` | [Backup.md](Backup.md) |
| Restore a backup | `Restore-DrnData.ps1` | [Backup.md](Backup.md#restore) |
| Save a rollback point before an update, roll back | `New-DrnRollbackPoint.ps1`, `Invoke-DrnRollback.ps1` | [Rollback.md](Rollback.md) |
| Check files, configuration and saved data | `Test-DrnInstall.ps1` | [InstallCheck.md](InstallCheck.md) |
| Update, rollback and backup on the local dedicated server (H1-17, U5-64) | the scripts above, on Platform's local server | [DedicatedRehearsal.md](DedicatedRehearsal.md); scripted: `Invoke-DrnServerRehearsal.ps1` |
| Performance budgets and measurement | `Perf/Measure-DrnServerCost.ps1`, `Perf/Invoke-DrnPerf.ps1`, `Perf/Show-DrnPerf.ps1` | [Performance.md](Performance.md) |
| Check install hashes, backup and rollback against a release candidate and real server data, on copies | `Test-DrnCandidate.ps1` | [InstallCheck.md](InstallCheck.md) |
| 64-player economy and building load, offline | `Load/Run-DrnLoad.ps1 [-Lane Building]` | [Performance.md](Performance.md#64-players-economy-load-toolsopsload), [LoadAndUpgrade.md](LoadAndUpgrade.md) |
| Rehearse an upgrade and its rollback on copies | `Rehearse-DrnUpgrade.ps1` | [Rollback.md](Rollback.md), [LoadAndUpgrade.md](LoadAndUpgrade.md) |
| Automatic backup before a save-format upgrade (server startup, H1-09) | `Upgrade/DataFormatGuard.Server.cs` (prototype), `Tests/Test-UpgradeBackup.ps1` | [Backup.md](Backup.md#automatic-backup-before-a-save-format-upgrade-h1-09) |

Run any script with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/<Script>.ps1 <parameters>
```

## The two folders every script asks for

- **Install root**: the game folder that holds `darkrp_next.sbproj`, `Code`, `Assets`, `Localization` and `ProjectSettings`.
- **Data root**: the folder the server sees as `FileSystem.Data`. On a dedicated server this is normally `data/<org>/<ident>` inside the s&box server folder (for this project, `data/local/darkrp_next`). You've found it when it holds a `darkrp` folder with your configuration files and `drn_*` folders with saved history. Every configuration guide in [Docs/Configuration](../Configuration) gives paths relative to this folder.

What the data root holds:

| Folder | What it is | Written by |
|---|---|---|
| `darkrp/` | Operator configuration (`settings.json`, `needs.json`, `maps/<id>.json`, `npcs/`, `stores/`, `services/`, `government/`, …) | You, and a few host commands |
| `drn_profiles/<account>/` | Account rows: balances, receipts | Server |
| `drn_transfers/` | Payment journal, one file per transfer, numbered from 0 | Server |
| `drn_property/{titles,intents,funds,checkpoint}` | Property ownership and purchase journals | Server |
| `drn_layouts`, `drn_equipment`, `drn_item_favorites`, `drn_item_returns` | Hotbar layouts, equipment, favourites and dropped items not yet back in a profile (two digest-checked slots per account) | Server |
| `drn_business`, `drn_city_budget` | Businesses and the Mayor's budget, one file per revision | Server |
| `drn_addon_limits` | The add-on tools' limits set by staff (one row for the server, two digest-checked slots) | Server |
| `drn_stores`, `drn_vehicles` | Store stock rows and owned vehicles | Server |
| `drn_format.json`, `drn_backups/` | Save-format stamp, and the backups the server takes before a format upgrade (H1-09; never deleted automatically, skipped by `Backup-DrnData`) | Server |
| `drn_writer.lock` | The running server's claim on this folder (H1-08): instance id and time, rewritten every 5 s. Not data: backups skip it, and a restored folder has none. A server started within 20 s of stopping another on the same folder refuses payments and saves until the old claim is 20 s old, then takes it over (Server bd868bad); wait 20 s if you want no refused writes | Server |

**These folders are one set.** A payment writes its transfer file and both accounts' rows; restoring one folder from a different time than another breaks the history and the server refuses to load it ([JournalReplay.md](../Persistence/JournalReplay.md)). The scripts always copy and restore the whole data root.

## Safety rules the scripts follow

- **Stop the server first.** Backup and restore refuse while `sbox-server`, `sbox-dev` or `sbox` is running. `-Force` skips only that check (use it when those processes serve a different data folder). A backup also hashes the source before and after copying and fails if anything changed.
- **Nothing is deleted.** Restore copies into a staging folder, checks it, then moves what was there aside (`<data>.pre-restore-<time>`, or `<install>/.drn-pre-restore-<time>/`). Delete those yourself once the server runs well.
- **Every copy is checked.** Each backup has a `manifest.json` with the size and SHA-256 of every file. Restore refuses a backup that no longer matches it.
- **Damaged data is still backed up**, but restore refuses it without `-AcceptDamaged`.
- Backups contain player account data. Keep them private.

## Self-test

`Tools/Ops/Tests/Test-Ops.ps1` builds fixture data and installs under `.data_drn\runs\ops\selftest` and runs every script against them, including tampered backups and damaged data and live backups of a folder that is being written (50 checks). It never touches a real data folder.

`Tools/Ops/Tests/Test-CrashCuts.ps1 -Data <harness data folder> -Commit <sha>` checks that the journal cold-opens at any instant of a load run: it copies only the files written before each of 40 points (placed between files with different write times) and opens every account. Evidence: `Docs/Team/evidence/ops/crash-cuts-*.md`.
