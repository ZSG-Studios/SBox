#Requires -Version 7.0
# Compare local copies only. No automatic map selection or changes to server data.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Base,
    [string] $Map,
    [switch] $All
)

$ErrorActionPreference = 'Stop'
$rules = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'settings.schema.json') -Raw |
    ConvertFrom-Json -AsHashtable
$modules = $rules.properties.Modules.properties
# The generator omits these optional policies. Reject supplied values until the comparator can validate them.
$unsupported = @('DisabledVehicles','Addons')
# ServerName and map-only Atms have display fallbacks but no shipped values.
$keys = @($rules.properties.Keys | Where-Object { $_ -cnotin 'Modules','ServerName','Atms' -and $_ -cnotin $unsupported }) +
    @($modules.Keys | ForEach-Object { "Modules.$_" }) + @('ServerName','Atms')

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Read-SettingsLayer([string] $Path, [string] $Label) {
    $doc = Open-DrnPolicyDocument $Path $Label

    try {
        $values = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        if ($doc.RootElement.ValueKind -ne 'Object') { throw "$Label must be an object." }
        foreach ($field in $doc.RootElement.EnumerateObject()) {
            $key = $field.Name
            if (!$seen.Add($key)) { throw "$Label contains a duplicate key." }
            if ($key.Equals('Modules', [StringComparison]::Ordinal)) {
                if ($field.Value.ValueKind -ne 'Object') { throw "$Label requires a Modules object." }
                foreach ($entry in $field.Value.EnumerateObject()) {
                    if (!$modules.ContainsKey($entry.Name)) { throw "$Label contains an unknown module." }
                    $name = "Modules.$($entry.Name)"
                    if ($values.ContainsKey($name)) { throw "$Label repeats $name." }
                    if ($entry.Value.ValueKind.ToString() -notin 'True','False') {
                        throw "$Label requires a boolean for $name."
                    }
                    $values.Add($name, $entry.Value.GetBoolean())
                }
                continue
            }
            if ($key -cin $unsupported) { throw "$Label contains $key, which Compare-Settings cannot validate." }
            $rule = $rules.properties[$key]
            if ($key.Equals('ServerName', [StringComparison]::Ordinal)) {
                $name = ''
                if ($field.Value.ValueKind -eq 'String') { $name = $field.Value.GetString().Trim() }
                elseif ($field.Value.ValueKind -ne 'Null') { throw "$Label requires text or null for $key." }
                if ($name.Length -gt 48 -or $name -match '\p{Cc}') {
                    throw "$Label requires at most 48 characters without line breaks for $key."
                }
                $values.Add($key, $name)
                continue
            }
            if ($key.Equals('Atms', [StringComparison]::Ordinal)) {
                # Positions are map data: compared by count only, and rejected outside a map file as the server does.
                if ($Label -ne 'Map') { throw "$Label cannot set Atms. Put ATM positions in a map file." }
                if ($field.Value.ValueKind -ne 'Array' -or $field.Value.GetArrayLength() -gt $rule.maxItems) {
                    throw "$Label requires an array of up to $($rule.maxItems) ATMs for $key."
                }
                foreach ($entry in $field.Value.EnumerateArray()) {
                    if ($entry.ValueKind -ne 'Object') { throw "$Label requires an object for each ATM." }
                    $position = [System.Text.Json.JsonElement]::new()
                    if (!$entry.TryGetProperty('Position', [ref]$position) -or $position.ValueKind -ne 'Array' -or
                        $position.GetArrayLength() -ne 3) {
                        throw "$Label requires Position [x, y, z] for each ATM."
                    }
                }
                $values.Add($key, "$($field.Value.GetArrayLength()) (map file)")
                continue
            }
            if ($key.Equals('DisabledClothingHues', [StringComparison]::Ordinal)) {
                if ($field.Value.ValueKind -ne 'Array' -or $field.Value.GetArrayLength() -gt $rule.maxItems) {
                    throw "$Label requires an array of up to six hue keys for $key."
                }
                $allowed = [Collections.Generic.HashSet[string]]::new([string[]]$rule.items.enum, [StringComparer]::Ordinal)
                $hues = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
                foreach ($entry in $field.Value.EnumerateArray()) {
                    if ($entry.ValueKind -ne 'String' -or !$allowed.Contains($entry.GetString()) -or !$hues.Add($entry.GetString())) {
                        throw "$Label requires unique, exact clothing hue keys for $key."
                    }
                }
                $values.Add($key, '[' + ($hues -join ', ') + ']')
                continue
            }
            if ($key.Equals('StartingLoadout', [StringComparison]::Ordinal)) {
                if ($field.Value.ValueKind -ne 'Array' -or $field.Value.GetArrayLength() -gt $rule.maxItems) {
                    throw "$Label requires an array of up to $($rule.maxItems) weapon prefab paths for $key."
                }
                $paths = [Collections.Generic.List[string]]::new()
                $seenPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
                foreach ($entry in $field.Value.EnumerateArray()) {
                    $path = if ($entry.ValueKind -eq 'String') { $entry.GetString() } else { '' }
                    if ($path.Length -gt $rule.items.maxLength -or $path -cnotmatch $rule.items.pattern -or $path -eq '.prefab' -or
                        $path.Contains('//') -or !$seenPaths.Add($path)) {
                        throw "$Label requires unique weapon prefab paths such as weapons/physgun/physgun.prefab for $key."
                    }
                    $paths.Add($path)
                }
                # Hotbar order matters, so the list keeps its order.
                $values.Add($key, '[' + ($paths -join ', ') + ']')
                continue
            }
            if ($key.Equals('NonDiscardableProducts', [StringComparison]::Ordinal)) {
                if ($field.Value.ValueKind -ne 'Array') { throw "$Label requires an array for $key." }
                $ids = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
                foreach ($entry in $field.Value.EnumerateArray()) {
                    if ($entry.ValueKind -ne 'String') { throw "$Label requires product IDs for $key." }
                    $id = $entry.GetString()
                    Confirm-DrnPriceId $id 'product'
                    if (!$ids.Add($id)) { throw "$Label repeats a product ID in $key." }
                }
                $values.Add($key, '[' + ($ids -join ', ') + ']')
                continue
            }
            if ($rule.type -eq 'boolean') {
                if ($field.Value.ValueKind.ToString() -notin 'True','False') {
                    throw "$Label requires a boolean for $key."
                }
                $values.Add($key, $field.Value.GetBoolean())
                continue
            }
            if ($rule.type -ne 'integer') { throw "$Label contains an unknown setting." }
            $number = 0
            if ($field.Value.ValueKind -ne 'Number' -or !$field.Value.TryGetInt32([ref]$number) -or
                $number -lt $rule.minimum -or $number -gt $rule.maximum) {
                throw "$Label requires a plain integer from $($rule.minimum) to $($rule.maximum) for $key."
            }
            if ($key -ceq 'ProposalSupportTarget' -and $number -eq 1) {
                throw "$Label requires zero or an integer from 2 through 64 for ProposalSupportTarget."
            }
            $values.Add($key, $number)
        }
        return $values
    } finally { $doc.Dispose() }
}

$defaults = Read-SettingsLayer (Join-Path $PSScriptRoot 'settings.example.json') 'Defaults'
$operator = Read-SettingsLayer $Base 'Base'
$override = if ($PSBoundParameters.ContainsKey('Map')) { Read-SettingsLayer $Map 'Map' } else { @{} }
$required = @($keys | Where-Object { $_ -cnotin 'ServerName','Atms' })
$missing = @($required | Where-Object { !$defaults.ContainsKey($_) })
if ($missing.Count -or $defaults.Count -ne $required.Count) { throw 'Incomplete shipped defaults.' }
$defaults['ServerName'] = ''
$defaults['Atms'] = 'map default'

$rows = foreach ($key in $keys) {
    $origin = 'Default'
    $baseValue = $defaults[$key]
    if ($operator.ContainsKey($key)) {
        $origin = 'Base'
        $baseValue = $operator[$key]
    }
    $effective = $baseValue
    if ($override.ContainsKey($key)) {
        $origin = 'Map'
        $effective = $override[$key]
    }
    [pscustomobject]@{
        Key = $key
        Default = $defaults[$key]
        Base = $baseValue
        Effective = $effective
        Origin = $origin
        Changed = $effective -ne $defaults[$key]
    }
}

# Use the resolved rows before filtering. A map can restore every key to its default.
$discardCap = $rows.Where({ $_.Key -eq 'MaxDiscardUnitsPerAction' })[0]
$referenceCap = if ($PSBoundParameters.ContainsKey('Map')) { $discardCap.Base } else { $discardCap.Default }
if ($discardCap.Effective -lt $referenceCap) {
    Write-Information "MaxDiscardUnitsPerAction reduced from $referenceCap to $($discardCap.Effective) for new manual discard requests only." -InformationAction Continue
}
$discard = $rows.Where({ $_.Key -in 'Modules.Characters','Modules.Inventory','Modules.InventoryDiscard' })
$parents = $discard.Where({ !$_.Effective -and $_.Key -ne 'Modules.InventoryDiscard' })
if ($parents.Count) {
    Write-Information "Deliberate discard, inventory reads and protection controls unavailable. Enable $($parents.Key -join ' and ') for inventory access." -InformationAction Continue
} elseif ($discard.Effective -contains $false) {
    Write-Information 'Deliberate discard disabled by Modules.InventoryDiscard. Inventory reads and protection controls remain available.' -InformationAction Continue
} elseif ($discard.Base -contains $false) {
    Write-Information 'Deliberate discard, inventory reads and protection controls enabled by settings.' -InformationAction Continue
}
# Resolve grant prerequisites before duration restrictions, in the same order as the garage doctor.
$byKey = @{}
foreach ($row in $rows) { $byKey[$row.Key] = $row }
$required = 'Modules.Vehicles','Modules.GarageGuestGrants','Modules.Characters','Modules.Economy','Modules.Commerce','Modules.PropProtection'
$missing = $required.Where({ !$byKey[$_].Effective })
$session = $byKey['Modules.GarageSessionPasses']
$ten = $byKey['Modules.GarageTenMinutePasses']
$incoming = $byKey['Modules.GarageIncomingOptIn']
$grantNotice = if ($missing.Count) {
    "New guest driver grants unavailable. Enable $($missing -join ' and ') to use this feature."
} elseif (!$session.Effective -and !$ten.Effective) {
    'New guest driver grants limited to 2-minute passes. Modules.GarageSessionPasses and Modules.GarageTenMinutePasses are disabled.'
} elseif (!$ten.Effective) {
    'New guest driver grants limited to session or 2-minute passes. Modules.GarageTenMinutePasses is disabled.'
} elseif (!$session.Effective) {
    'New guest driver grants limited to timed passes (2 or 10 minutes). Modules.GarageSessionPasses is disabled.'
} elseif (!$session.Base -or !$ten.Base -or $required.Where({ !$byKey[$_].Base }).Count) {
    'New guest driver grants permitted by policy for the session or for 2 or 10 minutes.'
}
$incomingNotice = if ($incoming.Effective) {
    'GarageIncomingOptIn = true. New passes default to declined until the recipient opts in this session.'
} elseif ($incoming.Base) {
    'GarageIncomingOptIn = false. New passes default to allowed unless the recipient sets a preference.'
}
if ($grantNotice -or $incomingNotice) {
    $policy = (@($grantNotice, $incomingNotice) -ne $null) -join ' '
    if ($incomingNotice) { $policy += ' The incoming default affects only players following server settings. Personal preferences and active breaks stay unchanged.' }
    Write-Information "$policy Existing passes keep their original duration. Guests can still return passes and owners can revoke them while their sessions remain current." -InformationAction Continue
}
$rows | Where-Object { $All -or $_.Changed }
