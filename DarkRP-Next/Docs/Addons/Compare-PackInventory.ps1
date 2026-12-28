#Requires -Version 7.4
# Supply both dependency manifests to compare complete local sets with pack positions.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Before,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $After,
    [ValidateNotNullOrEmpty()][string] $BeforeManifest,
    [ValidateNotNullOrEmpty()][string] $AfterManifest
)
$ErrorActionPreference = 'Stop'
if ([bool]$BeforeManifest -ne [bool]$AfterManifest) { throw 'Supply both dependency manifests or neither.' }

function Get-PackIndex([string] $Side, [string[]] $Projects, [string] $Manifest, $Positions) {
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $rows = if ($Manifest) {
        & "$PSScriptRoot/Test-PackSet.ps1" -Manifest $Manifest -Project $Projects -IncludeHash
    } elseif ($Projects.Count) {
        & "$PSScriptRoot/Get-PackInventory.ps1" -Project $Projects -IncludeHash
    }
    foreach ($row in $rows) {
        if ($Manifest) { [void]$Positions.TryAdd($row.PackId, $Positions.Count + 1) }
        $key = "$($row.ResourceType):$($row.ContentId)"
        if (!$index.TryAdd($key, $row)) { throw "Duplicate identity in $Side set ($key)." }
    }
    return $index
}

# Finish reading and checking both sets before emitting any rows.
$prior = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
$next = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
$old = Get-PackIndex Before $Before $BeforeManifest $prior
$new = Get-PackIndex After $After $AfterManifest $next
$keys = [Collections.Generic.SortedSet[string]]::new($old.Keys, [StringComparer]::Ordinal)
$keys.UnionWith($new.Keys)
$resources = foreach ($key in $keys) {
    $left = $old[$key]
    $right = $new[$key]
    $item = $left ?? $right
    $moved = $changed = $null
    if (!$left) { $change = 'Added' }
    elseif (!$right) { $change = 'Removed' }
    else {
        $moved = !$left.Path.Equals($right.Path)
        $changed = !$left.SHA256.Equals($right.SHA256)
        $change = if ($moved -and $changed) { 'MovedAndChanged' }
                  elseif ($moved) { 'Moved' }
                  elseif ($changed) { 'Changed' }
                  else { 'Unchanged' }
    }
    $row = [ordered]@{
        ResourceType = $item.ResourceType
        ContentId = $item.ContentId
        Change = $change
        BeforePath = ${left}?.Path
        AfterPath = ${right}?.Path
        PathChanged = $moved
        ContentChanged = $changed
    }
    if ($BeforeManifest) {
        $row.BeforePackId = ${left}?.PackId
        $row.AfterPackId = ${right}?.PackId
    }
    [pscustomobject]$row
}
if (!$BeforeManifest) { $resources; return }

$ids = [Collections.Generic.SortedSet[string]]::new($prior.Keys, [StringComparer]::Ordinal)
$ids.UnionWith($next.Keys)
$packs = foreach ($id in $ids) {
    $change = if (!$prior.ContainsKey($id)) { 'Added' }
              elseif (!$next.ContainsKey($id)) { 'Removed' }
              elseif ($prior[$id] -ne $next[$id]) { 'Reordered' }
              else { 'Unchanged' }
    [pscustomobject]@{
        PackId = $id
        Change = $change
        BeforePosition = $prior[$id]
        AfterPosition = $next[$id]
    }
}
[pscustomobject]@{ Packs = @($packs); Resources = @($resources) }
