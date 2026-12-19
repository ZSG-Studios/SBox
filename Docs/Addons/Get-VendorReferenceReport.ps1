#Requires -Version 7.4
# Match public stall references to explicit product definitions, independent of host policy.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateNotNullOrEmpty()][string[]] $Project)
$ErrorActionPreference = 'Stop'

$rows = & "$PSScriptRoot/Get-PackInventory.ps1" -Project $Project -IncludeVendorProducts
$products = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$vendors = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($row in $rows) {
    if ($row.ResourceType -ceq 'Vendor' -and !$vendors.Add($row.ContentId)) {
        throw "Duplicate vendor ID $($row.ContentId)."
    }
    if ($row.ResourceType -cne 'Product') { continue }
    if (!$products.ContainsKey($row.ContentId)) {
        $products.Add($row.ContentId, [Collections.Generic.List[string]]::new())
    }
    $products[$row.ContentId].Add($row.Project)
}

foreach ($vendor in $rows) {
    if ($vendor.ResourceType -cne 'Vendor') { continue }
    $position = 0
    foreach ($id in $vendor.ProductIds) {
        $providers = $products[$id]
        $position++
        [pscustomobject]@{
            VendorId = $vendor.ContentId
            Position = $position
            ProductId = $id
            Mapping = if (!$providers) { 'Missing' } elseif ($providers.Count -gt 1) { 'Ambiguous' } else { 'Matched' }
            VendorProject = $vendor.Project
            DefinitionProjects = ${providers}?.ToArray() ?? [string[]]@()
        }
    }
}
