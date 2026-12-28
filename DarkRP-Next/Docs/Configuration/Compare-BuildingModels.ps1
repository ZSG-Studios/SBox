#Requires -Version 7.0
# Evaluate only the additional model policy. No model loading or placement.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][string[]] $ModelPaths
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Test-CanonicalModelPath([string] $Value) {
    return $Value.Length -le 256 -and $Value -cmatch '\A[a-z0-9_-]+(?:[./][a-z0-9_-]+)*\.vmdl\z'
}

function Read-ModelPolicy([string] $Path, [string] $Label) {
    $fields = Read-DrnPolicyObject $Path $Label
    $lists = @{}
    foreach ($key in $fields.Keys) {
        if (!$key.Equals('Allowed') -and !$key.Equals('Blocked')) { throw "$Label contains an unknown model field." }
        $value = $fields[$key]
        if ($value.ValueKind -ne 'Array' -or $value.GetArrayLength() -gt 512) {
            throw "$Label requires an array of up to 512 paths for $key."
        }
        $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($item in $value.EnumerateArray()) {
            if ($item.ValueKind -ne 'String' -or !(Test-CanonicalModelPath $item.GetString())) {
                throw "$Label contains an invalid model path in $key."
            }
            if (!$paths.Add($item.GetString())) { throw "$Label repeats a path in $key." }
        }
        $lists[$key] = $paths
    }
    return $lists
}

function Get-ModelDecision($Policy, [string] $Value) {
    if ($Policy.ContainsKey('Blocked') -and $Policy.Blocked.Contains($Value)) { return 'Blocked' }
    if (!$Policy.ContainsKey('Allowed')) { return 'Unrestricted' }
    if (!$Policy.Allowed.Count) { return 'EmptyAllowed' }
    if ($Policy.Allowed.Contains($Value)) { return 'Listed' }
    return 'NotListed'
}

$old = Read-ModelPolicy $Before 'Before'
$next = Read-ModelPolicy $Candidate 'Candidate'
foreach ($model in $ModelPaths) {
    if (!(Test-CanonicalModelPath $model)) { throw 'ModelPaths requires canonical .vmdl paths.' }
}
foreach ($model in $ModelPaths) {
    $previous = Get-ModelDecision $old $model
    $proposed = Get-ModelDecision $next $model
    [pscustomobject]@{
        ModelPath = $model
        Before = $previous
        Candidate = $proposed
        BeforeAllowed = $previous -in 'Unrestricted','Listed'
        CandidateAllowed = $proposed -in 'Unrestricted','Listed'
        Changed = $previous -ne $proposed
    }
}