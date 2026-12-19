#Requires -Version 7.0
# Preview a complete local event policy without starting an event.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Path)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')
$fields = Read-DrnPolicyObject $Path 'City event'
$rules = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'city-event.schema.json') -Raw | ConvertFrom-Json).properties
$hasMinimum = $fields.ContainsKey('MinimumVolunteers')
$policy = [ordered]@{}
foreach ($rule in $rules.PSObject.Properties) {
    $key = $rule.Name
    $bounds = $rule.Value
    if (!$fields.ContainsKey($key)) {
        $policy[$key] = $bounds.default
        continue
    }
    $field = $fields[$key]
    [void]$fields.Remove($key)
    if ($bounds.type -eq 'integer') {
        $policy[$key] = Get-DrnPolicyInteger $field $bounds.minimum $bounds.maximum $key
    } elseif ($bounds.type -eq 'boolean') {
        if ($field.ValueKind -notin 'True','False') { throw "$key must be a boolean." }
        $policy[$key] = $field.GetBoolean()
    } else {
        if ($field.ValueKind -ne 'String') { throw "$key requires plain text." }
        $text = $field.GetString()
        $limit = $bounds.maxLength ?? 160
        if (!$text.Length -or $text.Length -gt $limit -or !$text.IsNormalized() -or
            $text -match '^ | $|[^\S ]|[<>]') { throw "$key requires one plain NFC line of 1 to $limit UTF-16 units." }
        for ($i = 0; $i -lt $text.Length; $i++) {
            if ([char]::GetUnicodeCategory($text, $i).ToString() -in 'Control','Format','Surrogate') {
                throw "Invalid character in $key."
            }
            if ([char]::IsHighSurrogate($text, $i)) { $i++ }
        }
        $policy[$key] = $text
    }
}
if ($fields.Count) { throw 'Unknown city event field. Check exact spelling and case.' }
if ($policy.Enabled -and !$policy.Message) { throw 'An enabled event requires Message.' }
if ($policy.FrenchVenue -and !$policy.Venue) { throw 'FrenchVenue requires Venue.' }
if ($policy.SignupSeconds -gt 0 -and (!$policy.MaxAttendees -or $policy.SignupSeconds -ge $policy.DurationSeconds)) {
    throw 'Positive SignupSeconds requires positive MaxAttendees and must be less than DurationSeconds.'
}
if ($policy.NotifyPromotions -and !$policy.WaitlistCapacity) { throw 'NotifyPromotions requires positive WaitlistCapacity.' }
if (!$policy.MaxAttendees -and ($policy.WaitlistCapacity -or $policy.AllowVolunteerDraw)) {
    throw 'Waitlists and volunteer draws require positive MaxAttendees.'
}
if ($hasMinimum -and
    (!$policy.AllowVolunteerDraw -or $policy.MinimumVolunteers -gt $policy.MaxAttendees)) {
    throw 'MinimumVolunteers requires an enabled draw and cannot exceed MaxAttendees.'
}
$policy.Message ??= ''
$policy.FrenchMessage ??= $policy.Message
$policy.FrenchVenue ??= $policy.Venue
[pscustomobject]$policy
