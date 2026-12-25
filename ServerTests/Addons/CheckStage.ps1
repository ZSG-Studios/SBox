#Requires -Version 7.4
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
. (Join-Path $PSScriptRoot 'OutsideScratch.ps1')
try {
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$helper = "$root/Examples/Addons/StageLocal.ps1"
$parent = (Resolve-Path ([IO.Path]::GetTempPath())).Path
$scratch = Join-Path $parent ("qa-stage-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null

function Get-StageSnapshot {
    (Get-ChildItem -LiteralPath $scratch -Recurse -Force -File | Sort-Object FullName | ForEach-Object {
        "$($_.FullName) $($_.LastWriteTimeUtc.Ticks) $((Get-FileHash -LiteralPath $_.FullName).Hash)"
    }) -join '|'
}

function Test-PrivateStage([string]$name, [switch]$Reject) {
    $stage = Join-Path $scratch $name
    $paired = $name -eq 'paired'
    $before = Get-StageSnapshot
    $failure = $null
    try {
        $json = & $helper -VerifyStage $stage -VerifyOverlay "$stage-public" -IncludePaperMill:$paired
    } catch { $failure = $_ }
    if ($before -cne (Get-StageSnapshot)) { throw "Verification modified $name" }
    if ($Reject) {
        if (!$failure) { throw "Accepted damaged $name" }
        return
    }
    if ($failure) { throw $failure }
    $report = $json | ConvertFrom-Json -AsHashtable
    $assets, $packs = if ($paired) { 10,6 } else { 7,4 }
    if ($report.status -cne 'local-only' -or $report.cleanClientVerified -ne $false -or
        $null -ne $report.workshopRevisions -or $report.game.package -cne 'local.darkrp_next' -or
        $report.game.sha256 -cne (Get-FileHash "$root/darkrp_next.sbproj").Hash -or
        $report.inputs.Count -ne ($assets + $packs) -or $report.overlay.Count -ne $assets -or
        $report.manifests.Count -ne $packs) { throw "Bad $name verification report" }
    foreach ($row in $report.inputs) {
        $file = Get-Item -LiteralPath "$stage/$($row.path)"
        if ($file.Length -ne $row.bytes -or (Get-FileHash -LiteralPath $file.FullName).Hash -cne $row.sha256) {
            throw "Wrong staged bytes for $file"
        }
        if ($file.Extension -eq '.sbproj') {
            $manifest = $report.manifests[$row.path]
            if ($manifest.parent -cne $report.game.package -or $manifest.sha256 -cne $row.sha256) { throw "Bad manifest $file" }
        } else {
            $path = $row.path.Split('/',2)[1]
            $public = @($report.overlay | Where-Object path -CEQ $path)
            if ($public.Count -ne 1 -or $public[0].bytes -ne $row.bytes -or $public[0].sha256 -cne $row.sha256 -or
                (Get-FileHash -LiteralPath "$stage-public/$path").Hash -cne $row.sha256) { throw "Wrong overlay for $file" }
        }
    }
    return $json
}

try {
    foreach ($name in 'base','paired') {
        $stage = Join-Path $scratch $name
        $paired = $name -eq 'paired'
        & $helper -Destination $stage -IncludePaperMill:$paired | Out-Null
        & $helper -OverlayFrom $stage -Destination "$stage-public" -IncludePaperMill:$paired | Out-Null
        $private = & $helper -VerifyStage $stage -IncludePaperMill:$paired | ConvertFrom-Json
        if ($null -ne $private.overlay) { throw "Stage-only report claimed public assets" }
        $result = Test-PrivateStage $name
        if (!$paired) { $baseline = $result }
    }
    $reader = "$scratch/paired-public/Assets/ashpier/AshPierReader.csx"
    $bytes = [IO.File]::ReadAllBytes($reader)
    try {
        [IO.File]::AppendAllText($reader,' ')
        Test-PrivateStage paired -Reject
    } finally { [IO.File]::WriteAllBytes($reader,$bytes) }
    if ((Test-PrivateStage paired) -cne $result) { throw 'Paired retry changed' }
    Remove-Item -LiteralPath "$scratch/paired/Harbor/harbor_jobs.sbproj"
    Test-PrivateStage paired -Reject
    if ((Test-PrivateStage base) -cne $baseline) { throw 'Base rollback changed' }
    'PASS isolated base and paired stage manifests, overlay hashes, read-only refusals and rollback'
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).Path
    if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne $parent.TrimEnd('\') -or
        (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected stage cleanup path' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
} finally { Remove-DrnOutsideScratch; Restore-DrnTemp $drnTempOld }
