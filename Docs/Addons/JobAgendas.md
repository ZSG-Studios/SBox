# Optional job agendas

[HarborAgenda](../../Examples/Addons/HarborAgenda) adds onboarding text for the [Harbor dock clerk](../../Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob). Mount both projects separately. The companion contains one [brief](../../Examples/Addons/HarborAgenda/Assets/harboragenda/briefs/dock_clerk.drnbrief) and no job definition, script or operator policy.

```json
{
  "JobId": "harbor.dock_clerk",
  "Instructions": "Start at the quay desk. Ask each arriving crew for its berth and cargo, then pass the tally to the next clerk at shift change."
}
```

## Generate an Elmbridge companion offline

First complete the [Town Archivist walkthrough](JobPack.md#start-with-an-empty-workspace) in a new private workspace on this PC. Continue from the game root in the same Windows PowerShell 7.4+ session. Pass the existing definition's exact ID to [New-JobAgendaPack.ps1](New-JobAgendaPack.ps1). The helper validates syntax and text locally. It cannot confirm that a host knows or approves the job.

```powershell
$archivist = Get-Content -LiteralPath "$folder/Assets/elmbridge_jobs/jobs/job_archivist.drnjob" -Raw | ConvertFrom-Json
if ($archivist.JobId -cne 'elmbridge.archivist') { throw 'Check the source job' }
$agenda = @{
    Workspace = $workspace
    JobId = $archivist.JobId
    Instructions = 'Start at the archive desk. Sort the return cards by shelf number.'
}
$companion = & ./Docs/Addons/New-JobAgendaPack.ps1 @agenda
$manifest = Get-Content -LiteralPath "$companion/elmbridgeagenda_briefs.sbproj" -Raw | ConvertFrom-Json
if ($manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $manifest.Resources -cne 'elmbridgeagenda/briefs/archivist.drnbrief') { throw 'Check the companion manifest' }
$brief = Get-Content -LiteralPath "$companion/Assets/$($manifest.Resources)" -Raw | ConvertFrom-Json
if ($brief.JobId -cne $archivist.JobId -or $brief.Instructions -cne $agenda.Instructions) {
    throw 'Check the brief'
}
$brief
```

Expect two sibling projects, `local.elmbridge_jobs` and `local.elmbridgeagenda_briefs`. The companion contains only its manifest and a brief with `JobId` and `Instructions`. Neither project contains approvals. A second attempt with the same prefix refuses the existing destination. Use another empty workspace for a revision.

The [agenda reader](../../Code/Roleplay/Extensions/JobAgendaCatalog.cs) accepts one matching brief. A missing job or two briefs for the same ID reject the whole candidate. Remove the companion before retiring the job. Discard the disposable copies when finished. This exercise performs no mount, host approval or player delivery.

## Check agenda pairings offline

After generating both projects, run [Get-JobAgendaReport.ps1](Get-JobAgendaReport.ps1) from the game root. Supply each public project once. The command reads [inventory rows](Get-PackInventory.ps1) and reports each referenced or defined job ID in ordinal order. Omit the provider for the second call, then restore it without changing any files.

```powershell
$pairing = './Docs/Addons/Get-JobAgendaReport.ps1'
$jobProject = Join-Path $folder 'elmbridge_jobs.sbproj'
$briefProject = Join-Path $companion 'elmbridgeagenda_briefs.sbproj'
& $pairing -Project @($jobProject, $briefProject)
& $pairing -Project $briefProject
& $pairing -Project @($briefProject, $jobProject)
```

Expect `Defined`, `MissingProvider`, then `Defined` for `elmbridge.archivist`. All three rows show `OneBrief`. A brief references a job and cannot supply its definition.

| Report value | What to check |
| --- | --- |
| `BuiltIn` | A brief targeting `drn.citizen` or `drn.courier` needs no addon job definition. Selection can still be disabled. |
| `ReservedId` | An addon tries to define a built-in ID. Change the addon ID. |
| `MissingProvider` | Supply the matching definition or retire the orphaned brief. |
| `DuplicateProvider` or `DuplicateBrief` | Review the filenames in `DefinitionProjects` and `BriefProjects`. Keep one definition and at most one brief per custom ID. |
| `NoBrief` | A job may omit its agenda. |

The report checks ID relationships only. Resolve conflicts across the whole set before review. A matching row cannot establish author identity, valid instructions, job approval or wording approval. Follow the separate [operator review](../Configuration/JobAgendaApprovals.md).

## Author and operator responsibilities

- **Author** — Point `JobId` at an existing canonical job. Join two parts matching `[a-z][a-z0-9_]{0,31}` with one dot. Supply one plain NFC line of 1–240 UTF-16 units. Use single spaces between words and omit outer whitespace, controls, format characters, malformed surrogates and angle brackets. Keep text public. Never interpret it as commands or markup.
- **Operator** — Review the companion independently of the job provider. An ID match cannot establish authorship. Follow [job admission](JobAdmission.md) to approve the job and its cap. Mounting the brief cannot grant the job, change pay or authorize an action.
- **Integrator** — Supply current trusted job IDs from successful job discovery on the host. Never derive this set from agenda assets or client input. An existing definition may be disabled. Recheck current assignment and operator approval before showing job-specific guidance.

## Independent approval and display

1. Keep `Characters` and `Jobs` enabled. The owner approves the job in `darkrp/job-approvals.json` and runs `rp_jobs_refresh` on the dedicated host. There is no separate agenda switch.
2. Review the public brief against the [wording example](../Configuration/job-agenda-approvals.example.json). Merge the reviewed entry into `darkrp/job-agenda-approvals.json`. Both files belong in private server `FileSystem.Data`. Run `rp_agendas_reload` and confirm success. Changing punctuation or spacing requires fresh review. Refreshing jobs alone never approves instructions.
3. As a ready clerk, use `rp_agenda` without arguments or open the Jobs topic in `rp_help` and choose **Read agenda**. Check private replies with F6. A missing initial review withholds the wording. A failed reload can preserve earlier reviews. Follow the [operator recovery steps](../Configuration/JobAgendaApprovals.md) to revoke or restore them.

### Language behavior

The Jobs guide translates its controls, including **Read agenda** in English and **Lire les consignes** in French. A blank or unresolved guide phrase falls back to the English control text. The host sends the exact approved `Instructions` line to every eligible reader regardless of client language. There is no per-language brief selection. Two briefs for the same job invalidate discovery even if they use different languages. To change the wording, replace the single brief and review the new text.

## Inspect candidate text in C#

Compile this helper as `AgendaReview.Server.cs` in a trusted server module with the game SDK. Call `AgendaReview.TryInspect(scene, out var agendas, out var error)` on the dedicated game thread in the current scene after a successful job refresh. The host recognizes both built-in IDs for matching briefs and includes approved optional jobs. This authoring check can return a valid brief before its wording is approved. Use `rp_agenda` for delivery so the host checks assignment and wording.

```csharp
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

internal static class AgendaReview
{
    internal static bool TryInspect( Scene scene, out IReadOnlyList<JobAgenda> agendas, out string error )
    {
        var ids = Rp.Jobs.GetAll().Select( job => Rp.Jobs.GetCanonicalId( job.Id ) )
            .Concat( Rp.Server.GetApprovedJobs( scene ).Select( job => job.Id ) );
        return JobAgendaCatalog.TryDiscover( ids, out agendas, out error );
    }
}
```

For an explicit sequence use `JobAgendaCatalog.TryBuild(resources, currentJobIds, out agendas, out error)`. Both methods return an ordinal, read-only snapshot. A job can have no agenda. A repeated or malformed trusted ID, duplicate brief, invalid text or unknown job rejects the whole agenda candidate with an error and an empty list. Job registration and host approvals remain independent.

## Removal and retry

1. Mount Harbor alone. With its ID in the current set, discovery succeeds with no agenda. Add HarborAgenda and rediscover. Expect one entry for `harbor.dock_clerk`. A second brief for this ID at another path must fail in either order.
2. Remove its wording approval and confirm a successful `rp_agendas_reload` before unmounting the companion. Discard prior snapshots. Fresh discovery succeeds without that entry. Verify the clerk's job and cap are unchanged. Remount, review the exact wording again and run `rp_agendas_reload` before checking `rp_agenda`.
3. If the job goes away first, rebuild with the new set of IDs. The orphaned brief must fail validation. Hide the old text until the matching job returns or the brief is removed. Clear the view on disconnect, scene change, job change or lost approval. A failed host refresh can leave old job metadata active, so verify the refresh result before supplying IDs.
