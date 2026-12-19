#Requires -Version 7.0
# Compare explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Definitions
)

$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

$old = Read-DrnPriceRules $Before 'Before' 'vehicle'
$next = Read-DrnPriceRules $Candidate 'Candidate' 'vehicle'
$vehicles = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($path in $Definitions) {
    if ([IO.Path]::GetExtension($path) -cne '.drnveh') { throw 'Expected a .drnveh file.' }
    $fields = Read-DrnPolicyObject $path 'Definition'
    if ($fields.Count -ne 3 -or $fields['VehicleId'].ValueKind -ne 'String' -or
        $fields['DisplayName'].ValueKind -ne 'String' -or $fields['Model'].ValueKind -ne 'String') {
        throw 'Expected only VehicleId, DisplayName and Model strings.'
    }
    $id = $fields['VehicleId'].GetString()
    Confirm-DrnPriceId $id vehicle
    $name = $fields['DisplayName'].GetString()
    if (!$name.Length -or $name.Length -gt 48 -or $name -match '^ | $|  |[<>]' -or !$name.IsNormalized()) {
        throw "Invalid display name for $id."
    }
    for ($i = 0; $i -lt $name.Length; $i++) {
        $c = $name[$i]
        if (([char]::IsWhiteSpace($c) -and $c -ne ' ') -or
            [char]::GetUnicodeCategory($name, $i).ToString() -in 'Control','Format','Surrogate') {
            throw "Invalid display name for $id."
        }
        if ([char]::IsHighSurrogate($c)) { $i++ }
    }
    if (!$fields['Model'].GetString().EndsWith('.vmdl', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Expected a .vmdl model reference for $id."
    }
    if (!$vehicles.Add($id)) { throw "Duplicate definition for $id." }
}

$ids = [Collections.Generic.SortedSet[string]]::new($vehicles, [StringComparer]::Ordinal)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
foreach ($id in $ids) {
    $previous = Get-DrnPriceState $old $id
    $proposed = Get-DrnPriceState $next $id
    [pscustomobject]@{
        VehicleId = $id
        Defined = $vehicles.Contains($id)
        Before = $previous
        Candidate = $proposed
        BeforePrice = $old[$id]
        Price = $next[$id]
        Changed = $previous -ne $proposed -or $old[$id] -ne $next[$id]
        MissingDefinition = $next.ContainsKey($id) -and !$vehicles.Contains($id)
    }
}