#Requires -Version 7.0
# Read one explicit policy. No map discovery, placement checks or live data.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Path)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Read-ClinicSite([System.Text.Json.JsonElement] $Site) {
    $siteFields = [hashtable]::new([StringComparer]::Ordinal)
    foreach ($field in $Site.EnumerateObject()) {
        if ($siteFields.Contains($field.Name)) { throw 'Duplicate clinic field.' }
        if ($field.Name -ceq 'Annex') {
            $siteFields[$field.Name] = Read-ClinicSite $field.Value
        } elseif ($field.Name -ceq 'Position') {
            $siteFields.Position = @($field.Value.EnumerateArray() | ForEach-Object { [single]$_.GetDouble() })
        } elseif ($field.Name -ceq 'Enabled') {
            $siteFields.Enabled = $field.Value.GetBoolean()
        } elseif ($field.Name -ceq 'MapId') {
            $siteFields.MapId = $field.Value.GetString()
        } elseif ($field.Name -cin 'Label','FrenchLabel','Directions','FrenchDirections') {
            $line = $field.Value.GetString()
            $limit = if ($field.Name.EndsWith('Label')) { 48 } else { 80 }
            if (!$line.IsNormalized() -or $line.Length -gt $limit) { throw 'Check clinic text length and NFC normalization.' }
            for ($i = 0; $i -lt $line.Length; $i++) {
                if ([char]::GetUnicodeCategory($line, $i).ToString() -in 'Control','Format','Surrogate') {
                    throw 'Invalid clinic text character.'
                }
                if ([char]::IsHighSurrogate($line, $i)) { $i++ }
            }
            $siteFields[$field.Name] = $line
        } else {
            $siteFields[$field.Name] = $field.Value.GetInt32()
        }
    }
    return $siteFields
}

$doc = Open-DrnPolicyDocument $Path 'Clinic'
try {
    $json = $doc.RootElement.GetRawText()
    $schema = Join-Path $PSScriptRoot 'clinic.schema.json'
    if (!(Test-Json -Json $json -SchemaFile $schema -ErrorAction SilentlyContinue)) {
        throw 'Invalid clinic policy. Check the clinic schema and required site fields.'
    }
    $policy = Read-ClinicSite $doc.RootElement

    if ($policy.MapId -match '^[0-9]+$' -and ![ulong]::TryParse($policy.MapId, [ref]$null)) {
        throw 'Clinic map ID exceeds the Workshop ID limit.'
    }
    if ($policy.Enabled -and $policy.Annex) {
        $primary = $policy.Position
        $annex = $policy.Annex.Position
        if ($primary[0] -eq $annex[0] -and $primary[1] -eq $annex[1] -and $primary[2] -eq $annex[2]) {
            throw 'Annex.Position matches Position at game precision. Move the annex or remove Annex.'
        }
    }
    [pscustomobject]@{
        Enabled = [bool]$policy.Enabled
        MapId = $policy.MapId
        Position = $policy.Position
        Label = $policy.Label ?? 'Clinic'
        FrenchLabel = $policy.FrenchLabel ?? $policy.Label ?? 'Clinique'
        Directions = $policy.Directions
        FrenchDirections = $policy.FrenchDirections ?? $policy.Directions
        Radius = $policy.Radius ?? 96
        HealPoints = $policy.HealPoints ?? 25
        CooldownSeconds = $policy.CooldownSeconds ?? 60
        HasAnnex = ($policy.Enabled -and $null -ne $policy.Annex)
        Annex = if ($policy.Enabled -and $policy.Annex) {
            [pscustomobject]@{
                Position = $policy.Annex.Position
                Label = $policy.Annex.Label
                FrenchLabel = $policy.Annex.FrenchLabel
                Directions = $policy.Annex.Directions
                FrenchDirections = $policy.Annex.FrenchDirections ?? $policy.Annex.Directions
            }
        }
    }
} finally { $doc.Dispose() }
