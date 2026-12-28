#Requires -Version 7.4
# Join serialized markers to explicit job definitions only. No host state is queried.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $Scene,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Project
)
$ErrorActionPreference = 'Stop'
$scan = & "$PSScriptRoot/../Configuration/Inspect-JobSpawnScene.ps1" -Scene $Scene
if ($scan.Issues.Count) { throw ($scan.Issues -join ', ') }

$definitions = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
if ($Project.Count) {
    $inventory = & "$PSScriptRoot/Get-PackInventory.ps1" -Project $Project
    foreach ($row in $inventory) {
        if ($row.ResourceType -cne 'Job') { continue }
        if (!$definitions.ContainsKey($row.ContentId)) {
            $definitions.Add($row.ContentId, [Collections.Generic.List[string]]::new())
        }
        $definitions[$row.ContentId].Add($row.Project)
    }
}

# Keep these exact IDs aligned with Rp.Jobs.GetCanonicalId in Api/Jobs.cs.
foreach ($marker in $scan.Markers) {
    $providers = $definitions[$marker.JobId]
    $builtIn = $marker.JobId -cin 'drn.citizen','drn.courier'
    $mapping = if ($builtIn) { 'BuiltIn' }
               elseif (!$providers) { 'Missing' }
               elseif ($providers.Count -gt 1) { 'Ambiguous' }
               else { 'Matched' }
    [pscustomobject]@{
        PointId = $marker.PointId
        JobId = $marker.JobId
        Enabled = $marker.Enabled
        Mapping = $mapping
        Project = if ($mapping -eq 'Matched') { $providers[0] }
        Path = $marker.Path
        DisabledAncestor = $marker.DisabledAncestor
    }
}
