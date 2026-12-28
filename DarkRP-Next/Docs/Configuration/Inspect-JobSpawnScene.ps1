#Requires -Version 7.0
# Serialized inventory only. Never follow asset references or select a runtime map.
[CmdletBinding()]
param([Parameter(Mandatory)][string[]] $Scene)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SceneInventory.Private.ps1')

function Get-JobSpawnInventory([string] $File) {
    $inventory = Read-LaunchScene $File 'DarkRPNext.JobSpawnMarker'
    $roots = @($inventory.Roots | Where-Object Enabled)
    $issues = [Collections.Generic.List[string]]::new()
    $markers = [Collections.Generic.List[object]]::new()
    if (!$roots.Count) { $issues.Add('Missing enabled launch root') }
    if ($roots.Count -gt 1) { $issues.Add('Ambiguous enabled launch roots') }
    if ($roots.Count -eq 1) {
        $root = $roots[0]
        if ([string]::IsNullOrWhiteSpace($root.MapName)) { $issues.Add('Missing launch MapName') }
        $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $owners = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $pattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'
        foreach ($point in $inventory.Points) {
            # Unlike custody, job spawn discovery includes the root object.
            if (!$point.Path.Equals($root.Path) -and
                !$point.Path.StartsWith($root.Path + '/', [StringComparison]::Ordinal)) { continue }
            $job = Get-SceneString $point.Fields 'JobId'
            $id = Get-SceneString $point.Fields 'PointId'
            $markers.Add([pscustomobject]@{
                Path = $point.Path
                JobId = $job
                PointId = $id
                Enabled = $point.Enabled
                DisabledAncestor = $point.DisabledAncestor
                ObjectEnabled = $point.ObjectEnabled
                ComponentEnabled = $point.ComponentEnabled
            })
            if (!$point.Enabled) { continue }
            if ($job -cnotmatch $pattern) { $issues.Add("Invalid JobId at $($point.Path)") }
            if ($id -cnotmatch $pattern) { $issues.Add("Invalid PointId at $($point.Path)") }
            elseif (!$ids.Add($id)) { $issues.Add("Duplicate PointId $id") }
            if (!$owners.Add($point.Path)) { $issues.Add("Multiple markers at $($point.Path)") }
        }
        if (!$owners.Count) { $issues.Add('No enabled job spawn markers') }
    }
    [pscustomobject]@{
        Scene = $inventory.Scene
        LaunchRoots = $inventory.Roots.ToArray()
        EnabledLaunchRoots = $roots.Count
        Markers = $markers.ToArray()
        Issues = $issues.ToArray()
    }
}

$reports = foreach ($file in $Scene) { Get-JobSpawnInventory $file }
$reports