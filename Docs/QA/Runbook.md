# Dedicated acceptance runbook

**LOCAL-ONLY · INT-98.** Test privately on this PC using disposable local storage. Keep bundles and evidence private. No external environments or test accounts, advertised servers, publication or live launches. MAIN alone controls the editor. All host procedures below are inactive planning notes. They require separate authorization, confirmed local network isolation and distinct disposable DATA roots for the host and each client. Record simulations, paused editor observations and live evidence separately. No release claim.

**MAIN simulation.** On this PC with disposable storage, MAIN’s INT-97 CheckDelivery rerun produced 89 simulated PASS lines including 45 paired courier checks.

**MAIN paused editor.** In French, exact vendor, nearby vendor and product quote actions showed three distinct reconnect hints. Both IDs stayed in their fields. MAIN restored English and stopped play with no compiler or console errors.

**Live evidence.** No network, real payment or release evidence from either observation.

## Private editor-host smoke and dedicated evidence (QA-1801–1803)

**Operational decision — no launch.** MAIN observed editor PID `24648` with `HostPrivacy = Private`, `Active = false`, `Hosting = false` and `Playing = false`. There was no lobby at that observation. This records the selected setting on that process at that time. It does not establish the current selection or effective privacy of a future session.

The [SDK-1745–1747 source review](../Team/addons.md) distinguishes three conditions. **Private** is invite-only. Stock editor hosting still creates a Steam lobby and sets metadata before adding loopback. It suppresses advertised joining, but the separate Hidden setting and actual listing state require their own evidence. Steam mediation alone demonstrates neither a public listing nor fully offline operation. A fully offline test requires independent evidence of no external traffic. The current local-only procedure remains on hold pending authorization and verified isolation. No separate user prohibition on Steam is documented here.

**Editor client versus server.** The SDK review traces `SERVER` to dedicated compilation and an editor exception to the launch-mode check. In the ordinary editor client build, `OpenProfile` and the host roleplay command body are compiled out. `Code/Roleplay/Client/CityOverlay.cs:126–131` also excludes the hosting client from normal private reads. The settings and profile writes below describe the server path. They were not observed on PID `24648`. Editor processes can still persist cookies, saves and local state. An instance index alone does not separate their storage. No write-free host mode or effective runtime DATA roots have been verified.

### Admission and persistence by build

| Source under the project root | Consequence for an editor test |
| --- | --- |
| `darkrp_next.sbproj:19,31` and `Code/GameLoop/GameManager.cs:8–23` | The multiplayer project selects `DedicatedServerOnly`. The project's lobby creation call requires a dedicated server with inactive networking. It sets `DestroyWhenHostLeaves` only. It supplies no evidence of private visibility, suppressed listing or local-only reachability. An engine-created editor session would need independent verification. |
| `Code/GameLoop/GameManager.cs:63–75,300–309` and `Code/Roleplay/Core/Shared/GameManager.Commands.cs:8–23` | Without `SERVER`, player creation can run while both profile admission and the host command body are compiled out. With `SERVER`, activation attempts admission and loading a save can reopen a missing profile. Dedicated-only update listeners still require the dedicated runtime. |
| `Code/Roleplay/Core/Server/GameManager.Roleplay.Server.cs:75,101–135` and `Code/Roleplay/Configuration/RpConfig.Server.cs:9,33,287–314,343–350` | Admission checks the current scene and calls `EnsureLoaded()` before the Characters switch. First non-preview load can create `darkrp/settings.json`. Turning off Characters cannot guarantee zero writes. The dedicated startup guard in `Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs:10–12` does not guard this path. |
| `Code/Roleplay/Modules/Characters/Server/Profiles.Server.cs:211–231`, `Code/Roleplay/Core/Server/Accounts/ProfileJournal.Server.cs:53–54,549–564,1073–1090` and `LocalStore.Server.cs:46–50` in the same accounts folder | Ordinary admission loads the account and saves a new Citizen when absent. The journal creates and flushes `drn_profiles/<account>/<sequence>.json` under `FileSystem.Data` before welcome. Avoiding transactions, disconnecting immediately or skipping a scene save cannot prevent this. |
| `Code/GameLoop/GameManager.Achievements.cs:5–37`, `Code/Save/SaveSystem.cs:135–204`, `Code/Game/BanSystem/BanSystem.cs:10–12,27–36,90` and `Code/Utility/LocalData.cs:13–19,59` | Joining can invoke a conditional achievement and a friends statistic. Source cannot establish whether the runtime persists or transmits them. Ban initialization reads local state. Explicit ban and scene-save actions have separate write paths. Exclude them and leave personal saves, settings and services untouched. |

### Evidence gates for MAIN

1. **Before any future authorization**, identify the exact build, map, runtime, process roles and effective server compilation. Require evidence that the proposed session is private, unlisted and confined to this PC from startup through shutdown. Record effective visibility and listing controls, local endpoints, independent containment of inbound and outbound traffic, and how the operator establishes zero external connections or service publication. A password, empty browser search, local join flag or host-only screenshot alone is insufficient. Do not probe externally.
2. **Storage and service isolation** require a verified separate disposable DATA and configuration root per process, independent of personal and project storage, and evidence that account, stats and save effects cannot escape the run. A claimed write-free mode also needs proof that initial settings creation, admission writes and service side effects cannot occur before the first join. Record any later authorized write observations only against disposable roots. If these controls are unknown, leave the session stopped.
3. **If separately cleared**, MAIN records UTC-aligned host and client views, the active manager and scene, effective host and dedicated flags, and host-observed distinct positive accounts and distinct live connections for A and B. Record old and fresh admission and channel identities on rejoin. A must retain the same test account and obtain a fresh session. Preserve redacted identifiers consistently. A second window or two visible pawns alone cannot establish distinct admissions.
4. **Delivery** starts with one deliberate private status request from A. Correlate the host-observed sender, intended recipient, actual destination, current ticket and exactly one visible reply on A. Record absence on B, in retained chat and in ordinary logs. For a separately authorized Courier trial, capture start, completion, host receipt and balance delta, duplicate attempt and bystander C as specified in [private delivery and reconnect evidence](#private-delivery-and-reconnect-evidence-qa-220). Missing diagnostics leave the corresponding claim pending. Stop on unexpected reachability, participants, writes or disclosure. MAIN closes the session, verifies shutdown, retains private redacted evidence and retires only disposable state.
5. **Keep evidence separate.** Offline fixtures establish simulated behavior. Paused editor captures establish visible UI only. Any future connected editor observation belongs in a separate smoke note with its actual limitations. Keep `no-player-host` as the offline negative control and `dedicated-join`, RPC, reconnect, payment and restart rows pending until their own procedures run. Preserve the existing acceptance schema and separate authenticated and packaged qualification.

## Offline acceptance gaps · QA-628–629

From the project root, use the 64-character hexadecimal digest of the exact coordinator snapshot. Keep output and evidence in a private disposable folder outside the project. Use separate filenames for the report and the generated gap list. These commands do not start the game.

```powershell
node --test ServerTests/Contracts/acceptance-gap.test.mjs
node Tools/Acceptance.mjs $digest "$runFolder/gap.json"
node Tools/Acceptance.mjs $digest "$runFolder/gap.json" "$runFolder/report.json"
```

The first command checks synthetic examples and discards their files. The second lists outstanding cases without a report. The third evaluates a real report against this build. Start from [the template](Acceptance.template.json), set `build` to the snapshot digest and record only observed results. A blank template, an older build or missing rows cannot supply passes for this build. Exit 0 means the gap list was produced. Review every pending ID. Exit 1 means invalid input or evidence. Disregard any prior output and correct the record before rerunning.

Coordinator’s `-Full` check writes `acceptance-gaps.json` and optionally reads `-AcceptanceReport <report.json>`. The current list covers 11 template IDs, eight additional scenarios and 13 areas from [the plan](../Plan.md). Use each row’s `scope`, `mode` and `files` when preparing evidence. The eight additional cases, including `clean-addons` and `load-64`, require a trace alongside both clients and the host. Plan rows require both clients and the host. The `reason` field distinguishes missing, pending, failed and stale records from those awaiting manual review. Even if all rows are accepted, `manualReviewRequired` remains true.

For a dedicated join, retain distinct, nonempty client A, client B and host files under the private report directory. Use relative paths and a real UTC observation time. Do not label simulations as live or add a completion flag. A valid join accepts only that case. The remaining scenarios, recipient trace and artifact inspection require their own evidence. Review the original timestamps, identities, package, map, channel destinations and file contents manually. Neither checker proves that a run occurred. The full evidence check below remains separate.

## Evidence recording

1. From the project root with Node 18+ run `node ServerTests/Contracts/run.mjs`. This runs offline source checks and synthetic fixtures only. Resolve failures before signoff.
2. Copy [Acceptance.template.json](Acceptance.template.json) to a private run folder outside game content as `report.json`. Keep one report per build, map and run. Fill in `build`, `map` and `operator`. Keep the template blank.
3. Follow the [nine cases](Multiplayer.md) in order. For each ID record `mode` as `live` for actual dedicated qualification, `result` as `pass` or `fail`, UTC time like `2026-12-12T14:25:30Z` and the observed outcome in `actual`. Leave unrun rows `pending`. Label doubles `simulated` and source checks `static`. Neither counts as live.
4. Supply separate nonempty files for client A, client B and the server using paths relative to the report. The offline player-host check needs only the two client files. Session logs can span rows. Include time markers in observations. Keep raw logs private and redact personal identifiers before sharing.
5. During private status and delivery checks, capture recipient diagnostics for `rpc-recipients` in `trace` alongside the three logs. Confirm only the requester received each reply, then stop capture. For `client-artifact`, inspect the matching client build for server-only types such as Profiles and LocalStore. Record absence or findings with mode `artifact` and an `inspection` file. Retain the report and evidence together.
6. Run `node ServerTests/Contracts/evidence.mjs "<run-folder>/report.json"`. Exit 0 means complete records, 1 means incomplete or failed evidence, 2 means invalid input or usage. Review the actual files and build identity manually before signoff. The validator cannot authenticate labels, file contents or runtime behavior.

## One-PC indexed local clients (QA-131)

The coordinator runs this lane with one dedicated host and two client processes on one PC. Two Steam sign-ins are unnecessary for local gameplay. Use the existing staged build and record the map, runtime version and UTC times. Keep the editor and personal saves out of the run.

**Before launch**, verify a disposable, separately writable DATA location, one host writer and independent network containment that prevents external access and public advertisement. Normal listeners remain. Local transport flags alone provide no containment. If either isolation check is unconfirmed, leave the run pending. Keep the verified snapshot read-only.

Use these argument fragments with the coordinator’s isolated launch procedure. Substitute the same available local transport port for P in all three processes. Keep each positive client index fixed through rejoin.

| Process | Arguments |
| --- | --- |
| Dedicated host | `+net_allow_local 1 +net_local_port P` |
| Client A | `-joinlocal +instanceid 1 +net_local_port P` |
| Client B | `-joinlocal +instanceid 2 +net_local_port P` |

1. Run the offline hosting case first. Then start the isolated host and join A followed by B. From host diagnostics record each index, observed positive account ID, connection ID, non-host role and ready profile. Cross-check each account ID with its own `rp_pay` reply. Never use an index as the payee ID. Stop identity-dependent checks on a collision, missing profile or unintended privilege.
2. Run [the nine cases](Multiplayer.md) with these identities. At reconnect leave B online, close A and rejoin with index 1. Verify the same host-observed A account, a new connection, preserved balance and independent B profile. After a dedicated restart repeat with both original indices and the same disposable DATA. Record identity changes as failures.
3. With both clients non-admin, try a host-only `rp_jobs_refresh` from each. Expect no refresh. Check the host console separately. CFG-198 keeps staff membership restricted to authenticated account ranges. Expect both indexed IDs to be refused for staff membership and staff sends to be denied privately. Keep production validation intact. For sharing, test denial on two props, grant B axis locks on just one, revoke and recheck both. Remove the props and any grants.
4. Run [payments and restart](Multiplayer.md#private-payments-and-restart-qa-central) separately with new disposable profiles. Compare host RPC destinations and both screens for quotes, confirmations, status and reader fallback. Open F6 during a menu, verify the literal confirmation can be copied without submitting it, then reconnect. Verify old replies never replay and private responses stay out of retained chat and ordinary logs. Entered commands may have their own history. Use synthetic data and protect clipboard and evidence.
5. Disconnect both clients, stop the host, verify shutdown, restore any temporary settings and retire only the run’s disposable DATA after retaining evidence. Label each observation `indexed-local` in the report’s `actual` field. Use `live` only for observed runtime cases, and preserve separate client and host evidence. Keep unobserved recipient diagnostics pending.

**Outside local scope.** Leave authenticated Steam transport, positive staff admission and clean Workshop delivery unverified. Never use external accounts to fill these gaps.

## Private delivery and reconnect evidence (QA-220)

Coordinator only, after the isolation checks above. Keep the two-client baseline. For this separate run add an uninvolved non-host C with its own disposable profile and unused positive index on the same local port. Confirm all three account and connection identities at the host. Keep C connected throughout. Preserve UTC-aligned host, A, B and C captures and recipient diagnostics privately. Reference C’s file and supplemental results in the existing `rpc-recipients` observation. The validator does not check C or channel continuity. Leave each missing observation pending.

1. A requests a payment quote for B and starts a Courier route in separate trials. Capture the intended audience, actual channel destinations, F6 and reader visibility on all clients, current scene and manager, account/session mapping and route ticket. Quotes and route replies go only to A. With a separately confirmed payment, A and B each receive only their own acknowledgement. C sees neither. Check retained chat and ordinary logs for private text.
2. With approved test instrumentation, separate disconnect before send, while delivery is queued and after the durable credit. Rejoin A with the same account. Identify old and new channels independently of account and connection IDs. Record old and fresh status, expired actions, receipt and sequence, balance delta, event count and visible reply. Require a fresh ticket, no old private text on the replacement or C, and no second credit from a repeated completion. A committed row can survive a missing acknowledgement. Inspect the journal and recheck after restart before judging payment.
3. Separately, if a resync preserves the channel and ID, retire the scene or replace the manager on the same map with a reply outstanding. Confirm continuity from host diagnostics. Check that old panels clear, delayed actions stay inert, old text and tickets never reach the replacement and fresh Status works. Record any stale delivery with the exact order of events. A normal reconnect or direct callback simulation cannot qualify this case.
4. Remove delays and temporary diagnostics, disconnect all three clients, stop the host and retain redacted findings before retiring the disposable data. Record only observed local outcomes.

## Private dedicated snapshot (QA-15 through QA-17)

Use Node 18+ from the project root with read access to the completed, idle snapshot and its sibling `<snapshot>.sha256` from `Tools/StageDedicated.ps1`. Keep both private. The directory contains server source even with `IncludeSourceFiles` disabled. Do not publish it or distribute it to clients.

```powershell
node ServerTests/Contracts/verify-stage.mjs .drn-data/dedicated/894d331da0ec44d6b5cfeded12d20cc1
```

**Offline result, 2026-12-12.** Exit 0. All 6,195 files matched the 6,195 manifest entries by path and SHA256. No extra files were present. Dedicated launch mode, source exclusion, startup scene, map startup code and networking file checks passed. PowerShell Get-FileHash independently confirmed the manifest SHA256 as `9294ee0555cc00d6e8dfc1b5cfde1e09cca1b98f5c0fe00ba341858ab51d4a71`.

For another snapshot substitute its directory. The default runner tests synthetic bundles only. This verifier reads files without starting the engine. It exits 1 on the first error. Keep failed snapshots intact for diagnosis and have the coordinator stage a fresh copy from trusted inputs. Compare the reported manifest digest with a separately retained trusted record. Matching a colocated manifest cannot authenticate its origin, prove current workspace parity or establish a successful build or launch.

Any future separately authorized run requires isolation on this PC with Steam advertisement and public access prevented, a compatible dedicated runtime, a disposable working copy with separate writable data and one writer, an available map, two distinct host-observed non-admin identities and private host/client log capture. Keep the verified original unchanged. Defer launch while isolation is unconfirmed. Record actual runtime results separately in the acceptance report.

### Optional package check

Use a private disposable project copy on this PC. From its root, run the staging command with PowerShell 7. Once staging finishes, replace `<snapshot-directory>` with the printed directory path. Leave the sibling `.sha256` beside it. Run the second command with Node 18+.

```powershell
pwsh -NoProfile -File Tools/StageDedicated.ps1 -ExpectedPackage local.darkrp_next
node ServerTests/Contracts/verify-stage.mjs "<snapshot-directory>" --expected-package local.darkrp_next
```

Supply the same independently chosen package name to each command. The expected name has two nonempty parts separated by one dot, with no whitespace. The verifier checks the hashed `darkrp_next.sbproj` for string fields `Org` and `Ident` whose joined value matches exactly, including case. It requires the string `"game"` in `Type`. A malformed option, mismatch or failed snapshot check exits 1. Keep failed bundles private and stop verification on failure.

Both flags are optional. Omitting the staging flag or running the original one-directory verifier skips the identity requirement for that step. Keep both flags for an identity check. File hashes and dedicated settings are still checked. Neither command launches a host. A pass establishes local bundle consistency only.

For disposable synthetic coverage run `node --test ServerTests/Contracts/verify-stage.test.mjs`. These tests create their own small snapshots without using live DATA. Seven integration cases copy the staging script into temporary project trees and require PowerShell 7 on PATH. Check for zero skips before recording staging coverage.

## Job catalog checks (QA-06 to QA-08)

The offline runner includes `jobs.test.mjs`. It checks the current C# source patterns for dedicated non-menu startup, a host caller on `rp_jobs_refresh`, command flags, direct refresh calls and publication after successful discovery. It can miss indirect calls or conditional compilation and may reject equivalent refactors. Update the source fixtures after reviewing any change to these paths.

For a separate isolated behavior check, run `pwsh -NoProfile -File ServerTests/Addons/Check.ps1` with the local engine available. Resource doubles exercise failed discovery, last-good snapshot retention and retry. Neither suite proves engine mount timing, console caller identity, actual command routing or client artifact stripping.

For SDK-01, the coordinator should use a disposable dedicated instance with a known valid mounted job pack and two non-host clients. Record the startup count in server logs. Have A request `rp_jobs_refresh` while B remains connected. Expect no refresh. Invoke it from the host console and confirm one refresh. If the engine supplies no host caller, record the rejection for review. With an invalid test resource mounted in the same process, verify a failed host refresh preserves the known IDs, then restore valid resources and verify recovery. If snapshot inspection or remounting is unavailable, mark that part pending. Remove the test mounts and stop the instance. Keep these observations alongside the run as supplemental evidence, outside the 11-record validator.

## Workshop sample preflight (QA-09 to QA-11)

The offline runner checks both packs against `local.darkrp_next`. Run just the sample checks with `node ServerTests/Contracts/workshop.mjs`. For a staged release copy use `node ServerTests/Contracts/workshop.mjs --root "<stage>" --release "<org>.<game>"`, substituting the actual release ID. The stage needs `darkrp_next.sbproj` and the same `Examples/Addons/Harbor` and `Examples/Addons/Quayside` layout. The game identity and both parent IDs must match the target. Release pack organizations must be non-local.

This check pins the two samples' titles, identifiers, single resource paths and content IDs. Renamed forks need their own expectations. A pass verifies source files only. It cannot establish Workshop availability, packaged contents, client downloads or resource discovery.

### Supplemental clean-client evidence for the coordinator

Outside current scope. The following historical criteria remain unverified. Do not launch, fetch packages, use external accounts or publish to collect them. Offline file checks cannot establish client delivery.

| Setup | Actor and action | Expected evidence | Cleanup |
| --- | --- | --- | --- |
| Release game and both sample packs available | A joins the dedicated instance. B joins late. | Capture package resolution and mount logs from both clients. Verify the intended revisions, correct parent and no missing resources or local fallback. | Save logs and keep both connected. |
| Both clients joined | Operator inspects the host job catalog after mounts. A and B inspect mounted notices. | Record one `harbor.dock_clerk` on the host and one `quayside.market` on each client with matching public text. A count alone cannot verify identity. Mark unavailable inspection pending. | Disconnect clients and stop the test instance. |
| Fresh session with both sample packs omitted | Operator starts the same game without the packs. A and B reconnect using clean profiles. | Record absence of both sample IDs and normal built-in operation. This checks for stale mounts. | Stop the instance and restore the test configuration. |

