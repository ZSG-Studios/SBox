# Called after CheckCivic has compiled the real readers and isolated storage.
param([string]$Root)
. (Join-Path $PSScriptRoot '..\..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
$scratch = [IO.Directory]::CreateTempSubdirectory('qa-agenda-').FullName
try {
    $generator = "$Root/Docs/Addons/New-JobAgendaPack.ps1"
    $id = 'elmbridge.archivist'
    $text = 'Check the "été" shelf, then file today''s cards.'
    $pack = & $generator -Workspace $scratch -JobId $id -Instructions $text
    $manifest = Get-Content -LiteralPath "$pack/elmbridgeagenda_briefs.sbproj" -Raw | ConvertFrom-Json
    if ($pack -cne [IO.Path]::Combine($scratch,'elmbridgeagenda_briefs') -or $manifest.Ident -cne 'elmbridgeagenda_briefs' -or $manifest.Type -cne 'addon' -or
        $manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or $manifest.IncludeSourceFiles -isnot [bool] -or
        $manifest.IncludeSourceFiles -or $manifest.Resources -cne 'elmbridgeagenda/briefs/archivist.drnbrief' -or
        @(Get-ChildItem -LiteralPath $pack -File -Force -Recurse).Count -ne 2) {
        throw 'Generated companion must contain only a parent manifest and one brief'
    }
    $brief = "$pack/Assets/$($manifest.Resources)"
    $original = Get-Content -LiteralPath $brief -Raw
    [GameManager]::CheckGeneratedAgenda($original,$id,$text)
    $refused = $false
    try { & $generator -Workspace $scratch -JobId $id -Instructions 'New copy.' | Out-Null }
    catch { $refused = $_.Exception.Message -like 'Destination already exists*' }
    if (!$refused -or (Get-Content -LiteralPath $brief -Raw) -cne $original) { throw 'Companion overwritten' }

    $review = "$scratch/review.json"
    $empty = "$scratch/empty.json"
    @{ $id = @{ Instructions = $text } } | ConvertTo-Json | Set-Content -LiteralPath $review
    Set-Content -LiteralPath $empty -Value '{}'
    $compare = "$Root/Docs/Configuration/Compare-JobAgendaApprovals.ps1"
    foreach ($mode in 'ExactMatch','Case','Punctuation','MissingBrief','Withdrawn','Unreviewed') {
        $before = if ($mode -eq 'Unreviewed') { $empty } else { $review }
        $next = if ($mode -in 'Withdrawn','Unreviewed') { $empty } else { $review }
        $paths = @(if ($mode -ne 'MissingBrief') { $brief })
        $copy = $original | ConvertFrom-Json
        if ($mode -eq 'Case') { $copy.Instructions = $text.Replace('Check','check') }
        if ($mode -eq 'Punctuation') { $copy.Instructions = $text.TrimEnd('.') + '!' }
        $copy | ConvertTo-Json | Set-Content -LiteralPath $brief
        $rows = @(& $compare -Before $before -Candidate $next -Briefs $paths)
        $expected = if ($mode -in 'Case','Punctuation') { 'TextMismatch' } else { $mode }
        if ($rows.Count -ne 1 -or $rows[0].JobId -cne $id -or $rows[0].Result -cne $expected -or
            $rows[0].BriefPresent -ne ($paths.Count -eq 1) -or $rows[0].ReviewChanged -ne ($next -ne $before)) {
            throw "Wrong agenda report for $mode"
        }
        [GameManager]::CheckAgendaComparison($original,(Get-Content -LiteralPath $before -Raw),
            (Get-Content -LiteralPath $next -Raw),$copy.Instructions,($paths.Count -eq 1),$rows[0].BlocksReload,$mode)
    }
    $duplicate = $false
    try { & $compare -Before $review -Candidate $review -Briefs @($brief,$brief) | Out-Null }
    catch { $duplicate = $_.Exception.Message -like 'Duplicate brief*' }
    $jobs = & "$Root/Docs/Addons/New-JobPack.ps1" -Workspace $scratch -JobId $id -DisplayName 'Town Archivist'
    [GameManager]::CheckElmbridge((Get-Content "$jobs/Assets/elmbridge_jobs/jobs/job_archivist.drnjob" -Raw))
    if (!$duplicate) { throw 'Repeated brief not rejected' }

    $inventory = "$Root/Docs/Addons/Get-PackInventory.ps1"
    $projects = @("$jobs/elmbridge_jobs.sbproj","$pack/elmbridgeagenda_briefs.sbproj")
    if ($PSVersionTable.PSVersion -ge [version]'7.6') {
        & "$PSHOME/pwsh.exe" -NoProfile -File "$Root/ServerTests/Addons/CheckPackOrder.ps1" -Workspace $scratch -Job $projects[0] -Agenda $projects[1]
        if ($LASTEXITCODE) { throw 'Offline pack order checks failed' }
    }
    $scene = "$scratch/jobs.scene"
    $markers = foreach ($job in $id,'elmbridge.absent','drn.courier') {
        @{ Name=$job; Components=@(@{ __type='DarkRPNext.JobSpawnMarker'; JobId=$job; PointId=$job.Replace('drn.','town.') }) }
    }
    @{ GameObjects=@(@{
        Name='Town'; Components=@(@{ __type='Sandbox.MapInstance'; UseMapFromLaunch=$true; MapName='qa.town' })
        Children=$markers
    }) } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $scene
    $markerReport = "$Root/Docs/Addons/Get-JobMarkerReport.ps1"
    foreach ($case in 'empty','agenda','paired','removed') {
        $provided = @()
        if ($case -ne 'empty') { $provided += $projects[1] }
        if ($case -eq 'paired') { $provided += $projects[0] }
        $rows = @(& $markerReport -Scene $scene -Project $provided)
        $archivist = $rows | Where-Object JobId -CEQ $id
        $missing = $rows | Where-Object JobId -CEQ 'elmbridge.absent'
        $builtIn = $rows | Where-Object JobId -CEQ 'drn.courier'
        $expected = if ($case -eq 'paired') { 'Matched' } else { 'Missing' }
        $project = if ($case -eq 'paired') { 'elmbridge_jobs.sbproj' }
        if ($rows.Count -ne 3 -or $archivist.Mapping -cne $expected -or $archivist.Project -cne $project -or
            !$archivist.Enabled -or $missing.Mapping -cne 'Missing' -or $missing.Project -or
            $builtIn.Mapping -cne 'BuiltIn' -or $builtIn.Project) { throw "Unexpected job marker mapping in $case" }
    }
    'PASS serialized job markers distinguish agenda, provider, missing and built-in jobs'
    $pairReport = "$Root/Docs/Addons/Get-JobAgendaReport.ps1"
    $extra = "$jobs/second_jobs.sbproj"
    $second = Get-Content -LiteralPath $projects[0] -Raw | ConvertFrom-Json
    $second.Ident = 'second_jobs'
    $second | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $extra
    $providers = @($projects[1])
    foreach ($target in 'MissingProvider','Defined','DuplicateProvider') {
        if ($target -eq 'Defined') { $providers += $projects[0] }
        if ($target -eq 'DuplicateProvider') { $providers += $extra }
        $pairs = @(& $pairReport -Project $providers)
        if ($pairs.Count -ne 1 -or $pairs[0].JobId -cne $id -or $pairs[0].Target -cne $target -or
            $pairs[0].Agenda -cne 'OneBrief' -or $pairs[0].DefinitionProjects.Count -ne ($providers.Count - 1) -or
            ($pairs[0].BriefProjects -join ',') -cne 'elmbridgeagenda_briefs.sbproj') {
            throw "Unexpected agenda pairing for $target"
        }
    }
    'PASS agenda orphan, single and duplicate provider'
    $items = @(& $inventory -Project $projects)
    if ($items.Count -ne 2 -or ($items.ResourceType -join ',') -cne 'Job,JobAgenda' -or
        ($items.ContentId -join ',') -cne "$id,$id" -or @(& $inventory -Project $projects -ConflictsOnly).Count) {
        throw 'Job and agenda should share the job ID without a conflict'
    }
    $manifest.Resources += "`nelders/briefs/missing.drnbrief"
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $projects[1]
    $partial = @()
    $failed = $false
    try { & $inventory -Project $projects | ForEach-Object { $partial += $_ } }
    catch { $failed = $_.Exception.Message -like 'Missing or unreadable *missing.drnbrief*' }
    if (!$failed -or $partial.Count) { throw 'Missing last resource must stop inventory before any output' }
    'PASS paired job and agenda inventory and late resource failure'
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).Path
    if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne [IO.Path]::GetTempPath().TrimEnd('\') -or
        (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected agenda cleanup path' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
} finally { Restore-DrnTemp $drnTempOld }
