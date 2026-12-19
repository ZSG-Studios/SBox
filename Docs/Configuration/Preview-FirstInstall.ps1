#Requires -Version 7.0
# Rehearse local configuration only. Never locate a host or write a policy.
[CmdletBinding()]
param(
    [string] $Base,
    [string] $Map,
    [ValidateNotNullOrEmpty()][string] $BuiltinJobs,
    [ValidateNotNullOrEmpty()][string] $Rest,
    [ValidateNotNullOrEmpty()][string] $Needs,
    [ValidateNotNullOrEmpty()][string] $CourierChallenge
)

$ErrorActionPreference = 'Stop'
$empty = Join-Path $PSScriptRoot 'first-install.empty.json'
if (!(Test-Path -LiteralPath $empty -PathType Leaf)) {
    throw 'Restore first-install.empty.json beside Preview-FirstInstall.ps1.'
}
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')
if ((Read-DrnPolicyObject $empty 'First-install sample').Count) {
    throw 'Restore first-install.empty.json to {}. Supply settings changes with -Base or -Map.'
}

# An empty operator file inherits the complete shipped settings.example.json.
$layers = @{ Base = $empty; All = $true }
foreach ($key in 'Base','Map') {
    if ($PSBoundParameters.ContainsKey($key)) {
        if ([string]::IsNullOrWhiteSpace($PSBoundParameters[$key])) { throw "Supply a local file for -$key or omit it." }
        $layers[$key] = $PSBoundParameters[$key]
    }
}
try {
    $settings = & "$PSScriptRoot/Compare-Settings.ps1" @layers
} catch {
    throw "Check -Base, -Map and the shipped settings schema and defaults. $($_.Exception.Message)"
}
$setup = @{
    BuiltinJobs = if ($PSBoundParameters.ContainsKey('BuiltinJobs')) { $BuiltinJobs } else { $empty }
    Approvals = $empty
    AgendaApprovals = "$PSScriptRoot/job-agenda-approvals.empty.json"
    Salaries = "$PSScriptRoot/salaries.empty.json"
    Tax = "$PSScriptRoot/salary-tax.empty.json"
    Definitions = @()
    Briefs = @()
}
foreach ($key in 'AgendaApprovals','Salaries','Tax') {
    $name = [IO.Path]::GetFileName($setup[$key])
    if ((Read-DrnPolicyObject $setup[$key] $name).Count) { throw "Restore $name to {} for this rehearsal." }
}
if ($PSBoundParameters.ContainsKey('CourierChallenge')) { $setup.CourierChallenge = $CourierChallenge }
$jobs = @(& "$PSScriptRoot/Test-JobSetup.ps1" @setup)
$extras = $jobs.Where({ $_.Policy -eq 'Approved' }).Count
$paid = $jobs.Where({ $null -ne $_.Gross }).Count

# Both switches gate job selection. Built-in policy and player eligibility are separate.
$selectionModules = $settings.Where({ $_.Key -in 'Modules.Characters','Modules.Jobs' })
if ($selectionModules.Count -ne 2) {
    throw 'Restore the shipped settings schema and defaults with both Characters and Jobs switches.'
}
$selectionEnabled = $selectionModules.Effective -notcontains $false

# Missing companion inputs model a fresh install. Never infer a live policy.
$includeRest = $PSBoundParameters.ContainsKey('Rest') -or $PSBoundParameters.ContainsKey('Needs')
if ($includeRest) {
    $restSource = if ($Rest) { 'Rest policy' } else { 'Rest omitted' }
    $needsSource = if ($Needs) { 'Needs policy' } else { 'Needs omitted' }
    $restPath = if ($Rest) { $Rest } else { $empty }
    $needsPath = if ($Needs) { $Needs } else { $empty }
    $restPolicy = Read-DrnRestPolicy $restPath
    $needsPolicy = Read-DrnNeedsPolicy $needsPath 'Needs'
    $issues = @(
        if (!$restPolicy.Enabled) { 'Rest disabled' }
        if (!$needsPolicy.Enabled) { 'Needs disabled' }
        if (!$restPolicy.RestBenefitSeconds) { 'RestBenefitSeconds is zero' }
    )
    $reason = if ($issues.Count) { $issues -join ', ' } else { 'Both policies enabled and duration positive' }
}

# Publish only after all requested checks succeed.
$settings | Select-Object Key, Effective, Origin
foreach ($job in $jobs) {
    [pscustomobject]@{ Key = $job.JobId; Effective = $job.Policy; Origin = 'Built-in policy' }
    if ($job.JobId -ceq 'drn.courier' -and $PSBoundParameters.ContainsKey('CourierChallenge')) {
        [pscustomobject]@{ Key = 'CanFitDeliveries'; Effective = $job.CanFitDeliveries; Origin = $job.ChallengeTiming }
    }
    if ($job.JobId -ceq 'drn.courier' -and $PSBoundParameters.ContainsKey('BuiltinJobs')) {
        if ($null -ne $job.PSObject.Properties['AllowOperatorDemotion']) {
            [pscustomobject]@{ Key = 'AllowOperatorDemotion'; Effective = $job.AllowOperatorDemotion; Origin = 'Built-in policy' }
        }
        if ($null -ne $job.PSObject.Properties['DemotionRejoinSeconds']) {
            $canDemote = $selectionEnabled -and $null -ne $job.PSObject.Properties['AllowOperatorDemotion'] -and $job.AllowOperatorDemotion
            [pscustomobject]@{
                Key = 'DemotionRejoinSeconds'
                Effective = if ($canDemote) { $job.DemotionRejoinSeconds } else { 0 }
                Origin = if ($canDemote) { 'New same-role delays only' } else { "Demotion inactive ($($job.DemotionRejoinSeconds)s configured)" }
            }
        }
        $limited = $null -ne $job.MaxOccupants
        $timed = $null -ne $job.PSObject.Properties['DeliverySeconds']
        [pscustomobject]@{
            Key = 'CourierLimit'
            Effective = if ($limited) { $job.MaxOccupants } else { 'unlimited' }
            Origin = if ($limited) { 'Built-in policy' } else { 'Default' }
        }
        [pscustomobject]@{
            Key = 'DeliverySeconds'
            Effective = if ($timed) { $job.DeliverySeconds } else { 3 }
            Origin = if ($timed) { 'Built-in policy' } else { 'Default' }
        }
    }
}
if ($includeRest) {
    [pscustomobject]@{ Key = 'Rest.Enabled'; Effective = $restPolicy.Enabled; Origin = $restSource }
    [pscustomobject]@{ Key = 'Needs.Enabled'; Effective = $needsPolicy.Enabled; Origin = $needsSource }
    [pscustomobject]@{ Key = 'Needs.AllowV4FoodDebits'; Effective = [bool]$needsPolicy['AllowV4FoodDebits']; Origin = $needsSource }
    [pscustomobject]@{ Key = 'RestBenefitSeconds'; Effective = $restPolicy.RestBenefitSeconds; Origin = $restSource }
    [pscustomobject]@{ Key = 'RestBenefitCooldownSeconds'; Effective = $restPolicy.RestBenefitCooldownSeconds; Origin = $restSource }
    [pscustomobject]@{ Key = 'RestBenefitConfigured'; Effective = ($issues.Count -eq 0); Origin = $reason }
}
[pscustomobject]@{ Key = 'ApprovedAddonJobs'; Effective = $extras; Origin = 'Empty approvals' }
[pscustomobject]@{ Key = 'SalaryAmounts'; Effective = $paid; Origin = 'Empty salaries' }
[pscustomobject]@{
    Key = 'JobSelectionModulesEnabled'
    Effective = $selectionEnabled
    Origin = 'Modules.Characters and Modules.Jobs'
}
