#Requires -Version 7.0
# Review one complete set of local files. No discovery, admission or host commands.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $BuiltinJobs,
    [Parameter(Mandatory)][string] $Approvals,
    [Parameter(Mandatory)][string] $AgendaApprovals,
    [Parameter(Mandatory)][string] $Salaries,
    [Parameter(Mandatory)][string] $Tax,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Definitions,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Briefs,
    [ValidateNotNullOrEmpty()][string] $CourierChallenge
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

$builtins = Read-DrnPolicyObject $BuiltinJobs 'BuiltinJobs'
$courier = $true
$allowOperatorDemotion = $null
$demotionRejoinSeconds = $null
$deliverySeconds = $null
$watchSeconds = $null
$deliveryGoal = $null
$limits = @{}
$tints = @{}
foreach ($key in $builtins.Keys) {
    if ($key.Equals('AllowOperatorDemotion')) {
        if ($builtins[$key].ValueKind.ToString() -notin 'True','False') { throw 'AllowOperatorDemotion must be a boolean.' }
        $allowOperatorDemotion = $builtins[$key].GetBoolean()
        continue
    }
    if ($key.Equals('DemotionRejoinSeconds')) {
        $demotionRejoinSeconds = Get-DrnPolicyInteger $builtins[$key] 0 3600 $key
        continue
    }
    if ($key.Equals('CitizenTint') -or $key.Equals('CourierTint')) {
        $tint = Get-DrnPolicyInteger $builtins[$key] 1 14 $key
        if ($tint -in 4,11) { throw "Unsupported clothing tint for $key." }
        $jobId = if ($key.Equals('CitizenTint')) { 'drn.citizen' } else { 'drn.courier' }
        $tints[$jobId] = $tint
        continue
    }
    if ($key.Equals('CourierLimit')) {
        $limits['drn.courier'] = Get-DrnPolicyInteger $builtins[$key] 1 64 'CourierLimit'
        continue
    }
    if ($key.Equals('DeliverySeconds')) {
        $deliverySeconds = Get-DrnPolicyInteger $builtins[$key] 3 120 'DeliverySeconds'
        continue
    }
    if ($key.Equals('CourierWatchSeconds')) {
        $watchSeconds = Get-DrnPolicyInteger $builtins[$key] 0 3600 'CourierWatchSeconds'
        continue
    }
    if ($key.Equals('DeliveryGoal')) {
        $deliveryGoal = Get-DrnPolicyInteger $builtins[$key] 1 1000 'DeliveryGoal'
        continue
    }
    if (!$key.Equals('drn.courier') -or $builtins[$key].ValueKind.ToString() -notin 'True','False') {
        throw 'BuiltinJobs accepts optional drn.courier and AllowOperatorDemotion (booleans), DemotionRejoinSeconds, CourierLimit, CourierWatchSeconds, DeliverySeconds, DeliveryGoal, CitizenTint and CourierTint (integers).'
    }
    $courier = $builtins[$key].GetBoolean()
}

# This tests the travel-time lower bound, independent of role access or route availability.
if ($PSBoundParameters.ContainsKey('CourierChallenge')) {
    $challenge = Read-DrnPolicyObject $CourierChallenge 'CourierChallenge'
    $enabled = $false
    $target = 3
    $duration = 300
    foreach ($key in $challenge.Keys) {
        $value = $challenge[$key]
        if ($key.Equals('Enabled') -or $key.Equals('ShowChallengeProgress')) {
            if ($value.ValueKind.ToString() -notin 'True','False') { throw "CourierChallenge $key must be a boolean." }
            if ($key.Equals('Enabled')) { $enabled = $value.GetBoolean() }
        } elseif ($key.Equals('TargetDeliveries')) {
            $target = Get-DrnPolicyInteger $value 1 20 'TargetDeliveries'
        } elseif ($key.Equals('DurationSeconds')) {
            $duration = Get-DrnPolicyInteger $value 30 3600 'DurationSeconds'
        } elseif ($key.Equals('MinimumSecondsBetweenStarts')) {
            $null = Get-DrnPolicyInteger $value 0 3600 'MinimumSecondsBetweenStarts'
        } else { throw 'Unknown CourierChallenge field. Check spelling and case.' }
    }
    $travel = $target * ($deliverySeconds ?? 3)
    $timing = if (!$enabled) { 'Disabled' }
        elseif ($travel -ge $duration) { "Too short. Minimum travel is $travel seconds. Increase DurationSeconds above $travel or lower the target." }
        else { "Minimum travel fits ($travel of $duration seconds)." }
}

# JobCatalogStartup.ActiveJobIds includes both built-ins regardless of Courier selection policy.
$status = [ordered]@{
    'drn.citizen' = 'Mandatory'
    'drn.courier' = if ($courier) { 'Enabled' } else { 'Disabled' }
}
$catalog = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$catalog.UnionWith([string[]]$status.Keys)
# Compare each file with itself to validate one candidate without assuming any live baseline.
$jobs = & "$PSScriptRoot/Compare-JobApprovals.ps1" -Before $Approvals -Candidate $Approvals -Definitions $Definitions
foreach ($job in $jobs) {
    if ($job.MissingDefinition) { throw "Missing job definition for $($job.JobId)." }
    $status[$job.JobId] = $job.Candidate
    $limits[$job.JobId] = $job.MaxOccupants
    if ($job.Candidate -eq 'Approved') { [void]$catalog.Add($job.JobId) }
}

$agendas = & "$PSScriptRoot/Compare-JobAgendaApprovals.ps1" -Before $AgendaApprovals -Candidate $AgendaApprovals -Briefs $Briefs
$reviews = @{}
foreach ($agenda in $agendas) {
    if ($agenda.BlocksReload) { throw "Agenda $($agenda.JobId) failed review ($($agenda.Result))." }
    if (!$catalog.Contains($agenda.JobId)) { throw "Brief references inactive job $($agenda.JobId)." }
    $reviews[$agenda.JobId] = $agenda.Result
}

# Buffer every result until all salary and tax checks have succeeded.
$snapshot = Read-DrnSalarySnapshot -Salaries $Salaries -Tax $Tax -ActiveJobIds ([string[]]$catalog)
$rows = foreach ($id in $status.Keys) {
    $quote = Get-DrnSalaryQuote $snapshot $id
    $row = [ordered]@{
        JobId = $id
        Policy = $status[$id]
        InCatalog = $quote.JobActive
        MaxOccupants = $limits[$id]
        Agenda = if ($reviews.ContainsKey($id)) { $reviews[$id] } else { 'NoBrief' }
        Gross = $quote.Gross
        Tax = $quote.Tax
        Net = $quote.Net
        IntervalSeconds = $quote.IntervalSeconds
    }
    if ($tints.ContainsKey($id)) { $row.SuggestedTint = $tints[$id] }
    if ($id -cne 'drn.citizen' -and $null -ne $allowOperatorDemotion) {
        $row.AllowOperatorDemotion = $allowOperatorDemotion
    }
    if ($id -cne 'drn.citizen' -and $null -ne $demotionRejoinSeconds) {
        $row.DemotionRejoinSeconds = $demotionRejoinSeconds
    }
    if ($id -ceq 'drn.courier' -and $null -ne $deliverySeconds) {
        $row.DeliverySeconds = $deliverySeconds
    }
    if ($id -ceq 'drn.courier' -and $null -ne $watchSeconds) {
        $row.CourierWatchSeconds = $watchSeconds
    }
    if ($id -ceq 'drn.courier' -and $null -ne $deliveryGoal) {
        $row.DeliveryGoal = $deliveryGoal
    }
    if ($id -ceq 'drn.courier' -and $PSBoundParameters.ContainsKey('CourierChallenge')) {
        $row.CanFitDeliveries = $enabled -and $travel -lt $duration
        $row.ChallengeTiming = $timing
    }
    [pscustomobject]$row
}
$rows
