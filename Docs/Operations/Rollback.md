# Rollback

Two kinds of rollback: a **bad update** (new game files misbehave) and **bad data** (a mistake or damage in the saved data). Both use the same verified, nothing-deleted restore as [Backup.md](Backup.md).

## Before every update: save a rollback point

With the server stopped:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/New-DrnRollbackPoint.ps1 -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next" -OutDir "E:/drn-rollback" -Label before-update
```

This writes `E:/drn-rollback/rollback-<UTC time>-before-update/` with an install backup, a data backup and `point.json` (time, label, the git commit when the install is a git checkout, and whether the data check was clean). Exit code 2 means the data already had errors before the update: fix or investigate those first, or you'll be unable to tell what the update broke.

Then update, run [Test-DrnInstall.ps1](InstallCheck.md) against the new install, and start the server. Optionally pass `-Manifest <point>/drn-install-*/manifest.json` to a later install check to see exactly which files the update changed.

## Roll back a bad update

Stop the server, then:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Invoke-DrnRollback.ps1 -Point "E:/drn-rollback/rollback-20261218-120000-before-update" -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next"
```

It restores the data first, then the install. If the data step fails, nothing was changed. If the install step fails, the data was already rolled back: the script says where the previous data was moved, and you rerun with `-InstallOnly` once the install problem is fixed. The current install's `.sbproj`, `Code`, `Assets`, `Localization` and `ProjectSettings` move into `<install>/.drn-pre-restore-<time>/` (build output such as `Code/obj` moves with them and is rebuilt), and the current data moves to `<data>.pre-restore-<time>`.

**Play after the update is lost** from the restored data, because it may contain records the older version cannot read.

### Keeping today's data: `-InstallOnly`

`-InstallOnly` puts the old game files back and keeps the data. It is safe only when the update you're undoing wrote no new record formats. Read the update's notes (or `Docs/Architecture.md` and `Docs/Persistence/` in its commit range) for new `Version` values or new `drn_*` folders. If it did add one, the older server meets a record it doesn't know and refuses to load that history (it fails closed; it never guesses). In that case either roll back the data too, or roll forward to a fixed update.

Since the save-format stamp (H1-09), pass `-DataRoot` with `-InstallOnly`. The script compares the data's `drn_format.json` with the format the old build writes, and refuses when the data is newer, because that server would refuse to start. Builds from before the stamp count as format 1. Format 2 began at 590b6623 (processing, profile rows v9). Either roll the data back too, or restore the server's own `drn_backups/pre-upgrade-*` copy, which it took on the upgrade.

To answer this by measurement instead of reading notes, rehearse the release pair on copies first: `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Rehearse-DrnUpgrade.ps1 -From <installed commit> -To <new commit>`. It writes old data with the old code, upgrades, lets the new code read and write it, then checks whether the old code still opens what the new code wrote ("Install-only rollback check": YES or NO), and finally rolls back and checks the result byte for byte. It covers account profiles and the transfer journal under load; other data only through the offline data check. See [LoadAndUpgrade.md](LoadAndUpgrade.md).

After any rollback, run `Test-DrnInstall.ps1`, start the server and read its console before opening it to players.

## Roll back bad data only

For a data mistake under an unchanged install (a wrong configuration file, an operator error), restore the most recent good backup:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Invoke-DrnRollback.ps1 -Point "<rollback point>" -DataRoot "<data root>" -DataOnly
```

or `Restore-DrnData.ps1` with a nightly backup ([Backup.md](Backup.md#restore)). A configuration file alone (`darkrp/*.json`) can simply be copied back from the backup's `files/darkrp/`; it is not part of the history set. Use the host's reload command for that file (listed in each [configuration guide](../Configuration/README.md)) instead of restarting.

## Undo a rollback

The moved-aside folders are complete copies. Stop the server, back them up with `Backup-DrnData.ps1` (`-Kind Install` for the `.drn-pre-restore-*` folder) and restore them like any backup, or rename them back by hand.

## Verified

`Tools/Ops/Tests/Test-Ops.ps1` rehearses this on fixtures in `%TEMP%`: rollback point, a "bad update" that changes and adds code files and writes a new-format transfer row, full rollback (install and data byte-identical to the point; the bad update and build output kept aside), and a `-DataOnly` rollback. It has not yet been rehearsed on a real dedicated server with a real update; that is a Coordinator-run check on a private local server.
