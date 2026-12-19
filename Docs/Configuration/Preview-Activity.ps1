#Requires -Version 7.0
# Preview a local activity policy only. No player data or host access.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Path)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')
$fields = Read-DrnPolicyObject $Path 'Activity policy'
$policy = [ordered]@{ Enabled = $false; MovementTolerance = 8; ReminderSeconds = 300; FollowUpSeconds = 0 }
foreach ($key in $fields.Keys) {
    $value = $fields[$key]
    if ($key.Equals('Enabled')) {
        if ($value.ValueKind -notin 'True','False') { throw 'Enabled must be a boolean.' }
        $policy.Enabled = $value.GetBoolean()
    } elseif ($key.Equals('MovementTolerance')) {
        $policy.MovementTolerance = Get-DrnPolicyInteger $value 0 64 $key
    } elseif ($key.Equals('ReminderSeconds')) {
        $policy.ReminderSeconds = Get-DrnPolicyInteger $value 60 3600 $key
    } elseif ($key.Equals('FollowUpSeconds')) {
        $policy.FollowUpSeconds = Get-DrnPolicyInteger $value 0 3600 $key
    } else { throw 'Unknown activity field. Check exact spelling and case.' }
}
if ($policy.FollowUpSeconds -gt 0 -and (!$policy.Enabled -or $policy.FollowUpSeconds -lt 60)) {
    throw 'FollowUpSeconds must be zero or 60 through 3600 with Enabled true.'
}
[pscustomobject]$policy
