#Requires -Version 7.0
# Compare explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $MapId,
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Definitions
)

$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Get-CanonicalMap([string] $Id) {
    [uint64]$number = 0
    if ($Id -cmatch '\A[1-9][0-9]{0,19}\z' -and [uint64]::TryParse($Id, [ref]$number)) { return $Id }
    if ($Id -cnotmatch '\A[A-Za-z0-9_-]{2,63}\.[A-Za-z0-9_-]{2,63}\z' -or
        $Id -match '\A(con|prn|aux|nul|com[0-9]|lpt[0-9])\.') { throw 'Invalid property map ID.' }
    return $Id.ToLowerInvariant()
}

$map = Get-CanonicalMap $MapId
$old = Read-DrnPriceRules $Before 'Before' 'group'
$next = Read-DrnPriceRules $Candidate 'Candidate' 'group'
$groups = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$doors = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($path in $Definitions) {
    if ([IO.Path]::GetExtension($path) -cne '.drnprop') { throw 'Expected a .drnprop file.' }
    $fields = Read-DrnPolicyObject $path 'Definition'
    if ($fields.Count -ne 4 -or $fields['GroupId'].ValueKind -ne 'String' -or
        $fields['MapId'].ValueKind -ne 'String' -or $fields['Title'].ValueKind -ne 'String' -or
        $fields['DoorKeys'].ValueKind -ne 'Array' -or !$fields['DoorKeys'].GetArrayLength()) {
        throw 'Expected GroupId, MapId, Title and a nonempty DoorKeys array.'
    }
    $id = $fields['GroupId'].GetString()
    Confirm-DrnPriceId $id group
    $bound = Get-CanonicalMap $fields['MapId'].GetString()
    if ($groups.ContainsKey($id)) { throw "Duplicate group $id." }
    $groups.Add($id, $bound)
    $title = $fields['Title'].GetString()
    if (!$title.Length -or $title.Length -gt 80 -or !$title.Equals($title.Trim()) -or
        $title -match '[<>\p{Cc}\u2028\u2029]') { throw "Invalid title for $id." }
    foreach ($door in $fields['DoorKeys'].EnumerateArray()) {
        if ($door.ValueKind -ne 'String' -or $door.GetString() -cnotmatch '\A[a-z][a-z0-9_-]{0,63}\z' -or
            !$doors.Add("$bound/$($door.GetString())")) { throw "Invalid or repeated door key for $id." }
    }
}

$ids = [Collections.Generic.SortedSet[string]]::new($groups.Keys, [StringComparer]::Ordinal)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
foreach ($id in $ids) {
    $previous = Get-DrnPriceState $old $id
    $proposed = Get-DrnPriceState $next $id
    $binding = if (!$groups.ContainsKey($id)) { 'MissingDefinition' }
        elseif (!$groups[$id].Equals($map)) { 'MapMismatch' }
        else { 'Matched' }
    [pscustomobject]@{
        MapId = $map
        GroupId = $id
        GroupMap = $groups[$id]
        Binding = $binding
        Before = $previous
        Candidate = $proposed
        BeforePrice = $old[$id]
        Price = $next[$id]
        Changed = $previous -ne $proposed -or $old[$id] -ne $next[$id]
        BlocksReload = $next.ContainsKey($id) -and $binding -ne 'Matched'
    }
}