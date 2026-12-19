# Sample release checklist

**INT-98 · Private testing on this PC only.** Use the [author index](README.md) and the offline steps below with disposable local storage. Keep all bundles, hashes, logs and results private. No uploads, publication, advertised servers, external environments or external test accounts. This checklist authorizes no launch. The same boundary applies to linked guides.

| Work | Current scope |
| --- | --- |
| [Local preflight](#private-local-preflight), [overlays](#disposable-public-overlays) and [verification](#verify-staged-files-and-rollback) | Inspect local source and create or compare private scratch copies. The word “public” describes client-visible file types. Keep the copies private. |
| [Indexed local clients](#indexed-local-clients) | Planning only. MAIN controls the editor. A separate local host run requires confirmed isolation and a distinct disposable DATA root for the host and each client. Stop if either prerequisite is missing. |
| [Workshop qualification](#clean-client-qualification-still-required) | Deferred. Offline checks cannot establish package delivery or release readiness. |

Record source checks, simulations, paused-editor observations and live local results separately. Leave unrun cases open.

## Private local preflight

From the game root in PowerShell 7.4 or later on Windows, run [StageLocal.ps1](../../Examples/Addons/StageLocal.ps1) against an unchanged, trusted checkout. Choose a new directory beneath an existing private scratch folder on a fixed local drive. Use a full path outside game, install and mount folders. Keep both source and scratch exclusive during the run. This example uses a fresh name under the current user's temporary directory.

```powershell
$stage = Join-Path ([IO.Path]::GetTempPath()) ("drn-review-" + [guid]::NewGuid().ToString("N"))
pwsh -NoProfile -File ./Examples/Addons/StageLocal.ps1 -Destination $stage
if ($LASTEXITCODE -ne 0) { throw "Preflight failed" }
Get-Content -LiteralPath (Join-Path $stage 'preflight.json') -Raw
```

**Path length.** Keep each absolute file path at 259 characters or fewer for Windows stream validation. This includes source files, the temporary `.drn-<guid>` sibling and the final destination. For the current PaperMill pair, allow up to 161 characters for the stage's parent and 199 for the stage directory itself, excluding trailing separators. The longest relative file name adds 60 characters including its separator. If the helper reports an overlong path, choose a shorter private parent, shorten the destination name or use a shorter trusted checkout for long source paths. Keep stream validation enabled.

Expect **11 unchanged files** across Harbor, AshPier, PineSteps and ClockLane. The four project folders each contain one manifest and only its reviewed assets. The parent game, Compiled examples and operator files stay outside the payload. Keep the sibling `preflight.json` private. It records the parent and addon identities, schema numbers, manifest revisions by exact SHA-256 and the byte count and SHA-256 of each copied input. The manifests supply no published revision numbers. Expect `status` equal to `local-only` and `cleanClientVerified` equal to `false`.

The helper checks the pack trees including hidden entries. It rejects unexpected files, unreviewed edits, linked inputs, alternate file streams and linked destination paths. Only CRLF versus LF is normalized for the reviewed hash comparison. A source revision requires review of the changed paths and contents before updating the helper's expected hashes. Do not regenerate them to bypass a rejection.

**Rollback.** Existing destinations are refused. Validation precedes writing and the helper renames its temporary sibling only after verifying all copies. On a write failure it removes its own tracked files and empty directories. After interruption, inspect the private scratch parent for an incomplete `.drn-<guid>` directory. Discard only the identified run after checking its path and contents. To undo a successful run, discard only the new `$stage` directory. No identifiers, mounts, approvals or installed files change.

This helper never builds, installs, mounts or publishes. Keep the [reader scenarios](#private-acceptance-run) and [ClockLane map and four collider targets](PropertyGroups.md#clocklane-dedicated-fixture) pending until their local prerequisites are available.

### Optional PaperMill pair

Use a fresh destination for the commerce trial. The single switch adds **both** [PaperMill](../../Examples/Addons/PaperMill/papermill_goods.sbproj) and [PaperMillVendor](../../Examples/Addons/PaperMillVendor/papermill_vendor.sbproj) to the four default packs.

```powershell
$stage = Join-Path ([IO.Path]::GetTempPath()) ("drn-commerce-" + [guid]::NewGuid().ToString("N"))
pwsh -NoProfile -File ./Examples/Addons/StageLocal.ps1 -Destination $stage -IncludePaperMill
if ($LASTEXITCODE -ne 0) { throw "Commerce preflight failed" }
Get-Content -LiteralPath (Join-Path $stage 'preflight.json') -Raw
```

Expect **16 inputs across six manifests**, plus the private report. The five additions are two manifests, two product assets and one vendor asset. The Canal stall `papermillvendor.canal` must reference `papermill.postcard` then `papermill.notebook`. Both packs must be present and match the reviewed revisions. Neither may contain build source, prices or other extra files. If either fails, correct the inputs and rerun in a new directory. For rollback discard the entire commerce stage, keeping any earlier default stage intact. Omit the switch to stage only the original four.

## Disposable public overlays

Count the generated `drn-overlay-<guid>` folder in the parent length below. Keep the full `$scratch` path within 161 characters for the paired stage.

Use the same Windows checkout, PowerShell 7.4 or later and exclusive scratch conditions as [private local preflight](#private-local-preflight). In a fresh PowerShell session at the game root, choose an existing private scratch parent outside all game, installation and mount trees. The example assumes the temporary directory meets those conditions.

```powershell
$scratch = Join-Path ([IO.Path]::GetTempPath()) ("drn-overlay-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $scratch -ErrorAction Stop | Out-Null
foreach ($name in 'base','paired') {
    $stage = Join-Path $scratch $name
    $flags = @{ IncludePaperMill = ($name -eq 'paired') }
    & ./Examples/Addons/StageLocal.ps1 -Destination $stage @flags
    & ./Examples/Addons/StageLocal.ps1 -OverlayFrom $stage -Destination "$stage-public" @flags
}
Get-ChildItem -LiteralPath "$scratch/base-public","$scratch/paired-public" -File -Recurse
```

Expect seven files in `base-public/Assets` and ten in `paired-public/Assets`. For an existing private stage run only the second invocation with the same pack selection and a new sibling destination. Keep the original stage and its report together. The helper reconstructs the expected report from the trusted checkout, compares it byte for byte and verifies every staged hash. A changed checkout, different report formatting or wrong selection requires a fresh stage. Only reviewed asset paths survive. Neither output includes manifests, reports, operator settings or compiled examples.

The helper checks collisions against this checkout's Assets and rejects linked paths, existing output and unexpected entries. Recheck collisions against the actual disposable parent before combining files. No installed files are needed. Keep the two snapshots separate. For rollback stop the isolated session and select a fresh parent copy with the earlier snapshot, or an untouched parent to remove everything. Never merge the snapshots in place. Verify the earlier hashes and absence of the three commerce files after switching back.

Both outputs include the Ash Pier and Pine Steps `.csx` readers. File hashes establish their presence only. The helper performs no installation, mounting, launch or publication. Script execution, independent pack delivery and hot unload remain unverified.

## Verify staged files and rollback

From the same trusted checkout, use PowerShell 7.4 or later on Windows. Keep the scratch directories exclusive during verification. For a private stage alone, run `& ./Examples/Addons/StageLocal.ps1 -VerifyStage $stage` and add `-IncludePaperMill` for the paired stage. To verify the public files too, use the sibling paths from [disposable public overlays](#disposable-public-overlays).

```powershell
$ErrorActionPreference = 'Stop'
$helper = './Examples/Addons/StageLocal.ps1'
$base = & $helper -VerifyStage "$scratch/base" -VerifyOverlay "$scratch/base-public"
$paired = & $helper -VerifyStage "$scratch/paired" -VerifyOverlay "$scratch/paired-public" -IncludePaperMill
($paired | ConvertFrom-Json).overlay | Format-Table path, bytes, sha256
```

The verifier reads the existing trees without writing files. It rebuilds the expected `preflight.json` from the reviewed inputs and checks the exact parent manifest, addon manifests, paths, byte lengths and SHA-256 hashes. The JSON result lists 11 private inputs and seven public assets for base, or 16 and ten for paired. With stage-only verification, `overlay` is null. Keep the result private and outside both trees. Changed parent manifest bytes, missing files, extra entries or mismatched input hashes stop verification. Parent identity fields must match exactly, including any invisible characters. Preserve the rejected snapshot for investigation and stage a fresh copy from reviewed inputs.

### Check the parent before enabling readers

The parent checker compiles reader source from the checkout. Staging copies a different set of files. Use the [manifest table](#package-inputs) for the exact resource paths.

| Selection | Private stage contents | Reader sources compiled by the checker |
| --- | --- | --- |
| Base | Harbor, ClockLane, AshPier and PineSteps. Four manifests and seven assets. | AshPier, PineSteps and BellSquare |
| Paired (`-IncludePaperMill`) | Base plus PaperMill and PaperMillVendor. Six manifests and ten assets. | AshPier, PineSteps and BellSquare |
| Add `-IncludeAlderYard` to either parent check | The selected stage stays unchanged. | The same three plus AlderYard |

Both stages contain exactly two scripts. Only AshPier and PineSteps appear in the staged reader comparison. Package [BellSquare](BellSquare.md) and [AlderYard](AlderYard.md#pack-layout) separately if enabled. Keep their manifests and assets out of both stage trees. The Alder adapter belongs in the parent build.

`game.sha256` identifies the game project file. Different compiled adapters can share that manifest. Before selecting a stage, load **only the candidate parent** in the offline Breen resolver with the exact reader revisions. Keep old assemblies out of the resolver. After warmup, invoke each required call with a typed null scene and a typed null reader. Expect successful binding with no drawing. For example, run this expression block in the module containing Ash Pier.

```csharp
Scene s = null;
AshPierReader reader = null;
DarkRPNext.NoticeboardPresentation.DrawHeldPreview(s, "ashpier.tides", reader);
```

Repeat with `PineStepsReader` and `pinesteps.garden`. For separate Bell Square and Alder Yard packs, use their concrete reader types and call `DarkRPNext.NoticeboardPresentation.TryDrawHeld(s, "bellsquare.club", reader, false)` and `CityExamples.AlderYardPresentation.TryDrawHeld(s, "alderyard.prints", reader, false)` respectively. Stop on unresolved types, failed execution or a message such as `Call 'DrawHeldPreview' is unavailable` or `Call 'TryDrawHeld' is unavailable`. An older parent passed declaration and warmup checks while failing these calls. Alder uses a separate optional adapter, so its success alone cannot qualify Ash, Pine or Bell.

Record the passing client DLL's SHA-256 alongside the reader hashes and engine revision in the private review record. Set `$approvedParentHash` from that independent record and `$parentAssembly` to the client DLL proposed for the run. Never substitute the manifest digest or approve a candidate by hashing it on the spot. If the reviewed binary or binding evidence is missing, keep the readers disabled.

Run [CheckReaderParent.ps1](../../Examples/Addons/CheckReaderParent.ps1) from the game root in PowerShell 7.7 with `FACEPUNCH_ENGINE` set or pass `-EngineRoot` pointing to the installation containing `bin/managed`. Check each distinct client build. Use the private stage directory for the selected run. The example below checks both snapshots if available. For a single stage, run only the matching line with `$stage` as its path.

```powershell
$ErrorActionPreference = 'Stop'
$check = './Examples/Addons/CheckReaderParent.ps1'
$client = @{ ParentAssembly = $parentAssembly; ApprovedParentHash = $approvedParentHash }
$baseBinding = & $check @client -VerifyStage "$scratch/base"
$pairedBinding = & $check @client -VerifyStage "$scratch/paired" -IncludePaperMill
```

Expect `offline-csharp-only` with separate assembly, project and reader hashes. With `-VerifyStage`, the checker reruns the private verifier and compares the project manifest and exact Ash Pier and Pine Steps bytes. Look for `verifiedStage` equal to `base` or `paired`. The source review pins normalize line endings, so compare the reported file digests directly without altering the JSON. Check any overlay separately with the [stage and overlay commands](#verify-staged-files-and-rollback).

Changing the Bell or Alder adapter requires a rebuilt parent and a new binary review even when every reader, board and manifest hash is unchanged. Older clients can still bind the same methods while missing the interrupted-read fixes. A successful parent check also leaves the public overlay unchecked. A changed Pine script under `base-public/Assets` passed the parent check and failed `StageLocal.ps1 -VerifyStage … -VerifyOverlay …`. Run both checks on the selected snapshot before use.

Without `-VerifyStage`, the checker omits `verifiedStage`. For an Alder Yard run, add `-IncludeAlderYard` to the `$client` splat as `$client.IncludeAlderYard = $true` before capturing both binding reports and keep it set for rollback. To check all four sources separately against the same reviewed client, run this command.

```powershell
& ./Examples/Addons/CheckReaderParent.ps1 -ParentAssembly $parentAssembly -ApprovedParentHash $approvedParentHash -IncludeAlderYard
```

- **Compiled parent revision mismatch** stops before compilation. Check the candidate DLL against the independent approval record.
- **Missing optional Alder Yard adapter** means the client lacks `CityExamples.AlderYardPresentation`. Compile [AlderYardPresentation.cs](../../Examples/Addons/Compiled/AlderYardPresentation.cs) into the shared parent, repeat the binding review and obtain the new client digest. Omit the switch only when the pack is disabled.
- **CS0117** can indicate an older adapter with a missing method. Check the reported reader and method against the reviewed parent revision.

Compare the Bell and optional Alder entries in `readerSha256` against their separate script review records. Check their boards and Alder's `prints.lang` against the corresponding package records too. The checker reads metadata without loading the candidate DLL. It cannot establish Breen exposure, client/server build selection, package delivery, live input or rendering. Keep binding evidence private. Defer live acceptance.

### Separate Bell and Alder checks

Use two fresh private directories outside runtime and mount paths. Copy only the following inputs from the trusted checkout, preserving case and the `Assets` hierarchy. Compare every file's SHA-256 to its source and keep the review record outside both directories.

| Directory | Top-level manifest | Files under `Assets/` |
| --- | --- | --- |
| [BellSquare](../../Examples/Addons/BellSquare) | `bellsquare_board.sbproj` | `bellsquare/club.drnboard` and `bellsquare/BellSquareReader.csx` |
| [AlderYard](../../Examples/Addons/AlderYard) | `alderyard_board.sbproj` | `alderyard/prints.drnboard`, `alderyard/prints.lang` and `alderyard/AlderYardReader.csx` |

Expect three files for Bell and four for Alder, with no sibling pack references, compiled adapters or operator data. Compare both script digests with the four-reader binding report. Keep the separate directories out of `StageLocal.ps1` inputs.

**Offline evidence.** Breen removed and restored each script in both load orders. Scene and language doubles checked independent disposal, one card after remount and English fallback even with cached French phrases.

### Roll back readers and products

Both base and paired stages contain the same Ash and Pine revisions. Switching from paired to base removes the PaperMill pair only. For an offline rollback check, reverify the untouched base snapshot without starting a session. In the same PowerShell session compare against the result captured above.

```powershell
$restoredBinding = & $check @client -VerifyStage "$scratch/base"
if ($restoredBinding -cne $baseBinding) { throw 'Base reader binding changed' }
# When using an overlay, also recheck its files.
$restored = & $helper -VerifyStage "$scratch/base" -VerifyOverlay "$scratch/base-public"
if ($restored -cne $base) { throw 'Base verification changed' }
if (($restored | ConvertFrom-Json).overlay.Count -ne 7) { throw 'Wrong overlay' }
```

An exact base tree excludes both products and the Canal vendor. The commands above keep the same parent binary. For a parent rollback too, repeat both checks from the earlier trusted checkout with the earlier DLL, independently retained digest, adapter selection and snapshot paths. Compare each result with its own saved report. Identical stage and overlay reports can accompany different parent binding reports. Recheck separate Bell and Alder package files before selecting a fresh disposable parent.

Expect the stage report to show `status` of `local-only`, `cleanClientVerified` of `false` and `workshopRevisions` of `null`. Keep those values unchanged. Record scratch hashes privately and leave Workshop evidence pending.

## Indexed local clients

**Local planning only.** These prerequisites apply to a separately authorized private run on this PC. No external service, account or machine may substitute for missing local requirements. If the runtime needs a download or external access, record the dependency and stop.

**Current offline finding.** The installed runtime's seven immediate `addons` projects include neither `local.darkrp_next` nor any of the six staged IDs. The editor remembers the parent in `config/addons.json`. That list and a scratch stage provide no runtime registration. No local mount has been demonstrated.

1. Follow the [one-PC runbook](../QA/Runbook.md#one-pc-indexed-local-clients-qa-131) for containment, disposable DATA, one host writer and two stable indices. Keep the active project and installed runtime untouched. Use matching isolated runtime copies. Verify distinct host-observed accounts and stable rejoin before recording gameplay.
2. Supply the full matching game in each client runtime at `addons/darkrp_next/darkrp_next.sbproj` with its Code, Assets, ProjectSettings and Localization. The dedicated host can take the isolated game project path directly. Avoid a second copy of the same ID in one process. Verify `local.darkrp_next` in each runtime's `list_projects` output and confirm successful package load and compilation. The host sends the game ID during join. A normal dedicated session requires client resolution even when the host opened a file path.
3. Verify both `scenes/minimal.scene` and `scenes/system.scene` and select a playable map with its dependencies available locally on all peers. The parent requires a map. Neither default item `3834411495` nor listed `thieves.rpdowntown3t` comes in StageLocal. The installed Flatgrass project targets `facepunch.sandbox`. Check compatibility separately. ClockLane requires the [drn.old-town fixture](PropertyGroups.md#clocklane-dedicated-fixture).
4. For an **ID lookup check**, each staged project would need its own immediate directory such as `addons/Harbor/harbor_jobs.sbproj` in the isolated runtime. Exactly one top-level manifest per child is scanned. Nesting the whole stage under one child misses all six. Local lookup prefers a registered organization and package name even for a versioned request. Neither a client index nor an editor entry adds search paths.
5. For a **local resource check** without Workshop access, use separate disposable copies of the parent with the same reviewed public files from each chosen pack's `Assets/` under the parent `Assets/`, preserving relative paths and refusing collisions. Keep manifests, report, compiled examples and private settings outside that overlay. Verify the hashes on host and both clients. Compare with an untouched baseline. Check mounted resource IDs, both reader scripts in the host script snapshot, client diagnostics and rp_notice_preview and rp_notice_next on join and late join. Use the relevant Harbor, ClockLane or paired commerce instructions in this checklist. Stop the run and return to untouched copies for removal checks. Label this evidence `indexed-local` and record the overlay separately from independent pack mount or hot unload.

**Where automatic loading stops.** The game has no pack references. Each staged addon has an empty reference list and targets the parent. The vendor's two product links are data dependencies. Project discovery alone leaves all six unselected. The installed host startup path queries enabled subscriptions tagged `addon` and `target_ident:<game ID>`, checks matching parent metadata and requires nonzero Workshop item IDs. The stage supplies none. A successful local lookup says nothing about Workshop delivery or offline availability of other engine services.

Independent Workshop delivery, subscription selection and authenticated identity remain outside the local exercise. See [deferred acceptance](#clean-client-qualification-still-required).

Source checkpoints in the installed engine include `Project.Static.cs` (InitializeBuiltIn, AddAddonPath, FindByIdent), `Package.Static.cs` (FetchAsync), `GameInstanceDll.cs` (StartGame), `NetworkSystem.Handshake.cs`, `GameInstance.cs`, `WorkshopAddons.cs`, `WorkshopItems.cs` and `ResourceLoader.cs`.

## Harbor and reader staging

The [parent project](../../darkrp_next.sbproj) is `local.darkrp_next`. Its package references are empty and mounts are unset. Each of the following local addons names that parent in `Metadata.ParentPackage`. This associates the project with the game but does not install the pack. Keep local IDs unchanged. A distributed build needs the actual parent package ID and matching independent addon builds. This checkout supplies no verified published IDs, versions or client download evidence.

| Local project | Required public inputs relative to its own Assets folder | Entry point |
| --- | --- | --- |
| `local.harbor_jobs` | `harbor/jobs/dock_clerk.drnjob` | Host discovery of `harbor.dock_clerk`, no script |
| `local.ashpier_board` | `ashpier/tides.drnboard` and `ashpier/AshPierReader.csx` | `AshPierReader.ReadWhileHeld` requests `ashpier.tides` |
| `local.pinesteps_board` | `pinesteps/garden.drnboard` and `pinesteps/PineStepsReader.csx` | `PineStepsReader.ReadWhileHeld` requests `pinesteps.garden` |

All five inputs are present in the example projects and absent from the parent Assets tree. A client with only the parent needs the matching addon payloads. Mounted resources and script diagnostics on join remain unverified. Source compilation alone cannot establish delivery. Both scripts register at `StartUpdate` on the client and need the parent preview system, a focused gameplay camera and no text input. No physical board marker is required for rp_notice_preview.

### Private acceptance run

**Deferred local scenario.** Only for a separately authorized run under the [indexed local prerequisites](#indexed-local-clients). Keep the host and both clients on this PC.

1. Complete the [parent binding and digest check](#check-the-parent-before-enabling-readers). Compare the baseline without the packs with an isolated copy containing the reviewed assets. Check each resource above, including both scripts, for an initial and a late join. Record overlay results separately from independent mounts.
2. With Characters and Jobs enabled, merge the [Harbor approval](../Configuration/job-approvals.example.json) into the private job file. Run `rp_jobs_refresh`, select `rp_job harbor.dock_clerk` and check private status. Set the cap to zero and refresh. Expect rejection with the previous two-seat policy retained. Restore the valid file. Remove the approval and refresh successfully before unmounting Harbor. Refresh again and verify no listing or admission.
3. In both mount orders, open rp_notice_preview for Ash Pier, run rp_notice_next for Pine Steps and again to wrap. Remove each reader with its board and verify the other works alone. Remove both and expect no preview. Compare fresh-scene results with [script unload](Noticeboards.md#two-independent-readers).
4. Separately compile [PressBindery](PressBindery.md) in the trusted parent server build. It has no addon manifest, client script or independent mount. Use the four linked sources, both manual defines and an explicit scene owner. Keep operator files private. Test the [Proofreader veto](PressJobs.md) and [Bindery price](Bindery.md) after both refreshes. A scene switch during product discovery must leave no new job, veto or bookmark. Retry on the new scene.
5. On an isolated funded account below the stock limit, record inventory and balance. Request `rp_buy bindery.bookmark`, dispose the pair and confirm the old code with `rp_buy_confirm <code>` within 30 seconds. Expect refusal and unchanged holdings and funds. Repeat with a replacement loaded and refreshed before confirmation. The old quote must still fail. Verify new listings only after their respective refreshes and repeat teardown after restart.

## Private host package check

INT-99 provides two optional checks. From the root of a private disposable checkout on this PC, use PowerShell 7 and Node 18+. The [dedicated staging helper](../../Tools/StageDedicated.ps1) checks the source game before copying. The [snapshot verifier](../../ServerTests/Contracts/verify-stage.mjs) checks the copied game and file hashes. Both flags require `Type` equal to `game` and a case-sensitive `Org.Ident` match. Omitting a flag leaves that step without an expected package check.

```powershell
pwsh -NoProfile -File Tools/StageDedicated.ps1 -ExpectedPackage local.darkrp_next
if ($LASTEXITCODE) { throw 'Host staging failed' }
```

Use the new directory printed by that run for `$snapshot`. Keep its sibling `.sha256` in place and the whole bundle private, including server source. Stop if either check fails.

```powershell
node ServerTests/Contracts/verify-stage.mjs "$snapshot" --expected-package local.darkrp_next
if ($LASTEXITCODE) { throw 'Host verification failed' }
```

The host snapshot omits `Examples/Addons`. Its package check cannot detect a wrong addon parent. Check each local addon separately against the same reviewed game ID from the checkout root. Run this against the original sample manifests before the dummy rehearsal.

```powershell
$samples = @(Get-ChildItem ./Examples/Addons -Recurse -File -Filter '*.sbproj')
if ($samples.Count -ne 13) { throw 'Check the local sample set' }
foreach ($sample in $samples) {
    $addon = Get-Content -LiteralPath $sample.FullName -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if ($addon.Type -cne 'addon' -or $addon.Schema -ne 1 -or
        $addon.Metadata.ParentPackage -cne 'local.darkrp_next') {
        throw "Check addon type, schema and parent in $($sample.FullName)"
    }
}
```

`StageLocal.ps1` checks only the selected four or six packs. Its output, the host snapshot and the dummy rehearsal directory below are separate inputs. None establishes a mount or a Workshop revision.

## Release identity preflight

Optional offline rehearsal with dummy IDs and private copies only. The Node command below reads local files and makes no Workshop request. Use PowerShell 7 and Node 18+ from the checkout root. The [private snapshot check](../QA/Runbook.md#private-dedicated-snapshot-qa-15-through-qa-17) verifies startup files and hashes separately. Keep the dedicated bundle private, including when `IncludeSourceFiles` is false.

1. Set `$hostProject` to the absolute path of a disposable copy of `darkrp_next.sbproj` representing the host. Set `$stage` to a separate private scratch directory containing another copy at its root and all 13 example projects under `Examples/Addons`. Keep the sample paths, titles and identifiers.
2. In those two copies only, set their `Org` to `examplecity`, `Ident` to `city_demo` and `$release` to `examplecity.city_demo`. In the copied addon manifests set `Org` to `examplepacks` and `Metadata.ParentPackage` to the same game ID. These names are illustrative. Leave checkout IDs, asset paths, resource IDs and operator policy untouched.
3. Compare the manifests below. The [Workshop sample runner](../QA/Runbook.md#workshop-sample-preflight-qa-09-to-qa-11) additionally checks Harbor and Quayside content. Adapt the expected list and checks separately for renamed forks or a smaller release.

```powershell
$ErrorActionPreference = 'Stop'
if ($release -cnotmatch '\A(?!local\.)[a-z0-9_]+\.[a-z0-9_]+\z') { throw 'Expected non-local game ID' }
foreach ($file in $hostProject, "$stage/darkrp_next.sbproj") {
    $game = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($game.Type -cne 'game' -or "$($game.Org).$($game.Ident)" -cne $release -or
        $game.Metadata.LaunchMode -cne 'DedicatedServerOnly' -or $game.IncludeSourceFiles -isnot [bool] -or
        $game.IncludeSourceFiles) { throw "Wrong game or startup settings in $file" }
}
$ids = @($release)
$packs = @(Get-ChildItem -LiteralPath "$stage/Examples/Addons" -File -Recurse -Filter '*.sbproj')
$expected = Get-ChildItem ./Examples/Addons -File -Recurse -Filter '*.sbproj' |
    ForEach-Object { "$($_.Directory.Name)/$($_.Name)" }
$actual = $packs | ForEach-Object { [IO.Path]::GetRelativePath("$stage/Examples/Addons", $_.FullName).Replace('\','/') }
if ($packs.Count -ne 13 -or (Compare-Object $expected $actual -CaseSensitive)) { throw 'Check sample manifest paths' }
foreach ($file in $packs) {
    $pack = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $id = "$($pack.Org).$($pack.Ident)"
    if ($pack.Type -cne 'addon' -or $pack.Metadata.ParentPackage -cne $release -or
        $id -cnotmatch '\A(?!local\.)[a-z0-9_]+\.[a-z0-9_]+\z' -or $ids -contains $id) {
        throw "Check addon identity and parent in $file"
    }
    $ids += $id
}
node ServerTests/Contracts/workshop.mjs --root "$stage" --release "$release"
if ($LASTEXITCODE) { throw 'Sample preflight failed' }
```

In the disposable drill, restore just the vendor parent to `local.darkrp_next` and expect rejection. Restore the intended ID and repeat. The two-sample runner alone skips the vendor. `StageLocal.ps1` and the reader check’s `-VerifyStage` option require local inputs. Keep their snapshots separate from this review.

Compare the copies with [package inputs](#package-inputs). A successful rehearsal establishes source consistency only. Leave [Workshop qualification](#clean-client-qualification-still-required) deferred.

## Package inputs

- [ ] For each original project verify `Type` is `addon`, `Schema` is 1 and `Metadata.ParentPackage` matches `local.darkrp_next`. Leave these identities unchanged in the checkout.
- [ ] Compare the manifest with the exact paths below, one per line in `Resources` relative to `Assets`. Check case and local file contents. The samples set `IncludeSourceFiles` and `PublishUsedAssetsOnly` to false with empty `PackageReferences`. Review loose scripts and any other assets included in the source tree.
- [ ] Keep operator files separate. Record the local parent and input hashes privately. Approval changes, joins, removal and hotload require separate evidence.

| Manifest | Exact resource paths in order |
| --- | --- |
| [alderyard_board.sbproj](../../Examples/Addons/AlderYard/alderyard_board.sbproj) | `alderyard/prints.drnboard`<br>`alderyard/prints.lang`<br>`alderyard/AlderYardReader.csx` |
| [ashpier_board.sbproj](../../Examples/Addons/AshPier/ashpier_board.sbproj) | `ashpier/tides.drnboard`<br>`ashpier/AshPierReader.csx` |
| [bellsquare_board.sbproj](../../Examples/Addons/BellSquare/bellsquare_board.sbproj) | `bellsquare/club.drnboard`<br>`bellsquare/BellSquareReader.csx` |
| [clocklane_groups.sbproj](../../Examples/Addons/ClockLane/clocklane_groups.sbproj) | `clocklane/groups/loft.drnprop`<br>`clocklane/groups/studio.drnprop` |
| [harbor_jobs.sbproj](../../Examples/Addons/Harbor/harbor_jobs.sbproj) | `harbor/jobs/dock_clerk.drnjob` |
| [harboragenda_briefs.sbproj](../../Examples/Addons/HarborAgenda/harboragenda_briefs.sbproj) | `harboragenda/briefs/dock_clerk.drnbrief` |
| [millhaven_fleet.sbproj](../../Examples/Addons/Millhaven/millhaven_fleet.sbproj) | `millhaven/fleet/market_cart.drnveh`<br>`millhaven/fleet/survey_pod.drnveh` |
| [papermill_goods.sbproj](../../Examples/Addons/PaperMill/papermill_goods.sbproj) | `papermill/products/notebook.drngood`<br>`papermill/products/postcard.drngood` |
| [papermill_vendor.sbproj](../../Examples/Addons/PaperMillVendor/papermill_vendor.sbproj) | `papermillvendor/stalls/canal.drnvend` |
| [pinesteps_board.sbproj](../../Examples/Addons/PineSteps/pinesteps_board.sbproj) | `pinesteps/garden.drnboard`<br>`pinesteps/PineStepsReader.csx` |
| [quayside_notices.sbproj](../../Examples/Addons/Quayside/quayside_notices.sbproj) | `quayside/boards/market.drnboard` |
| [reedport_charter.sbproj](../../Examples/Addons/Reedport/reedport_charter.sbproj) | `reedport/charter/arcade.drnlaw`<br>`reedport/charter/ferry.drnlaw` |
| [willowquay_poll.sbproj](../../Examples/Addons/WillowQuay/willowquay_poll.sbproj) | `willowquay/polls/riverside.drnpoll` |

## PaperMill companion packaging

- [ ] Check that `papermill_goods` and `papermill_vendor` target the same local parent. Check the two product paths and single stall path against the table. Neither manifest requests the other through `PackageReferences`.
- [ ] Inspect the companion source tree for the canal vendor resource. Confirm its ordered references are `papermill.postcard` then `papermill.notebook`. Keep product definitions in PaperMill, marker placement in the map, and server source and price files out of both packs.

## Deferred local scenarios

Keep these cases pending. The [indexed local prerequisites](#indexed-local-clients) apply to every scenario. A scratch comparison does not require a running host.

**Deferred PaperMill scenario.** This requires a separately authorized, isolated run on this PC with two distinct local identities. Keep [shop prices](../Configuration/shop-prices.example.json) in host DATA at `darkrp/shop-prices.json` only. Preserve unrelated prices.

1. Enable Characters, Economy, Commerce and Inventory. Refresh with `rp_shop_refresh`. Verify both listings in `rp_shop` and the [vendor display order](Vendors.md). Use two ready accounts with enough funds and room below the limits. Record balances and `rp_inventory` separately. Space requests by at least 0.25 seconds per account.
2. A requests `rp_buy papermill.postcard` and B requests `rp_buy papermill.notebook`. Check that each sees only their own quote. Each confirms their own code with `rp_buy_confirm <code>` within 30 seconds. Expect one postcard and a debit of 5 for A, one notebook and a debit of 25 for B. Reusing either code must cause no second change.
3. Request fresh quotes. Remove both price entries and refresh successfully before confirmation. Expect both stale confirmations to fail, fresh vendor lookup to show no stall and both inventories and balances to remain unchanged. Remove the vendor pack first, then the products. Refresh and verify saved product IDs and quantities after reconnect. Restore both packs and approved prices, refresh and request new quotes for any further trial.

**Deferred reader upgrade scenario.** Upgrade the parent first while keeping the previous readers. Confirm their legacy calls still bind. Then switch Ash and Pine together and check freshly opened rp_notice_preview, rp_notice_next cycling and the card closing the previews. Upgrade Bell and Alder only after their respective adapters pass. Stop on unexpected behavior and preserve the failing revision set.

**Deferred Bell and Alder scenario.** Only for a separately authorized isolated run on this PC.

1. Record the parent and individual pack revisions. On two indexed local clients with separate DATA, start with neither pack. Verify no rp_notice_card or rp_notice_toggle alder card. Enable Bell alone, then both. Repeat with Alder first. For each combination check a fresh join and a late join, the expected board IDs in `rp_notices` and one listener per installed reader.
2. Use English on one client and French on the other. Check [Bell rp_notice_card](BellSquare.md#clean-client-acceptance-for-the-coordinator) and [Alder rp_notice_toggle alder](AlderYard.md#verification) independently. Open both one after the other and expect only the last one. Close both, then open rp_notice_toggle alder again. Confirm the other client's HUD stays unchanged.
3. Remove Bell while both boards are present. Verify `bellsquare.club` disappears and `alderyard.prints` still works. Restore Bell, then remove Alder. Verify the converse. Repeat after reconnect and scene recreation. Record hot unload separately from restart. After each remount expect one card on a fresh press.
4. In a separate test revision remove the French message, then test without the language file. Expect both English lines each time. Restore the language file and verify both French lines return. Remove the board while retaining the language file and expect no Alder card. Remove both packs and check for residual notices and callbacks.

**Deferred reader rollback scenario.** For a partial reader rollback, keep the newer compatible parent. Restore the previous script and matching board together or leave that pack disabled. An older rp_notice_preview reader can resume while its preview stays open. Restore both rp_notice_preview packs together if consistent input behavior is required. Before downgrading a parent, remove or roll back **every** reader that needs the newer calls. Recheck the exact combination with its matching trusted checkout, stage helper and binding record. Recreate the scene and verify a clean join and a late join.

## Mount and remove each pack

**Deferred local scenarios.** Apply the [one-PC prerequisites](#indexed-local-clients) before any separately authorized run. Test the unmodified IDs below first. Match namespaced IDs exactly. For a renamed pack, repeat with your own paths, IDs and matching host policy. A refresh failure can leave old state or suspend a listing. Confirm success before proceeding.

| Pack | Required setup and live observation | Removal and recovery |
| --- | --- | --- |
| Harbor | Approve `harbor.dock_clerk` with two seats. Refresh jobs and verify admission and rejection at capacity. | Withdraw approval, refresh, reconcile occupants, unmount and refresh again. Confirm no entry. |
| HarborAgenda | With Harbor approved, [review the brief](JobAgendas.md), run `rp_agendas_reload` and check `rp_agenda` as `harbor.dock_clerk`. | Revoke the text review, reload, unmount the companion and rediscover. Check the brief disappears without changing the job. Without Harbor, reject the unresolved reference. |
| PaperMill | Apply the [shop example](../Configuration/shop-prices.example.json), refresh and find `papermill.notebook` and `papermill.postcard` in `rp_shop`. | Remove both prices and refresh before unmount. Verify no listings and unchanged saved IDs and counts in `rp_inventory`. |
| [PaperMillVendor](Vendors.md) | Discover against approved PaperMill products. Verify `papermillvendor.canal` lists postcard before notebook. | Withdraw one approval and rebuild both catalogs. Expect failure with no vendor rows. Unmount the stall and expect successful empty discovery. |
| ClockLane | Supply a [compatible map](PropertyGroups.md) for `drn.old-town` or adapt the example. Bind all four keys. Refresh and inspect `clocklane.loft` and `clocklane.studio` with `rp_property`. | Remove related prices and bindings in a test map. Start without the pack. Verify no stale inspection or reassigned title. |
| Millhaven | Verify both [model dependencies](VehicleModels.md) on host and client. Apply [vehicle prices](../Configuration/vehicle-prices.example.json), refresh and expect `millhaven.market_cart` listed and `millhaven.survey_pod` blocked. | Remove prices, unmount and refresh. Check no stale listing. Restore definitions and pricing, refresh and verify again. |
| WillowQuay | Enable Characters and Voting with a ready voter and no competing ballot. Approve the exact question and labels. Pass `willowquay.riverside` to `rp_poll_open` and check all four choices via `rp_ballot`. | Let the poll finish. Remove approval and pack. Confirm no new poll opens for the missing ID. |
| Reedport | Discover `reedport.arcade` and `reedport.ferry`. Approve only the arcade rule and enact it via the [host law flow](../Laws.md). Verify `rp_laws 1` in a fresh scene after enactment. | Unmount in the same session if supported. Enacted wording should remain until repeal or scene end. Verify a fresh scene has no inherited rules. |
| Quayside | Find `quayside.market` in `rp_notices`. For `rp_read`, supply a [trusted map target](../NoticeboardInteraction.md) and check private delivery. | Remove the pack, reopen the browser and retry the marked read. Neither should show old text. |
| BellSquare | Verify `bellsquare.club` in the browser and a single rp_notice_card card from its fixed path. Close it to hide. | Recreate the scene without the pack. Check both browser and rp_notice_card, then reinstall and check for one listener. |
| AshPier | Open rp_notice_preview for `ashpier.tides`. Add PineSteps and confirm Ash Pier appears first, then rp_notice_next advances. | Remove AshPier. Open rp_notice_preview and verify only Pine Steps remains. |
| PineSteps | Open rp_notice_preview for `pinesteps.garden`. With AshPier present use rp_notice_next to select Pine Steps. Test duplicate requests and input focus. | Remove PineSteps. Confirm Ash Pier still draws. Remove both and expect no card. |
| AlderYard | Include the [compiled parent adapter](AlderYard.md#pack-layout), `alderyard.prints` and native language asset. Check rp_notice_toggle alder in English and French, then remove one French token and expect both English lines. | Remove the board and verify no card. Recreate without the pack and check for stale translations and callbacks. |

## Integrate and remove trusted source

These files have no `ParentPackage` or `Resources`. For offline checks, compile selected copies with their trusted caller in private scratch and retain server suffixes. Use simulated fixtures for lifecycle checks. All live scenarios in this table are deferred.

| Source | Dependency and expected behavior | Teardown check |
| --- | --- | --- |
| ArchiveJobs.Server.cs | Call `TryLoad`, approve `archive.sorter` and refresh jobs. Confirm admission. | Withdraw approval, refresh, dispose and refresh again. |
| [ClockLaneDoors.Server.cs](PropertyGroups.md#clocklane-dedicated-fixture) | Supply four distinct trusted collider objects on `drn.old-town` and inspect both groups after host refresh. | Fail the final attachment and check rollback. Dispose twice after success and verify unrelated components survive. |
| [HarborCustody.Server.cs](CustodyPoints.md#local-harbor-fixture) | On an isolated launch map verify `harbor.hall` for detention, `harbor.reception` for release and a separate public spawn. | Destroy the fixture group and verify both rows and the public fallback disappear. |
| PressJobs.Server.cs | Verify `press.proofreader` and `press.maintenance` with the [one-seat veto check](PressJobs.md). | Withdraw approval and refresh before scene teardown. Verify one registration on recreation. |
| BinderyProducts.cs | Include `bindery.bookmark` once in a fresh product candidate. | Omit the definition on rebuild and verify saved ID resolution reports it missing. |
| [ProductLookup.Server.cs](Products.md#inspect-a-saved-product-id) | In memory, resolve `papermill.notebook` and check the approved name. | Withdraw approval, then restore it in a fresh snapshot. Expect the same ID throughout and no profile access. |
| [CustodySummary.Server.cs](Events.md#combined-custody-example) | In isolation, reserve `harbor.custody_totals` first. Verify attachment fails and releases `harbor.term_limit`. | Retry after freeing the listener ID. Check one count per outcome, empty totals after scene replacement and no callbacks after disposal. |
| [PaperMillBrowser.Server.cs](Vendors.md#compiled-papermill-browser) | Read `papermillvendor.canal` with both products approved. Check the postcard precedes the notebook. | Unmount the stall or withdraw a product approval. Refresh and verify the whole listing clears. |
| BinderyBusiness.Server.cs | Include BinderyProducts.cs and [host pricing](Bindery.md). Refresh and verify cost 7 and limit 4. | [Check two outstanding quotes](Bindery.md#two-buyers-with-outstanding-quotes) during withdrawal and after same-ID restoration. Only fresh quotes may buy again. |
| BinderyPurchaseRule.Server.cs | At the [purchase gate](Rules.md#purchase-veto-for-limited-stock), register `bindery.short_supply`. Verify a second bookmark is vetoed without payment and other items are unaffected. | Dispose the handle. Check the usual host limit still applies and a changed quote cannot commit. |
| BinderyMilestone.Server.cs | To observe [confirmed purchases](Events.md#confirmed-purchases), attach `bindery.milestone`. Confirm one new bookmark receipt increments progress once. A quote or rejection must leave it unchanged. | Dispose the observer and verify the next instance starts empty. Verify repeated receipts separately in simulation. |
| CivicDirectory.Server.cs | Use a same-assembly host view and the law API. Check fresh text for `reedport.arcade`. | Repeal and refresh. Retire the scene and verify no stale detail. |
| StaffDirectory.Server.cs | Check [one authorized row](StaffDirectory.md) for `drn.citizen`, `drn.courier` and approved `harbor.dock_clerk`. | Disable the optional job, refresh and verify no stale label. Clear the row on disconnect or viewer revocation. |
| LibraryNotices.cs | Call `Register` once in the consuming catalog. Expect `library.returns`. | Rebuild without that contribution and discard the old view. |
| MarketNoticeRule.cs | Connect the host’s deny registry. Check `quayside.market_update` vetoes `quayside.market` only during updates. | Dispose the handle. Confirm this veto disappears and independent denials remain. |
| MarketNoticeUpdate.Server.cs | Verify the [scene gate](Rules.md#dedicated-map-read-veto) is wired to `rp_read`. Pause the Quayside marker and verify public browsing remains available. | Dispose the pause and retry. Recreate the scene and confirm no stale callback survives. |
| MarketActivity.cs | Attach `quayside.bakery_sign` to the committing module’s publisher. Observe a committed `quayside.bakery` change. | Dispose, publish another change and confirm the old observer stays unchanged. |
| DirectoryRefresh.Server.cs | Attach `directory.job_refresh`. Verify one pending refresh after two committed changes and none after a rejected request. | Dispose during a pending refresh and verify no stale work or callback after scene recreation. |

## Evidence and packaging gaps

The source examples contain 13 addon manifests and 22 files under Assets, including 16 definition IDs, one job agenda reference, four readers and one language resource. The 22 [compiled source files](../../Examples/Addons/Compiled) live separately. The isolated addon checks use simulated mounts.

### Clean-client qualification still required

**Deferred under INT-98.** These are future evidence requirements only. Leave all boxes open. Do not upload, subscribe, download, launch or use outside accounts to complete them. A private scratch copy or indexed local client cannot qualify Workshop delivery. The [three starting examples](README.md#choose-a-starting-point) cover distinct delivery paths.

- [ ] **Quayside data.** Join once at startup and once late. On both clients open `rp_notices` and verify the market heading and body. Unmount, start a fresh scene and reopen the browser. Confirm the old entry is absent.
- [ ] **BellSquare script.** Verify the packaged reader loads once per client. Open rp_notice_card on one focused client and confirm the other stays unchanged. Check release, focus loss, unmount and remount for stuck or doubled previews.
- [ ] **DirectoryRefresh server source.** Verify the compiled observer stays on the host. Confirm a committed job change sets a single pending refresh and a rejected attempt sets none. Dispose with a refresh pending, recreate the scene and confirm only the new observer receives changes.
- [ ] **Independent reviews.** Approve Harbor alone and verify no approved brief. Review the exact HarborAgenda text and reload. Change one word, confirm delivery stops, then review and reload again. Repeat the independent removal checks for PaperMill and its vendor.

- [ ] Confirm the actual parent package and all compiled assets and loose scripts in the distributable package. Check that clients receive no server source, host price or approval files.
- [ ] Mount independently packaged examples together. Check for path shadowing and duplicate IDs, then repeat with clean clients that have no author files installed.
- [ ] Verify the ClockLane map and Quayside target, both Millhaven models, AlderYard language switching and all four script listeners. Record missing dependencies and repeat the affected checks after correcting them.
- [ ] Record host policy rejection and recovery, private replies, saved items and titles across reconnect and restart, and stale callbacks after unloading. Keep clean scene restart and live hotload results separate.
