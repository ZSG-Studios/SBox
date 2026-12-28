#Requires -Version 7.0
# Preview one complete local roleplay-chat.json without changing host settings.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Path)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')
$fields = Read-DrnPolicyObject $Path 'Chat policy'
$rules = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'roleplay-chat.schema.json') -Raw | ConvertFrom-Json).properties
$values = [ordered]@{}
foreach ($rule in $rules.PSObject.Properties) {
    $key = $rule.Name
    $bounds = $rule.Value
    $values[$key] = if (!$fields.ContainsKey($key)) {
        $bounds.default
    } elseif ($bounds.type -eq 'boolean') {
        if ($fields[$key].ValueKind -notin 'True','False') { throw "$key must be a boolean." }
        $fields[$key].GetBoolean()
    } else {
        Get-DrnPolicyInteger $fields[$key] $bounds.minimum $bounds.maximum $key
    }
    [void]$fields.Remove($key)
}
if ($fields.Count) { throw 'Unknown chat policy field. Check exact spelling and case.' }
if ($values.MinNameLength -gt $values.MaxNameLength) { throw 'MinNameLength cannot exceed MaxNameLength.' }
if ($values.WhisperRange -gt $values.ProximityRange) { throw 'WhisperRange cannot exceed ProximityRange.' }
if ($values.YellRange -ne 0 -and $values.YellRange -le $values.ProximityRange) {
    throw 'YellRange must be zero or greater than ProximityRange.'
}
if ($values.AsideReceptionSeconds -gt 0) {
    if ($values.AsideReceptionSeconds -lt 30) { throw 'AsideReceptionSeconds must be zero or 30 to 3600.' }
    if (!$values.AllowAsides) { throw 'Timed reception requires AllowAsides.' }
}
[pscustomobject]$values
