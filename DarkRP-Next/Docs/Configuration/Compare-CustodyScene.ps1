#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate
)
$ErrorActionPreference = 'Stop'

function Get-PointIndex($Report, [bool] $Public) {
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($enabled in $true,$false) {
        $entries = if ($Public) {
            if ($enabled) { $Report.PublicCandidates } else { $Report.DisabledPublicCandidates }
        } else {
            if ($enabled) { $Report.Markers } else { $Report.DisabledMarkers }
        }
        foreach ($entry in $entries) {
            $key = if ($Public) { $entry.Path } else { $entry.PointId }
            $value = if ($Public) { $entry.Priority } else { $entry.Purpose }
            if ($index.ContainsKey($key)) {
                $index[$key] = 'Ambiguous'
            } else {
                $state = if ($enabled) { 'Enabled' } else { 'Disabled' }
                $index[$key] = "$state $value".TrimEnd()
            }
        }
    }
    return $index
}

$old, $new = & "$PSScriptRoot/Inspect-CustodyScene.ps1" -Scene $Before,$Candidate
foreach ($report in $old,$new) {
    if ($report.EnabledLaunchRoots -ne 1) {
        throw "Cannot compare $($report.Scene) - $($report.Issues -join ', '). Inspect each scene separately."
    }
}

$changes = @(foreach ($public in $false,$true) {
    $kind = if ($public) { 'Public' } else { 'Marker' }
    $left = Get-PointIndex $old $public
    $right = Get-PointIndex $new $public
    $keys = [Collections.Generic.SortedSet[string]]::new($left.Keys, [StringComparer]::Ordinal)
    $keys.UnionWith($right.Keys)
    foreach ($key in $keys) {
        $a = $left[$key]
        $b = $right[$key]
        $change = if ('Ambiguous' -in $a,$b) { 'Ambiguous' }
            elseif (!$a) { 'Added' }
            elseif (!$b) { 'Missing' }
            elseif ($a.StartsWith('Enabled') -and $b.StartsWith('Disabled')) { 'Disabled' }
            elseif ($a.StartsWith('Disabled') -and $b.StartsWith('Enabled')) { 'Enabled' }
            elseif (!$a.Equals($b)) { 'Changed' }
            else { continue }
        [pscustomobject]@{ Kind = $kind; Key = $key; Change = $change; Before = $a; Candidate = $b }
    }
})
[pscustomobject]@{
    Before = $old.Scene
    Candidate = $new.Scene
    BeforeIssues = $old.Issues
    CandidateIssues = $new.Issues
    Changes = $changes
}
