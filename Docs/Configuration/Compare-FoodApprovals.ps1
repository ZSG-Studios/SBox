#Requires -Version 7.0
# Compare explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Definitions
)

$ErrorActionPreference = 'Stop'
$idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

$old = Read-DrnFoodApprovals $Before 'Before'
$next = Read-DrnFoodApprovals $Candidate 'Candidate'
$products = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($path in $Definitions) {
    if ([IO.Path]::GetExtension($path) -cne '.drngood') { throw 'Expected a .drngood file.' }
    $fields = Read-DrnPolicyObject $path 'Definition'
    if (!$fields.ContainsKey('ProductId') -or $fields['ProductId'].ValueKind -ne 'String') {
        throw 'Expected a string ProductId.'
    }
    $id = $fields['ProductId'].GetString()
    if ($id -cnotmatch $idPattern) { throw 'Invalid definition ID.' }
    if (!$products.Add($id)) { throw "Duplicate definition for $id." }
}

$ids = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
$ids.UnionWith($products)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
foreach ($id in $ids) {
    $was = $old.ContainsKey($id)
    $now = $next.ContainsKey($id)
    $change = if (!$was -and !$now) { 'Unapproved' }
              elseif (!$now) { 'Removed' }
              elseif (!$was) { 'Added' }
              elseif ($old[$id] -ne $next[$id]) { 'Changed' }
              else { 'Unchanged' }
    [pscustomobject]@{
        ProductId = $id
        Before = if ($was) { $old[$id] }
        Candidate = if ($now) { $next[$id] }
        Change = $change
        Definition = if ($products.Contains($id)) { 'Present' } else { 'Missing' }
    }
}
