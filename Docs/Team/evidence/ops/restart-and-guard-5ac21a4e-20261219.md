# H1-08 quick restart and H1-09 guard at 5ac21a4e (after Server bd868bad), 2026-12-19

Engine-free (Load.Economy and Upgrade.Guard harnesses compile the production Core files; FileSystem.Data maps to a real
folder under %TEMP%). Not a dedicated server: the OnHostPreInitialize call and the root listing with "" stay unconfirmed there.

## H1-09: Test-UpgradeBackup.ps1 -Guard <5ac21a4e Core/Server/DataFormatGuard.Server.cs>
- **11 of 11 pass** on 64-player harness data (1,778 files, backup 1,115 ms), including a writer claim rewritten every
  100 ms during the backup: skipped, and the source re-check holds. Record: upgrade-backup-20261219-062743.md.
- Harness change (Ops): Upgrade.Guard.csproj also compiles DrnWriterLock*.Server.cs from the guard's own folder, since the
  Core guard names DrnWriterLock.Path. Without it the Core file did not build (also reported by QA v2).

## H1-08: quick restart on one data folder (Load.Economy at 5ac21a4e, 16 players)
1. Run 1 on a fresh folder: 24 of 24 payments, claim written.
2. Run 2 started right after on the same folder (claim under 20 s old): all 24 payments refused, as designed.
3. A foreign claim planted 15 s old, then a 20.8 s real-time run (--pace 12): early writes refused, then the process took
   the claim over (lock owner changed to the new instance) and writes resumed: withdraw 4 of 4, give cash 1 of 1, deliveries
   2 of 5 succeeded afterwards. Afterwards: verify 16/16 accounts open, 0 failures; Test-DrnInstall data check 0 errors.
- Not separately timed per operation: the run shows refusals before and successes after the takeover, not the exact second.
- Not done by Server (their call, no reliable shutdown hook): releasing the claim on a clean shutdown. A restart within 20 s
  still refuses writes until the old claim is 20 s old.