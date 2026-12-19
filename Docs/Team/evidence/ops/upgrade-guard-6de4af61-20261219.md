# H1-09 placed guard (6de4af61) checked by Ops, 2026-12-19

Server v2 placed DataFormatGuard at Code/Roleplay/Core/Server/DataFormatGuard.Server.cs (6de4af61), copied from Ops 88fda353.
Engine-free checks; the call from ISceneStartup.OnHostPreInitialize on a real dedicated host is not exercised here.

## Test-UpgradeBackup.ps1 -Guard <6de4af61 Core file>, 64-player harness data (1,778 files)
- **5 of 11 pass.** The Core copy predates Ops adde39dc, so it copies drn_writer.lock. With a claim rewritten every 100 ms
  during the backup, the source re-check reports "changed during the backup", the start is refused, and the later checks
  fail as a consequence (the one-backup, restore and second-start checks).
- **Same file plus the one skip from adde39dc** (drn_writer.lock at the data root left out of Collect): **11 of 11 pass**,
  backup 1,919 ms.
- Real-world exposure: low. A server's own claim is not written yet at OnHostPreInitialize. It matters when a second server
  is beating on the same folder: the start is still refused (correctly), but with a misleading reason, and a stale claim
  would be copied into every backup. Asked Server v2 to add the skip.

## Rehearse-DrnUpgrade.ps1 -From facf3ac7 -To 6de4af61 -Players 16 -Minutes 5 (step 3b uses the Core file)
- PASS Old install and data: install = facf3ac7; data written by facf3ac7 code: restart 24.5 ms; transfers 25; errors 0; wall 3.6 s
- PASS Upgrade backup: rollback-20261219-062244-upgrade; data check clean: True
- PASS Upgrade: install = 6de4af61; 123 install files differ from facf3ac7; Test-DrnInstall exit 0
- PASS New server start: pre-upgrade backup (H1-09): guard: 6de4af61's Code/Roleplay/Core/Server/DataFormatGuard.Server.cs; pre-upgrade-f0-f1-20261219-062501 holds 305 files, identical to the upgrade point, restores with Restore-DrnData; a second start adds none
- PASS New code (6de4af61) reads old data: verify: 16/16 accounts opened in 137 ms; 0 failures
- PASS New code (6de4af61) writes: transfers 24; errors 0; wall 1.3 s; data check exit 0
- PASS Install-only rollback check: YES: facf3ac7 opens the data 6de4af61 wrote, so -InstallOnly keeps today's data (verify: 16/16 accounts opened in 1628 ms; 0 failures)
- PASS Rollback: install and data match the upgrade backup byte for byte (6380 + 305 files); new state kept aside; verify: 16/16 accounts opened in 90 ms; 0 failures
- REHEARSAL PASS (%TEMP%\drn-ops\rehearsal-facf3ac7-6de4af61-20261219-062209)

Root listing with "" as the data root works for the engine-free FileSystem.Data stand-in. Not yet confirmed on a real
dedicated server.