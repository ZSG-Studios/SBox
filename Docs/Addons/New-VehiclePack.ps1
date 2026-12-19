#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $VehicleId,
    [Parameter(Mandatory)][string] $DisplayName,
    [Parameter(Mandatory)][Alias("ModelPath")][string] $Model
)
$ErrorActionPreference = 'Stop'
if ($VehicleId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.vehicle ID.'
}

# Match AddonMetadata.Plain, including format characters outside the BMP.
if ([string]::IsNullOrWhiteSpace($DisplayName) -or $DisplayName.Length -gt 48 -or
    $DisplayName.Length -ne $DisplayName.Trim().Length -or $DisplayName.Contains('  ') -or
    $DisplayName -match '[<>]|[^\S ]') {
    throw 'Expected one plain line of 1 to 48 UTF-16 units with single spaces.'
}
[void][Text.UTF8Encoding]::new($false, $true).GetByteCount($DisplayName)
if (!$DisplayName.IsNormalized()) { throw 'Use NFC-normalized display name.' }
for ($i = 0; $i -lt $DisplayName.Length; $i++) {
    if ([char]::GetUnicodeCategory($DisplayName, $i) -in 'Control','Format','Surrogate') {
        throw 'Remove control and format characters from the display name.'
    }
    if ([char]::IsHighSurrogate($DisplayName[$i])) { $i++ }
}

# Validate the reference only. No model is read, copied or mounted.
if ($Model -notmatch '\.vmdl\z' -or $Model -match '[\\:*?"<>|\p{C}\u2028\u2029]') {
    throw 'Expected a relative .vmdl asset path with forward slashes.'
}
foreach ($part in $Model.Split('/')) {
    if (!$part.Length -or $part.Length -ne $part.Trim().Length -or $part.EndsWith('.') -or
        $part -ieq '.vmdl') { throw 'Expected named asset path segments without traversal.' }
}

$pack, $vehicle = $VehicleId.Split('.')
$ident = "${pack}_fleet"
# Escape Windows device names only in the generated asset path.
$device = '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'
$namespace = if ($pack -match $device) { "_$pack" } else { $pack }
if ($vehicle -match $device) { $vehicle = "_$vehicle" }
$asset = "$namespace/fleet/$vehicle.drnveh"
$definition = [ordered]@{
    VehicleId = $VehicleId; DisplayName = $DisplayName; Model = $Model
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Fleet" -Asset $asset -Definition $definition
