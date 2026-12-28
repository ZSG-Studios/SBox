#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $GroupId,
    [Parameter(Mandatory)][string] $MapId,
    [Parameter(Mandatory)][Alias("Label")][string] $Title,
    [Parameter(Mandatory)][string[]] $DoorKeys
)
$ErrorActionPreference = 'Stop'
if ($GroupId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.group ID.'
}

# Match PropertyGroupCatalog. Package IDs normalize, door keys remain exact.
if ($MapId -cmatch '\A[1-9][0-9]{0,19}\z') {
    $number = [uint64]0
    if (![uint64]::TryParse($MapId, [ref]$number)) { throw 'Numeric map ID exceeds UInt64.' }
} elseif ($MapId -cmatch '\A[A-Za-z0-9_-]{2,63}\.[A-Za-z0-9_-]{2,63}\z' -and
    $MapId -notmatch '\A(con|prn|aux|nul|com[0-9]|lpt[0-9])\.') {
    $MapId = $MapId.ToLowerInvariant()
} else {
    throw 'Expected a map package ID or positive decimal map ID without leading zeros.'
}
if ([string]::IsNullOrWhiteSpace($Title) -or $Title.Length -gt 80 -or
    $Title.Length -ne $Title.Trim().Length -or $Title -match '[\p{Cc}<>\u2028\u2029]') {
    throw 'Expected a plain title up to 80 UTF-16 units without surrounding whitespace.'
}
[void][Text.UTF8Encoding]::new($false, $true).GetByteCount($Title)
$keys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($key in $DoorKeys) {
    if ($key -cnotmatch '\A[a-z][a-z0-9_-]{0,63}\z') { throw 'Invalid door key.' }
    if (!$keys.Add($key)) { throw "Duplicate door key $key." }
}
if (!$keys.Count) { throw 'Supply at least one door key.' }

$pack, $item = $GroupId.Split('.')
$ident = "${pack}_groups"
# Escape Windows device names in paths only. Keep the canonical group ID intact.
$device = '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'
$namespace = if ($pack -match $device) { "_$pack" } else { $pack }
if ($item -match $device) { $item = "_$item" }
$asset = "$namespace/groups/$item.drnprop"
$definition = [ordered]@{
    GroupId = $GroupId; MapId = $MapId; Title = $Title; DoorKeys = $DoorKeys
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Properties" -Asset $asset -Definition $definition
