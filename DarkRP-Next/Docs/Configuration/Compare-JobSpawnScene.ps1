#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate
)
$ErrorActionPreference = 'Stop'

function Get-SpawnIndex($Report) {
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($marker in $Report.Markers) {
        # Keep a key with no selected marker when identity is ambiguous, even if disabled.
        $id = $marker.PointId
        if ($index.ContainsKey($id) -or $id -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
            $index[$id] = $null
        } else {
            $index[$id] = $marker
        }
    }
    return $index
}

$old, $new = & "$PSScriptRoot/Inspect-JobSpawnScene.ps1" -Scene $Before,$Candidate
foreach ($report in $old,$new) {
    if ($report.EnabledLaunchRoots -ne 1) {
        throw "Cannot compare $($report.Scene) - $($report.Issues -join ', '). Inspect each scene separately."
    }
}

$left = Get-SpawnIndex $old
$right = Get-SpawnIndex $new
$ids = [Collections.Generic.SortedSet[string]]::new($left.Keys, [StringComparer]::Ordinal)
$ids.UnionWith($right.Keys)
$changes = @(foreach ($id in $ids) {
    $a = $left[$id]
    $b = $right[$id]
    $change = if (($left.ContainsKey($id) -and !$a) -or ($right.ContainsKey($id) -and !$b)) {
        'Ambiguous'
    } elseif (!$a) {
        'Added'
    } elseif (!$b) {
        'Missing'
    } else {
        if (!$a.JobId.Equals($b.JobId)) { 'Reassigned' }
        if ($a.Enabled -ne $b.Enabled) {
            if ($b.Enabled) { 'Enabled' } else { 'Disabled' }
        }
    }
    if (!$change) { continue }
    [pscustomobject]@{
        PointId = $id
        Change = $change -join ', '
        BeforeJobId = if ($a) { $a.JobId }
        CandidateJobId = if ($b) { $b.JobId }
        BeforeEnabled = if ($a) { $a.Enabled }
        CandidateEnabled = if ($b) { $b.Enabled }
    }
})
[pscustomobject]@{
    Before = $old.Scene
    Candidate = $new.Scene
    BeforeIssues = $old.Issues
    CandidateIssues = $new.Issues
    Changes = $changes
}
