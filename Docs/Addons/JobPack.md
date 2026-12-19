# Generate a local job pack

Use [New-JobPack.ps1](New-JobPack.ps1) from the game root in PowerShell 7.4 or later on Windows. This private exercise creates one public job definition using the [Harbor format](../../Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob). No game launch, mount or upload is needed.

## Start with an empty workspace

The helper requires an existing, exclusive disposable folder on a fixed local drive. The example creates a fresh empty folder first. Check that your temporary directory is outside the game, installation and mount paths on this PC. Use a full path without links or relative segments.

```powershell
$ErrorActionPreference = 'Stop'
$workspace = Join-Path ([IO.Path]::GetTempPath()) ("jobs-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace | Out-Null
$fields = @{
    Workspace = $workspace
    JobId = 'elmbridge.archivist'
    DisplayName = 'Town Archivist'
}
$folder = & ./Docs/Addons/New-JobPack.ps1 @fields
$project = Get-Content -LiteralPath "$folder/elmbridge_jobs.sbproj" -Raw | ConvertFrom-Json
if ($project.Type -cne 'addon' -or "$($project.Org).$($project.Ident)" -cne 'local.elmbridge_jobs' -or
    $project.Metadata.ParentPackage -cne 'local.darkrp_next' -or
    $project.Resources -cne 'elmbridge_jobs/jobs/job_archivist.drnjob') { throw 'Check the manifest' }
$job = Get-Content -LiteralPath "$folder/Assets/$($project.Resources)" -Raw | ConvertFrom-Json
if ($job.SchemaVersion -ne 1 -or $job.JobId -cne $fields.JobId -or
    $job.DisplayName -cne $fields.DisplayName) { throw 'Check the job definition' }
Get-ChildItem -LiteralPath $folder -Recurse -File
$job
```

Expect exactly two files under `elmbridge_jobs`. The project ID is `local.elmbridge_jobs`. Its asset at `Assets/elmbridge_jobs/jobs/job_archivist.drnjob` contains only `SchemaVersion`, `JobId` and `DisplayName`. The stable job ID is `elmbridge.archivist`. Keep it when renaming Town Archivist.

## Choose IDs and check conflicts

Each part of `pack.job` must match `[a-z][a-z0-9_]{0,31}`. Use a nonblank name of up to 48 UTF-16 units without surrounding whitespace, control characters or angle brackets. The helper rejects `drn.citizen` and `drn.courier`.

The first ID part determines the output folder. Running again with `elmbridge.archivist` or `elmbridge.curator` in this workspace must fail without replacing the existing pack. Use a new workspace for revisions. Discard only your disposable copy when finished.

The helper cannot see other providers. The [job reader](../../Code/Roleplay/Extensions/AddonJobCatalog.cs) accepts the example alongside `harbor.dock_clerk`. A second definition of either ID rejects the entire candidate. Check all providers before selecting a copy. Keep pay, limits and [operator approvals](JobAdmission.md) separate. Generating or reading a definition does not make the job selectable.
