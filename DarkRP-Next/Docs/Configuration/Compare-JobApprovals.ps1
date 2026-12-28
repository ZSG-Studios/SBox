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

function Confirm-JobId([string] $Id) {
    if ($Id -cnotmatch $idPattern -or $Id -in 'drn.citizen','drn.courier') {
        throw 'Invalid or reserved addon job ID.'
    }
}

function Read-JobRules([string] $Path, [string] $Label) {
    $fields = Read-DrnPolicyObject $Path $Label
    $rules = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($id in $fields.Keys) {
        Confirm-JobId $id
        $rule = $fields[$id]
        if ($rule.ValueKind -ne 'Object') { throw "$Label requires a rule object for $id." }
        $entries = @($rule.EnumerateObject())
        if ($entries.Count -ne 1) { throw "$Label requires exactly one field for $id." }
        $entry = $entries[0]
        $cap = 0
        if ($entry.Name.Equals('Enabled') -and $entry.Value.ValueKind -eq 'False') {
            $rules.Add($id, $null)
        } elseif ($entry.Name.Equals('MaxOccupants') -and $entry.Value.ValueKind -eq 'Number' -and
                  $entry.Value.TryGetInt32([ref]$cap) -and $cap -gt 0) {
            $rules.Add($id, $cap)
        } else { throw "$Label requires positive integer MaxOccupants or Enabled set to false for $id." }
    }
    return $rules
}

function Get-JobState($Rules, [string] $Id) {
    if (!$Rules.ContainsKey($Id)) { return 'Unlisted' }
    if ($null -eq $Rules[$Id]) { return 'Disabled' }
    return 'Approved'
}

$old = Read-JobRules $Before 'Before'
# The setup preflight supplies the same path for both sides.
$next = if ($Before.Equals($Candidate)) { $old } else { Read-JobRules $Candidate 'Candidate' }
$jobs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($path in $Definitions) {
    if ([IO.Path]::GetExtension($path) -cne '.drnjob') { throw 'Expected a .drnjob file.' }
    $fields = Read-DrnPolicyObject $path 'Definition'
    $version = 0
    if ($fields.Count -ne 3 -or $fields['SchemaVersion'].ValueKind -ne 'Number' -or
        !$fields['SchemaVersion'].TryGetInt32([ref]$version) -or $version -ne 1 -or
        $fields['JobId'].ValueKind -ne 'String' -or $fields['DisplayName'].ValueKind -ne 'String') {
        throw 'Expected only SchemaVersion 1, JobId and DisplayName.'
    }
    $id = $fields['JobId'].GetString()
    Confirm-JobId $id
    $name = $fields['DisplayName'].GetString()
    if (!$name.Length -or $name.Length -gt 48 -or !$name.Equals($name.Trim()) -or $name -match '[\p{Cc}<>]') {
        throw "Invalid display name for $id."
    }
    if (!$jobs.Add($id)) { throw "Duplicate definition for $id." }
}

$ids = [Collections.Generic.SortedSet[string]]::new($jobs, [StringComparer]::Ordinal)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
foreach ($id in $ids) {
    $previous = Get-JobState $old $id
    $proposed = Get-JobState $next $id
    [pscustomobject]@{
        JobId = $id
        Defined = $jobs.Contains($id)
        Before = $previous
        Candidate = $proposed
        BeforeMaxOccupants = $old[$id]
        MaxOccupants = $next[$id]
        Changed = $previous -ne $proposed -or $old[$id] -ne $next[$id]
        MissingDefinition = $next.ContainsKey($id) -and !$jobs.Contains($id)
    }
}