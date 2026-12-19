#Requires -Version 7.0
# Compare complete local copies of the needs policy.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')
$defaults = Get-DrnNeedsDefaults
$old = Read-DrnNeedsPolicy $Before 'Before'
$next = Read-DrnNeedsPolicy $Candidate 'Candidate'
# Include optional fields only when at least one copy specifies them.
foreach ($optIn in 'AllowV4FoodDebits','AllowLowFullnessReminder','ShowFoodSuggestion','AvoidFoodWaste','ShowLowFullnessDistance','ShowFoodCapacity') {
    if (!$old.Contains($optIn) -and !$next.Contains($optIn)) { continue }
    $defaults[$optIn] = $false
    $old[$optIn] = [bool]$old[$optIn]
    $next[$optIn] = [bool]$next[$optIn]
}
foreach ($key in 'ShowFoodPicker','ShowFoodInfo') {
    if (!$old.Contains($key) -and !$next.Contains($key)) { continue }
    $defaults[$key] = $true
    if (!$old.Contains($key)) { $old[$key] = $true }
    if (!$next.Contains($key)) { $next[$key] = $true }
}
if ($old.Contains('LowFullnessHint') -or $next.Contains('LowFullnessHint')) {
    $defaults['LowFullnessHint'] = $null
}
foreach ($key in $defaults.Keys) {
    [pscustomobject]@{
        Key = $key
        Default = $defaults[$key]
        Before = $old[$key]
        Candidate = $next[$key]
        Changed = $old[$key] -ne $next[$key]
    }
}
