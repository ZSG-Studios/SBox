# Backup and restore

Paths below are examples. See [README.md](README.md#the-two-folders-every-script-asks-for) for finding your data root.

## Back up

1. Stop the server for the plainest backup, or add `-Live` to back up while it runs (see "Live backups").
2. Run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Backup-DrnData.ps1 -Source "D:/sbox-server/data/local/darkrp_next" -OutDir "E:/drn-backups" -Label nightly
```

3. Start the server again.

The result is a new folder `E:/drn-backups/drn-data-<UTC time>-nightly/` with:

- `files/`: an exact copy of the data root
- `manifest.json`: size and SHA-256 of every file, the time and the label
- `integrity.txt`: the offline data check of the copy (the same checks as [InstallCheck.md](InstallCheck.md#saved-data))

| Exit code | Meaning |
|---|---|
| 0 | Backup complete, data check clean |
| 2 | Backup complete, but the data check found errors. The backup is a faithful copy of damaged data: keep it, read `integrity.txt`, and don't overwrite older backups |
| 1 | No usable backup. A folder ending `.incomplete` may hold a partial copy; it is never used by restore |

Options: `-Zip` also writes `<folder>.zip`; `-Kind Install -Source <install root>` backs up the game files instead (see [Rollback.md](Rollback.md)); `-Force` runs while s&box processes are running (only when they use a different data folder).

### Scheduling

Windows Task Scheduler can run the backup nightly, between a scheduled server stop and start. Keep at least seven nightly backups and the backup taken before each update. The scripts never prune old backups.

## Restore

1. Stop the server.
2. Restore:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Restore-DrnData.ps1 -Backup "E:/drn-backups/drn-data-20261218-030000-nightly" -Target "D:/sbox-server/data/local/darkrp_next" -Replace
```

3. Run [Test-DrnInstall.ps1](InstallCheck.md), start the server and read its console for load warnings (`[drn.*]`, "Businesses unavailable", "Garage startup rejected" and similar) before letting players in.

What restore does, in order: checks every file against `manifest.json`; runs the data check and refuses errors unless you pass `-AcceptDamaged`; copies into `<target>.restore-<time>-<id>` and checks it again; moves the current data root to `<target>.pre-restore-<time>`; moves the staging copy into place; checks the result. It refuses a non-empty target without `-Replace`, and refuses before copying anything. `-Backup` can also be a `.zip` from `-Zip`.

Everything players did after the backup is gone from the restored data. The `pre-restore` folder still has it: to undo the restore, stop the server and rename that folder back (or back it up and restore it the same way).

## What restore never does

- Restore one folder (`drn_profiles` without `drn_transfers`, one account, one store). The histories cross-reference each other, and a partial restore makes the server refuse to load them. If one account is wrong, fix it through the game's staff tools or restore the whole set.
- Edit, trim or "repair" history files. A missing or changed row is reported, never patched: the server's own load decides, and refuses rather than guess ([JournalReplay.md](../Persistence/JournalReplay.md#recovery-and-qa-handoff)).
- Delete anything.

## Automatic backup before a save-format upgrade (H1-09)

When a new build finds data saved in an older format, it backs that data up once, before anything is migrated.
The backup stays in the data folder and is never deleted automatically.

- **Format stamp:** `drn_format.json` in the data folder holds the save format (`{"Format": 1, ...}`).
  - Data written before stamps existed counts as format 0.
  - An empty folder is a fresh install. It gets the stamp and no backup.
  - The format goes up whenever new code writes data the previous release can't read, or migrates a file on load.
- **The backup:** `drn_backups/pre-upgrade-f<from>-f<to>-<utc>/` holds `files/` (every file of the data folder except `drn_backups/` itself) and `manifest.json` (size and SHA-256 per file).
  - The layout is the same as a `Backup-DrnData.ps1` backup, so `Restore-DrnData.ps1 -Backup <that folder> -Target <data folder> -Replace` verifies and restores it.
  - The server log names the folder, the file count, the size and the time taken.
- **When it can't back up** (for example, a full disk): the server doesn't write the new stamp and doesn't start, so nothing migrates without a way back.
- **When the data is newer than the build** (older code started on newer data): the server refuses to start. Run the matching build, or roll the data back together with the code ([Rollback.md](Rollback.md)).
- **Space:** each upgrade adds one full copy. Delete old `drn_backups/pre-upgrade-*` folders yourself once you no longer need them, with the server stopped.
- **Not copied:** the server's writer claim `drn_writer.lock` (H1-08). It's rewritten every 5 s and isn't data.
- **`Backup-DrnData.ps1` skips `drn_backups/` and `drn_writer.lock`,** so your regular backups don't copy the pre-upgrade backups again, and a live backup never waits on the server's heartbeat. A restored folder has no claim, so the next server to start takes it over. Keep them in mind when you size the data disk.

Status, 2026-12-19:
- **Hook (agreed with Server v2):** `ISceneStartup.OnHostPreInitialize`, on a dedicated host, before the scene loads and before any module reads data. A refusal logs an Error and closes the server.
- **The step itself:** prototyped by Ops in `Tools/Ops/Upgrade/DataFormatGuard.Server.cs`. Until Server moves it into `Code/Roleplay`, no released build takes this backup.
- **Checks:** `Tools/Ops/Tests/Test-UpgradeBackup.ps1` runs the step on copies, covering fresh, upgrade, second start, newer data, damaged stamp and a failed backup, plus a restore round trip. `Rehearse-DrnUpgrade.ps1` step 3b runs it inside a full upgrade and rollback rehearsal.
- **Speed:** 1,778 files (573 KB) took 2.3 s on a dev PC with real-time antivirus.

## Live backups

Add `-Live` to back up while the server runs, with no pause command (Coordinator ruling D-73):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Backup-DrnData.ps1 -Source "D:/sbox-server/data/local/darkrp_next" -OutDir "E:/drn-backups" -Live
```

**Why it's safe.** The histories are written in order and the server recovers from a crash at any instant, including between a transfer intent and its profile rows: [a cut test](../Team/evidence/ops/crash-cuts-bd19f4e-20261219.md) opened 40 of 40 crash points. So a copy of the folder as it was at **one instant** is a valid backup. What breaks a plain copy of a running server is mixing instants (a newer file copied, an older one it depends on missed) or catching a file half-written. `-Live` copies everything, then repeats short passes: list every file's size and write time, copy only what's new or changed, wait until the pass has lasted at least `-MinQuietMs` (default 1000 ms), and list again. The first pass in which nothing changed is the folder at one instant. `-MinQuietMs` only has to be longer than writing one file; keep the default.

**What you'll see.** `Live snapshot: consistent on pass N (quiet window ... ms)`, then the usual manifest and data check. `manifest.json` records the passes and the quiet window. On a very busy server it may take several passes; after `-LiveAttempts` (default 200) passes with no quiet window it fails, renames the folder `.incomplete` and keeps nothing usable: try again at a quieter time.

**Tested** by `Tools/Ops/Tests/Test-LiveBackup.ps1`: the 64-player load harness writes at real pace (and at 5× pace) while live backups and, as a control, plain copies are taken; every backup is then cold-opened (all 64 accounts, a full journal replay) and data-checked. Results: [evidence/ops](../Team/evidence/ops). The writer there is the offline harness, not sbox-server with real clients. `-Live` covers data only; back up the install with the server stopped or from the release files.

New saved folders may appear as modules are added. That's why backup copies the whole data root, not a list; the data check lists any folder it doesn't know as "not checked by this tool", and it is still in the backup.
