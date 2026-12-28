#Requires -Version 7.6
# Return public inventory rows only after the entire explicit batch agrees.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $Manifest,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Project,
    [switch] $IncludeHash
)
$ErrorActionPreference = 'Stop'
$order = @(& "$PSScriptRoot/Get-PackOrder.ps1" -Manifest $Manifest)
$packs = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach ($id in $order) { $packs.Add($id, [Collections.Generic.List[object]]::new()) }

if ($Project.Count) {
    $rows = & "$PSScriptRoot/Get-PackInventory.ps1" -Project $Project -ForRehearsal -IncludeHash:$IncludeHash
    foreach ($row in $rows) {
        if (!$packs.ContainsKey($row.PackId)) { throw "No dependency record for $($row.PackId)." }
        $packs[$row.PackId].Add($row)
    }
}
foreach ($id in $order) {
    if (!$packs[$id].Count) { throw "Missing project for $id." }
}
foreach ($id in $order) { $packs[$id] }
