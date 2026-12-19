#Requires -Version 7.0
# Explicit local policies and optional serialized inventory only.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Needs,
    [Parameter(Mandatory)][string] $FoodApprovals,
    [ValidateNotNullOrEmpty()][string[]] $Project
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

$policy = Read-DrnNeedsPolicy $Needs 'Needs'
$points = Read-DrnFoodApprovals $FoodApprovals 'FoodApprovals'
$report = [ordered]@{
    Enabled = $policy.Enabled
    SecondsPerPoint = $policy.SecondsPerPoint
    ApprovalsEmpty = $points.Count -eq 0
    ConfiguredProducts = $points.Count
}

if ($policy.Contains('ShowFoodPicker')) {
    $report.ShowFoodPicker = $policy.ShowFoodPicker
    $report.FoodPickerEnabled = $policy.Enabled -and $policy.ShowFoodPicker
}

if ($policy.Contains('ShowFoodSuggestion')) {
    $report.ShowFoodSuggestion = $policy.ShowFoodSuggestion
    $report.FoodSuggestionEnabled = $policy.Enabled -and $policy.ShowFoodSuggestion
}

if ($policy.Contains('AvoidFoodWaste')) {
    $report.AvoidFoodWaste = $policy.AvoidFoodWaste
    $report.AvoidFoodWasteEnabled = $policy.Enabled -and $policy.AvoidFoodWaste
}

if ($policy.Contains('ShowFoodInfo')) {
    $report.ShowFoodInfo = $policy.ShowFoodInfo
    $report.FoodInfoEnabled = $policy.Enabled -and $policy.ShowFoodInfo
}

if ($policy.Contains('AllowLowFullnessReminder')) {
    $report.AllowLowFullnessReminder = $policy.AllowLowFullnessReminder
}

if ($policy.Contains('ShowFoodCapacity')) {
    $report.ShowFoodCapacity = $policy.ShowFoodCapacity
    $report.FoodCapacityEnabled = $policy.Enabled -and $policy.ShowFoodCapacity
}

if ($policy.Contains('ShowLowFullnessDistance')) {
    $report.ShowLowFullnessDistance = $policy.ShowLowFullnessDistance
    $report.LowFullnessTarget = if ($policy.Enabled -and $policy.ShowLowFullnessDistance) { $policy.LowFullnessHint } else { $null }
}

if ($policy.Contains('LowFullnessHint')) {
    $report.LowFullnessHint = $policy.LowFullnessHint
}

if ($policy.Contains('AllowV4FoodDebits')) {
    $report.AllowV4FoodDebits = $policy.AllowV4FoodDebits
    $report.DebitsEnabled = $policy.Enabled -and $policy.AllowV4FoodDebits
}

if ($PSBoundParameters.ContainsKey('Project')) {
    # Count serialized definitions once per distinct input, even with the policy disabled.
    $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($path in $Project) {
        if (!$paths.Add([IO.Path]::GetFullPath($path, $PWD.ProviderPath))) {
            throw 'Supply each addon project only once.'
        }
    }
    $inventory = & "$PSScriptRoot/../Addons/Get-PackInventory.ps1" -Project $Project
    $counts = [Collections.Generic.SortedDictionary[string,int]]::new([StringComparer]::Ordinal)
    foreach ($id in $points.Keys) { $counts.Add($id, 0) }
    foreach ($entry in $inventory) {
        if ($entry.ResourceType -ceq 'Product' -and $counts.ContainsKey($entry.ContentId)) {
            $counts[$entry.ContentId]++
        }
    }
    $report.ProductInventory = @(foreach ($item in $counts.GetEnumerator()) {
        [pscustomobject]@{
            ProductId = $item.Key
            Definitions = $item.Value
            Presence = if (!$item.Value) { 'Unmatched' } elseif ($item.Value -eq 1) { 'Available' } else { 'Ambiguous' }
        }
    })
}
[pscustomobject]$report
