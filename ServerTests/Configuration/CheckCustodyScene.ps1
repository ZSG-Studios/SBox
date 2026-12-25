# Serialized files only. No scene loading or runtime placement checks.
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
$inspect = "$PSScriptRoot/../../Docs/Configuration/Inspect-CustodyScene.ps1"
$file = Join-Path ([IO.Path]::GetTempPath()) ("qa-custody-" + [guid]::NewGuid() + ".scene")
try {
    $cell = @{ __type='DarkRPNext.CustodyPointMarker'; PointId='town.cell'; Purpose=1 }
    $exitPoint = @{ __type='DarkRPNext.CustodyPointMarker'; PointId='town.exit'; Purpose='Release' }
    $spawn = @{ __type='Sandbox.SpawnPoint'; Priority=5 }
    $launch = @{ __type='Sandbox.MapInstance'; UseMapFromLaunch=$true; MapName='qa.town' }
    $jobs = "$PSScriptRoot/../../Docs/Configuration/Inspect-JobSpawnScene.ps1"
    $clerk = @{ __type='DarkRPNext.JobSpawnMarker'; PointId='town.desk'; JobId='harbor.dock_clerk' }
    $courier = @{ __type='DarkRPNext.JobSpawnMarker'; PointId='town.desk'; JobId='drn.courier' }
    $branch = @{ Name='Inactive'; Enabled=$false; Children=@(@{ Components=@($cell,$spawn,$courier) }) }
    $root = @{ Name='Town/West'; Components=@($launch,$clerk); Children=@(
        @{ Name='Point'; Components=@($cell) },
        @{ Name='Point'; Components=@($exitPoint) },
        @{ Name='Public'; Components=@($spawn) },
        $branch
    ) }
    $second = @{ Name='Other'; Enabled=$false; Components=@($launch) }
    $scene = @{ GameObjects=@($root,$second,@{ Components=@($spawn,$cell,$clerk) }) }
    function Read-TestCustodyInventory {
        $scene | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $file
        $hash = (Get-FileHash -LiteralPath $file).Hash
        $report = & $inspect -Scene $file
        $jobReport = & $jobs -Scene $file
        if ($jobReport.EnabledLaunchRoots -ne $report.EnabledLaunchRoots -or
            ($jobReport.LaunchRoots.Path -join ',') -cne ($report.LaunchRoots.Path -join ',')) {
            throw 'Custody and job traversal disagree on launch roots'
        }
        if ($hash -ne (Get-FileHash -LiteralPath $file).Hash) { throw 'Scene changed during inspection' }
        $report, $jobReport
    }
    $report, $jobReport = Read-TestCustodyInventory
    $hidden = $jobReport.Markers[1]
    if ($jobReport.Issues.Count -or $jobReport.Markers.Count -ne 2 -or
        $jobReport.Markers[0].Path -cne '/[0]Town%2FWest' -or !$jobReport.Markers[0].Enabled -or
        $jobReport.Markers[0].JobId -cne $clerk.JobId -or $hidden.JobId -cne $courier.JobId -or
        $hidden.Enabled -or !$hidden.ObjectEnabled -or !$hidden.ComponentEnabled -or
        $hidden.DisabledAncestor -cne '/[0]Town%2FWest/[3]Inactive') {
        throw 'Expected enabled root job marker and disabled descendant with explicit ancestor'
    }
    if ($report.EnabledLaunchRoots -ne 1 -or $report.LaunchRoots.Count -ne 2 -or $report.Issues.Count -or
        ($report.Markers.Purpose -join ',') -cne 'Detention,Release' -or
        ($report.Markers.Path -join ',') -cne '/[0]Town%2FWest/[0]Point,/[0]Town%2FWest/[1]Point' -or
        $report.PublicCandidates.Count -ne 1 -or $report.PublicCandidates[0].Priority -ne '5') {
        throw 'Expected only enabled descendants of the single launch root'
    }
    $branch.Enabled = $true
    $report, $jobReport = Read-TestCustodyInventory
    if ($jobReport.Issues -cnotcontains 'Duplicate PointId town.desk' -or !$jobReport.Markers[1].Enabled) {
        throw 'Expected map-wide duplicate across different jobs after enabling parent'
    }
    if ($report.Issues -cnotcontains 'Duplicate PointId town.cell' -or $report.Markers.Count -ne 3) {
        throw 'Expected duplicate point after enabling ancestor'
    }
    $second.Enabled = $true
    $report, $jobReport = Read-TestCustodyInventory
    if ($jobReport.Markers.Count -or $jobReport.Issues -cnotcontains 'Ambiguous enabled launch roots') {
        throw 'Competing launch roots must not pool job markers'
    }
    if ($report.EnabledLaunchRoots -ne 2 -or $report.Issues -cnotcontains 'Ambiguous enabled launch roots' -or
        $report.Markers.Count -or $report.PublicCandidates.Count) { throw 'Competing launch roots must not pool points' }
    $partial = @()
    $rejected = $false
    try { & $inspect -Scene $file,"$file.json" | ForEach-Object { $partial += $_ } }
    catch { $rejected = $_.Exception.Message -like '*explicit local .scene*' }
    if (!$rejected -or $partial.Count) { throw 'Expected buffered rejection of a non-scene path' }
    'Verified serialized custody and job scene inventories and buffered rejection'
} finally {
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
}
} finally { Restore-DrnTemp $drnTempOld }
