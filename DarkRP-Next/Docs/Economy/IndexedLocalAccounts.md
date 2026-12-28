# Indexed local accounts and the economy

CORE-123–125 · QA-HOST · Offline simulation

The application accepted both synthetic local accounts and restored their distinct balances after a process restart. This verifies the profile and payment rules once the connection supplies the expected ID. Dedicated transport, actual host identity assignment, native DATA mounts and private UI delivery remain pending under the [one-PC QA procedure](../QA/Runbook.md#one-pc-indexed-local-clients-qa-131).

## Identity assumptions

In the inspected engine source, `Sandbox.Engine/Application.cs` reads `-joinlocal` and `+instanceid` (default 1). For a joining local client with a positive index, `Sandbox.Engine/Utility/Steam.cs` assigns `BaseFakeSteamId + LocalInstanceId`. Dedicated server initialization takes its own branch. These two values are synthetic.

| Client | Fixed index | Expected decimal account |
| --- | ---: | --- |
| A | 1 | `90071996842377217` |
| B | 2 | `90071996842377218` |

Keep IDs as decimal text or 64-bit integers throughout QA. Both exceed the safe integer range of a double. Omitting both indices can select the same default twice. Persona names can vary. Compare each host-observed account with its owner's private payment reply and use the full observed account when quoting.

Engine `UserInfo.Local` sources the ID from Utility.Steam, `ConnectionInfo.Update` copies it and `Connection.SteamId` uses connection info or a fallback. The engine marks the synthetic range as fake for features such as avatar loading. No local-only exclusion was found in the inspected application admission, transfer or salary paths. The GameLoop achievement comparison occurs after opening a profile and does not gate it.

On activation the server calls `GameManager.OpenProfile`. It requires loaded settings, Characters enabled and a registered connection. `Profiles.Open` checks a positive long account, nonempty session, exclusive ownership, valid stored profile and availability. Readiness requires the same connection object and account. Payment target parsing accepts up to 19 decimal digits with no leading zero and requires a ready online recipient. Salary scheduling uses a long account and a separate session. Its floating-point limit applies to time.

## Disposable reproduction and results

Three independent .NET 11 Release processes used one fresh scratch directory. The harness linked the installed Sandbox.System SteamId, application OpenProfile/CloseProfile, payment quote and confirmation methods, Profiles, LocalStore, ProfileJournal, TransferJournal and SalarySettlement. Simulated connections, RPC capture, clock, settings availability and a disk-backed substitute for FileSystem.Data supplied the boundaries. Settings used parsed defaults. Salary policy and eligibility were explicitly supplied to the settlement adapter, bypassing the live scheduler.

| Step | A | B | Expected and observed |
| --- | ---: | ---: | --- |
| Open both | 500 | 500 | Separate numeric directories and two opening writes. Concurrent duplicate A refused. |
| Confirm A pays B 40 | 460 | 540 | Sequence 1, one paired receipt. Duplicate confirmation added no write. |
| Quote B pays A 3, close A, reopen A with a new session | 460 | 540 | Stale confirmation failed. B retained its profile object. |
| Confirm B pays A 15 | 475 | 525 | Sequence 2, one more paired receipt. Duplicate refused. |
| Settle both at 60 seconds | 564 | 614 | Sequence 3. Citizen gross 101, 1,250 basis points, net 89 each. No credit at 0, 59 or repeated 60. |
| Restart with the same two indices | 564 | 614 | Cold paired replay matched both salary receipts and balances. Fresh schedules made no immediate payment. |

The second process counted 29 file reads and four writes including the rejoin and cold verification. The third counted 18 reads and zero writes. SHA-256 hashes of all six files were unchanged across restart. Each profile had rows 0 and 3. Transfer files 0 and 1 supplied the intervening logical positions for both accounts.

Use disposable DATA with a single writer and verified network isolation. Stop identity-dependent checks if the host observes a collision, a different account after rejoin or an unexpected privilege. Keep authenticated Steam and clean Workshop qualification separate. No production identity rule, settings or storage change is needed for this simulation.
