# Town Archivist from definition to salary preview

This private exercise uses PowerShell 7.4+ on Windows. Stay in one session at the game root. Use an exclusive disposable workspace on this PC outside the game, installation and mount paths. The example models one optional job and starts with empty policies. Keep all operator files outside the two public projects.

## Generate the two projects

1. Run the [empty workspace block](JobPack.md#start-with-an-empty-workspace) once. It creates `local.elmbridge_jobs` in `$folder`. Check that the job ID is `elmbridge.archivist`.
2. Run the [companion block](JobAgendas.md#generate-an-elmbridge-companion-offline) once using that workspace. It creates `local.elmbridgeagenda_briefs` in `$companion`. Compare the brief's ID with the job definition. Each project contains a manifest and one asset.
3. As the operator, run only the [private approval setup block](JobAdmission.md#from-a-generated-job-to-a-private-approval). Reuse the generated folder. This creates an empty baseline and a proposed one-seat rule in `$workspace/operator`.

## Inventory the public files

After steps 1 and 2, stay in the same PowerShell session. The [inventory command](Get-PackInventory.ps1) reads the two manifests and their listed JSON assets on a fixed local drive. It needs no operator files.

```powershell
$inventory = './Docs/Addons/Get-PackInventory.ps1'
$jobProject = Join-Path $folder 'elmbridge_jobs.sbproj'
$briefProject = Join-Path $companion 'elmbridgeagenda_briefs.sbproj'
& $inventory -Project @($jobProject, $briefProject) | Format-Table
```

Expect two rows in request order. Each includes the project filename and an asset path relative to that project's `Assets` folder.

| ResourceType | Path | ContentId |
| --- | --- | --- |
| Job | `elmbridge_jobs/jobs/job_archivist.drnjob` | `elmbridge.archivist` |
| JobAgenda | `elmbridgeagenda/briefs/archivist.drnbrief` | `elmbridge.archivist` |

For a missing-file rehearsal, copy only the companion manifest to a separate empty folder. Keep the complete original pair untouched.

```powershell
$incomplete = Join-Path $workspace 'manifest-only'
New-Item -ItemType Directory -Path $incomplete -ErrorAction Stop | Out-Null
$missing = Join-Path $incomplete 'elmbridgeagenda_briefs.sbproj'
Copy-Item -LiteralPath $briefProject -Destination $missing
try {
    & $inventory -Project @($jobProject, $missing)
    throw 'Expected a missing brief'
} catch {
    if ($_.Exception.Message -notlike 'Missing or unreadable elmbridgeagenda/briefs/archivist.drnbrief*') { throw }
    $_.Exception.Message
}
& $inventory -Project @($jobProject, $briefProject)
```

The incomplete request reports the missing brief with no partial job row. Selecting the original projects restores both rows. For multi-resource packs the command follows the newline-separated `Resources` order. Use the lowercase, forward-slash paths produced by the [generators](README.md#local-pack-generators). Linked paths, repeated resource paths, unsupported extensions and malformed IDs stop the report.

The command never scans for unlisted files, runs pack code, mounts assets or changes inputs. It checks content IDs only. A shared ID does not prove compatibility, approval or availability. Check each resource's wording and other fields with its own reader.

For an optional [dependency-order rehearsal](PackDependencies.md#rehearse-an-explicit-project-set), use PowerShell 7.6+ and the two original project paths. No operator files are needed.

### Check for resource conflicts

Use the same explicit manifest paths. Supply each project once. This read-only check returns only conflict groups.

```powershell
$conflicts = @(& $inventory -Project @($jobProject, $briefProject) -ConflictsOnly)
foreach ($conflict in $conflicts) {
    $conflict | Select-Object Kind, Key, Count
    $conflict.Entries | Format-Table ProjectNumber, Project, ResourceType, Path, ContentId
}
```

Expect zero groups for this pair. A job and its agenda share an ID intentionally. The command checks each exact ID within its resource type and checks relative asset paths across the entire request.

| Example with a second job project | Report |
| --- | --- |
| Same ID, different asset path | `ContentId` with key `Job:elmbridge.archivist` |
| Different ID, same asset path | `Path` with key `elmbridge_jobs/jobs/job_archivist.drnjob` |
| Same ID and same path | Both groups |

`ProjectNumber` counts from 1 in your input order, so two manifests with identical filenames remain distinguishable. A missing or invalid input stops the entire report. Resolve the error and rerun before interpreting an empty result. This check covers only the supplied inventory. It cannot see other mounts or compiled registrations.

## Compare admission and wording separately

Inspect the author, job and instructions before preparing a review. The proposed wording below is deliberately written out so a later edit to the brief cannot silently change the operator's decision.

```powershell
$id = 'elmbridge.archivist'
$briefPath = Join-Path $companion 'Assets/elmbridgeagenda/briefs/archivist.drnbrief'
$review = Join-Path $privateDir 'job-agenda-approvals.json'
$compareAgenda = './Docs/Configuration/Compare-JobAgendaApprovals.ps1'
$admission = & ./Docs/Configuration/Compare-JobApprovals.ps1 -Before $before -Candidate $candidate -Definitions @($definition)
if ($admission.JobId -cne $id -or !$admission.Defined -or $admission.Candidate -cne 'Approved' -or
    $admission.MaxOccupants -ne 1) { throw 'Check the job and seat proposal' }
& $compareAgenda -Before $before -Candidate $before -Briefs @($briefPath)
'{"elmbridge.archivist":{"Instructions":"Start at the archive desk. Sort the return cards by shelf number."}}' |
    Set-Content -LiteralPath $review -Encoding utf8
& $compareAgenda -Before $before -Candidate $review -Briefs @($briefPath)
```

Expect `Unreviewed` followed by `ExactMatch` for `elmbridge.archivist`. The [admission comparison](../Configuration/README.md#compare-private-job-approvals-offline) checks the seat rule. The [wording comparison](../Configuration/JobAgendaApprovals.md#compare-local-reviews-before-reloading) checks the supplied brief against the private review. Neither command applies policy, verifies a mount or starts a server.

## Catch a revision and recover a missing brief

Generate a second companion in a separate folder. Keep the original review unchanged. Compare one revision at a time. An empty array models an absent brief without deleting any files.

```powershell
$revision = $agenda.Clone()
$revision.Workspace = Join-Path $workspace 'revision-2'
New-Item -ItemType Directory -Path $revision.Workspace -ErrorAction Stop | Out-Null
$revision.Instructions = 'Start at the archive desk. Sort the return cards by date.'
$revisedPack = & ./Docs/Addons/New-JobAgendaPack.ps1 @revision
$revisedPath = Join-Path $revisedPack 'Assets/elmbridgeagenda/briefs/archivist.drnbrief'
& $compareAgenda -Before $review -Candidate $review -Briefs @($revisedPath)
& $compareAgenda -Before $review -Candidate $review -Briefs @()
& $compareAgenda -Before $review -Candidate $review -Briefs @($briefPath)
```

| Input | Result | BlocksReload |
| --- | --- | --- |
| Revised instructions | TextMismatch | True |
| No brief | MissingBrief | True |
| Original brief restored | ExactMatch | False |

All three rows should show `elmbridge.archivist` and `ReviewChanged = False`. That flag compares the review files only. Stop on either blocking result. Restore the matching brief or review the full revision before preparing a new private candidate. If retiring the brief, [withdraw the wording review](../Configuration/JobAgendaApprovals.md) separately from the seat rule.

## Preview the complete setup offline

Continue after [comparing admission and wording](#compare-admission-and-wording-separately). Select the original brief. Run [Test-JobSetup.ps1](../Configuration/Test-JobSetup.ps1) from the game root with its [operator dependencies](../Configuration/README.md#check-a-complete-job-setup-offline). Keep the one-seat rule and wording review. Create three more files under the private operator directory, outside both generated packs.

```powershell
$testSetup = './Docs/Configuration/Test-JobSetup.ps1'
$preview = Join-Path $privateDir 'preview'
New-Item -ItemType Directory -Path $preview -ErrorAction Stop | Out-Null
$setup = @{
    BuiltinJobs = Join-Path $preview 'builtin-jobs.json'
    Approvals = $candidate
    AgendaApprovals = $review
    Salaries = Join-Path $preview 'salaries.json'
    Tax = Join-Path $preview 'salary-tax.json'
    Definitions = @($definition)
    Briefs = @($briefPath)
}
'{}' | Set-Content -LiteralPath $setup.BuiltinJobs -Encoding utf8
'{"IntervalSeconds":600,"PayAutomatically":false,"Amounts":{"elmbridge.archivist":75}}' |
    Set-Content -LiteralPath $setup.Salaries -Encoding utf8
'{"RateBasisPoints":1250}' | Set-Content -LiteralPath $setup.Tax -Encoding utf8
& $testSetup @setup | Format-Table
```

Expect Citizen, Courier and `elmbridge.archivist`. The Archivist row shows `Approved`, a cap of 1 and `ExactMatch`. For the illustrative 600-second interval, 12.5% of 75 rounds down to 9 tax, leaving 66 net. This offline quote gives no payment, seat or evidence of live availability.

### Recover from missing inputs

Try two independent changes on copies of the argument list. The first keeps the wording review but supplies no brief. The second uses a separate salary file naming an unknown job.

```powershell
$noBrief = $setup.Clone()
$noBrief.Briefs = @()
$unknown = $setup.Clone()
$unknown.Salaries = Join-Path $preview 'unknown-job.json'
'{"Amounts":{"elmbridge.unknown":75}}' | Set-Content -LiteralPath $unknown.Salaries -Encoding utf8
try {
    & $testSetup @noBrief
    throw 'Expected rejection of the missing brief'
} catch {
    if ($_.Exception.Message -notlike '*elmbridge.archivist*MissingBrief*') { throw }
    $_.Exception.Message
}
try {
    & $testSetup @unknown
    throw 'Expected rejection of the unknown job'
} catch {
    if ($_.Exception.Message -notlike '*elmbridge.unknown*ActiveJobIds*') { throw }
    $_.Exception.Message
}
& $testSetup @setup | Format-Table
```

Each rejected set should produce a diagnostic and no partial preview. Selecting the original brief and salary file restores all three rows. Neither failure requires editing a public asset. Discard the disposable workspace when finished.
