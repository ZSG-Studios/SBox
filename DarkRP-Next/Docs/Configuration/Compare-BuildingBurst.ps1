#Requires -Version 7.0
# Compare complete local building-burst policies without reading account usage.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

$defaults = [ordered]@{ MaxRoots = 50; WindowSeconds = 5 }

function Read-BurstPolicy([string] $Path, [string] $Label) {
    $fields = Read-DrnPolicyObject $Path $Label
    $effective = @{}
    foreach ($key in $defaults.Keys) { $effective[$key] = $defaults[$key] }
    foreach ($key in $fields.Keys) {
        $maximum = if ($key.Equals('MaxRoots')) { 1000 }
            elseif ($key.Equals('WindowSeconds')) { 60 }
            else { throw "$Label contains an unknown building burst field." }
        $value = 0
        if ($fields[$key].ValueKind -ne 'Number' -or !$fields[$key].TryGetInt32([ref]$value) -or
            $value -lt 1 -or $value -gt $maximum) {
            throw "$Label requires a plain integer from 1 through $maximum for $key."
        }
        $effective[$key] = $value
    }
    return $effective
}

$old = Read-BurstPolicy $Before 'Before'
$next = Read-BurstPolicy $Candidate 'Candidate'
foreach ($key in $defaults.Keys) {
    [pscustomobject]@{
        Key = $key
        Default = $defaults[$key]
        Before = $old[$key]
        Candidate = $next[$key]
        Changed = $old[$key] -ne $next[$key]
    }
}