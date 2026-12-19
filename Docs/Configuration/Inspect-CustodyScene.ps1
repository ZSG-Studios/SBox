#Requires -Version 7.0
# Serialized inventory only. Never follow asset references or select a runtime map.
[CmdletBinding()]
param([Parameter(Mandatory)][string[]] $Scene)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SceneInventory.Private.ps1')

function Get-CustodyInventory([string] $File) {
    $inventory = Read-LaunchScene $File @('DarkRPNext.CustodyPointMarker','Sandbox.SpawnPoint')
    $roots = @($inventory.Roots | Where-Object Enabled)
    $issues = [Collections.Generic.List[string]]::new()
    if (!$roots.Count) { $issues.Add('Missing enabled launch root') }
    if ($roots.Count -gt 1) { $issues.Add('Ambiguous enabled launch roots') }

    # Never pool points from competing launch roots.
    $markers = [Collections.Generic.List[object]]::new()
    $spawns = [Collections.Generic.List[object]]::new()
    $disabledMarkers = [Collections.Generic.List[object]]::new()
    $disabledSpawns = [Collections.Generic.List[object]]::new()
    if ($roots.Count -eq 1) {
        $root = $roots[0]
        if ([string]::IsNullOrWhiteSpace($root.MapName)) { $issues.Add('Missing launch MapName') }
        $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $owners = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($point in $inventory.Points) {
            $marker = $point.Type -ceq 'DarkRPNext.CustodyPointMarker'
            if ($point.Enabled -and $marker -and $point.Path.Equals($root.Path)) { $issues.Add('Marker on launch root') }
            if (!$point.Path.StartsWith($root.Path + '/', [StringComparison]::Ordinal)) { continue }
            $fields = $point.Fields
            if (!$marker) {
                $priority = if ($fields.ContainsKey('Priority')) { $fields['Priority'].GetRawText() }
                $list = $spawns
                if (!$point.Enabled) { $list = $disabledSpawns }
                $list.Add([pscustomobject]@{ Path = $point.Path; Priority = $priority })
                continue
            }
            $id = Get-SceneString $fields 'PointId'
            $purpose = Get-SceneString $fields 'Purpose'
            if ($fields['Purpose'].ValueKind -eq 'Number') {
                $purpose = switch ($fields['Purpose'].GetRawText()) { '1' { 'Detention' } '2' { 'Release' } }
            }
            if ($purpose -cnotin 'Detention','Release') {
                $purpose = 'Unknown'
                if ($point.Enabled) { $issues.Add("Invalid purpose at $($point.Path)") }
            }
            $entry = [pscustomobject]@{ Path = $point.Path; PointId = $id; Purpose = $purpose }
            if (!$point.Enabled) { $disabledMarkers.Add($entry); continue }
            if ($id -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') { $issues.Add("Invalid PointId at $($point.Path)") }
            if (!$ids.Add($id)) { $issues.Add("Duplicate PointId $id") }
            if (!$owners.Add($point.Path)) { $issues.Add("Multiple markers at $($point.Path)") }
            $markers.Add($entry)
        }
        foreach ($purpose in 'Detention','Release') {
            if (!$markers.Exists({param($m) $m.Purpose -ceq $purpose})) { $issues.Add("Missing $purpose marker") }
        }
        if (!$spawns.Count) { $issues.Add('Missing public SpawnPoint') }
    }
    [pscustomobject]@{
        Scene = $inventory.Scene
        LaunchRoots = $inventory.Roots.ToArray()
        EnabledLaunchRoots = $roots.Count
        Markers = $markers.ToArray()
        PublicCandidates = $spawns.ToArray()
        DisabledMarkers = $disabledMarkers.ToArray()
        DisabledPublicCandidates = $disabledSpawns.ToArray()
        Issues = $issues.ToArray()
    }
}

$reports = foreach ($file in $Scene) { Get-CustodyInventory $file }
$reports