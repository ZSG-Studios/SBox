#Requires -Version 7.4
# Display metadata only. Product resolution belongs to the host.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $VendorId,
    [Parameter(Mandatory)][string] $DisplayName,
    [Parameter(Mandatory)][string[]] $ProductIds
)
$ErrorActionPreference = 'Stop'
$pattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'
if ($VendorId -cnotmatch $pattern) { throw 'Expected a lowercase pack.vendor ID.' }
if ($ProductIds.Count -notin 1..16) { throw 'Supply 1 to 16 product IDs.' }
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($id in $ProductIds) {
    if ($id -cnotmatch $pattern) { throw 'Expected a lowercase pack.product ID.' }
    if (!$seen.Add($id)) { throw "Duplicate product ID $id." }
}

# Match AddonMetadata.Plain without normalizing the supplied label.
if ([string]::IsNullOrWhiteSpace($DisplayName) -or $DisplayName.Length -gt 64 -or
    $DisplayName.Length -ne $DisplayName.Trim().Length -or $DisplayName -match '[<>]|  |[^\S ]') {
    throw 'Use a plain display name of 1 to 64 UTF-16 units with single interior spaces.'
}
[void][Text.UTF8Encoding]::new($false, $true).GetByteCount($DisplayName)
if (!$DisplayName.IsNormalized()) { throw 'Use NFC-normalized display text.' }
for ($i = 0; $i -lt $DisplayName.Length; $i++) {
    if ([char]::GetUnicodeCategory($DisplayName, $i) -in 'Control','Format','Surrogate') {
        throw 'Remove control and format characters from the display name.'
    }
    if ([char]::IsHighSurrogate($DisplayName[$i])) { $i++ }
}

$pack, $stall = $VendorId.Split('.')
$ident = "${pack}_vendor"
$asset = "$ident/stalls/vendor_$stall.drnvend"
$definition = [ordered]@{
    VendorId = $VendorId
    DisplayName = $DisplayName
    ProductIds = $ProductIds
}
& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Vendor" -Asset $asset -Definition $definition
