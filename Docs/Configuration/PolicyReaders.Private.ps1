#Requires -Version 7.0
# Private to the offline policy scripts. Callers dispose the returned document.
function Open-DrnPolicyDocument([string] $Path, [string] $Label) {
    if (!$Path -or $Path -match '^[\\/]{2}|::') { throw "$Label requires a local file." }
    try {
        $file = Get-Item -LiteralPath $Path -Force
        if ($file -isnot [IO.FileInfo]) { throw 'Expected a file.' }
        $text = [IO.File]::ReadAllText($file.FullName, [Text.UTF8Encoding]::new($false, $true))
        return [System.Text.Json.JsonDocument]::Parse($text)
    } catch { throw "$Label must be a readable local JSON file." }
}

function Read-DrnPolicyObject([string] $Path, [string] $Label) {
    $doc = Open-DrnPolicyDocument $Path $Label

    try {
        if ($doc.RootElement.ValueKind -ne 'Object') { throw "$Label must be an object." }
        $fields = [Collections.Generic.Dictionary[string,System.Text.Json.JsonElement]]::new([StringComparer]::Ordinal)
        foreach ($field in $doc.RootElement.EnumerateObject()) {
            if ($fields.ContainsKey($field.Name)) { throw "$Label contains a duplicate key." }
            $fields.Add($field.Name, $field.Value.Clone())
        }
        return $fields
    } finally { $doc.Dispose() }
}

# Shared by property and vehicle prices. Catalog validation stays in each caller.
function Confirm-DrnPriceId([string] $Id, [string] $Kind) {
    $idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'
    if ($Id -cnotmatch $idPattern) {
        throw "Invalid $Kind ID."
    }
}

function Read-DrnPriceRules([string] $Path, [string] $Label, [string] $Kind) {
    $fields = Read-DrnPolicyObject $Path $Label
    $rules = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($id in $fields.Keys) {
        Confirm-DrnPriceId $id $Kind
        $rule = $fields[$id]
        if ($rule.ValueKind -ne 'Object') { throw "$Label requires a rule object for $id." }
        $entries = @($rule.EnumerateObject())
        if ($entries.Count -ne 1) { throw "$Label requires exactly one field for $id." }
        $entry = $entries[0]
        $price = 0
        if ($entry.Name.Equals('Purchasable') -and $entry.Value.ValueKind -eq 'False') {
            $rules.Add($id, $null)
        } elseif ($entry.Name.Equals('Price') -and $entry.Value.ValueKind -eq 'Number' -and
                  $entry.Value.TryGetInt32([ref]$price) -and $price -gt 0) {
            $rules.Add($id, $price)
        } else { throw "$Label requires positive integer Price or Purchasable set to false for $id." }
    }
    return $rules
}

function Get-DrnPriceState($Rules, [string] $Id) {
    if (!$Rules.ContainsKey($Id)) { return 'Omitted' }
    if ($null -eq $Rules[$Id]) { return 'Blocked' }
    return 'Priced'
}

function Get-DrnPolicyInteger([System.Text.Json.JsonElement] $Value, [int] $Min, [int] $Max, [string] $Label) {
    $n = 0
    if ($Value.ValueKind -ne 'Number' -or !$Value.TryGetInt32([ref]$n) -or $n -lt $Min -or $n -gt $Max) {
        throw "$Label requires a plain integer from $Min through $Max."
    }
    return $n
}

function Read-DrnSalarySnapshot([string] $Salaries, [string] $Tax, [string[]] $ActiveJobIds) {
    $idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'
    $active = $null
    $checkJobs = $PSBoundParameters.ContainsKey('ActiveJobIds')
    if ($checkJobs) {
        if ($null -eq $ActiveJobIds) { throw 'Supply active IDs or an explicit empty array.' }
        $active = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($id in $ActiveJobIds) {
            if (!$id -or $id -cnotmatch $idPattern -or !$active.Add($id)) {
                throw 'ActiveJobIds requires unique canonical job IDs.'
            }
        }
    }
    $salary = Read-DrnPolicyObject $Salaries 'Salaries'
    $taxPolicy = Read-DrnPolicyObject $Tax 'Tax'
    $interval = 300
    $rate = 0
    $amounts = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
    foreach ($key in $salary.Keys) {
        $value = $salary[$key]
        if ($key.Equals('IntervalSeconds')) {
            $interval = Get-DrnPolicyInteger $value 60 86400 $key
        } elseif ($key.Equals('PayAutomatically')) {
            if ($value.ValueKind.ToString() -notin 'True','False') { throw 'PayAutomatically requires a boolean.' }
        } elseif ($key.Equals('Amounts')) {
            if ($value.ValueKind -ne 'Object') { throw 'Amounts must be an object.' }
            foreach ($job in $value.EnumerateObject()) {
                if ($job.Name -cnotmatch $idPattern -or $amounts.ContainsKey($job.Name)) {
                    throw 'Invalid or repeated salary job ID.'
                }
                if ($checkJobs -and !$active.Contains($job.Name)) {
                    throw "Salary job $($job.Name) is missing from ActiveJobIds."
                }
                $amounts.Add($job.Name, (Get-DrnPolicyInteger $job.Value 1 1000000 'Amount'))
            }
        } else { throw 'Unknown salary field.' }
    }
    foreach ($key in $taxPolicy.Keys) {
        if (!$key.Equals('RateBasisPoints')) { throw 'Unknown tax field.' }
        $rate = Get-DrnPolicyInteger $taxPolicy[$key] 0 10000 $key
    }

    return [pscustomobject]@{
        Active = $active
        Amounts = $amounts
        IntervalSeconds = $interval
        RateBasisPoints = $rate
    }
}

function Get-DrnSalaryQuote($Snapshot, [string] $JobId) {
    $amounts = $Snapshot.Amounts
    $rate = $Snapshot.RateBasisPoints
    $gross = $withheld = $net = $null
    if ($amounts.ContainsKey($JobId)) {
        $gross = $amounts[$JobId]
        # Use the integer quotient once. PowerShell's / followed by an int cast can round up.
        [long]$remainder = 0
        $withheld = [Math]::DivRem(([long]$gross * $rate), [long]10000, [ref]$remainder)
        $net = $gross - $withheld
    }
    $quote = [ordered]@{
        JobId = $JobId
        HasAmount = $amounts.ContainsKey($JobId)
        IntervalSeconds = $Snapshot.IntervalSeconds
        RateBasisPoints = $rate
        Gross = $gross
        Tax = $withheld
        Net = $net
    }
    if ($null -ne $Snapshot.Active) { $quote['JobActive'] = $Snapshot.Active.Contains($JobId) }
    [pscustomobject]$quote
}

function Read-DrnRestPolicy([string] $Path) {
    $fields = Read-DrnPolicyObject $Path 'Rest'
    $policy = [ordered]@{ Enabled = $false; SecondsToRest = 15; MovementTolerance = 4; RestBenefitSeconds = 0; RestBenefitCooldownSeconds = 0 }
    foreach ($key in $fields.Keys) {
        $value = $fields[$key]
        if ($key.Equals('Enabled')) {
            if ($value.ValueKind.ToString() -notin 'True','False') { throw 'Rest requires a JSON boolean for Enabled.' }
            $policy.Enabled = $value.GetBoolean()
        } elseif ($key.Equals('SecondsToRest')) {
            $policy.SecondsToRest = Get-DrnPolicyInteger $value 5 120 'Rest SecondsToRest'
        } elseif ($key.Equals('MovementTolerance')) {
            $policy.MovementTolerance = Get-DrnPolicyInteger $value 0 16 'Rest MovementTolerance'
        } elseif ($key.Equals('RestBenefitSeconds')) {
            $policy.RestBenefitSeconds = Get-DrnPolicyInteger $value 0 300 'Rest RestBenefitSeconds'
        } elseif ($key.Equals('RestBenefitCooldownSeconds')) {
            $policy.RestBenefitCooldownSeconds = Get-DrnPolicyInteger $value 0 3600 'Rest RestBenefitCooldownSeconds'
        } else { throw 'Unknown Rest field. Check spelling and case.' }
    }
    if ($policy.RestBenefitCooldownSeconds -gt 0 -and (!$policy.Enabled -or !$policy.RestBenefitSeconds)) {
        throw 'A positive RestBenefitCooldownSeconds requires Enabled true and a positive RestBenefitSeconds.'
    }
    return $policy
}

function Get-DrnNeedsDefaults {
    return [ordered]@{ Enabled = $true; SecondsPerPoint = 120 }
}

function Read-DrnNeedsPolicy([string] $Path, [string] $Label) {
    $fields = Read-DrnPolicyObject $Path $Label
    $policy = Get-DrnNeedsDefaults
    $survivalRanges = [ordered]@{ WaterSecondsPerPoint = 1, 3600; LowLevel = 0, 99; LowStaminaRegenPercent = 0, 100; LowMoveSpeedPercent = 25, 100; EmptyMoveSpeedPercent = 25, 100; StarveDamage = 0, 100; StarveIntervalSeconds = 1, 600; StarveMinHealth = 0, 99; SprintDrainPerSecond = 0, 100; JumpCost = 0, 100; StaminaRegenPerSecond = 0, 100; StaminaRegenDelayMs = 0, 30000; StaminaRecoverAt = 0, 100; RespawnLevel = 0, 100; RememberMinutes = 0, 1440; ExertionFoodPercent = 100, 500; ExertionWaterPercent = 100, 500 }
    foreach ($key in $fields.Keys) {
        $value = $fields[$key]
        if ($key.Equals('Enabled') -or $key.Equals('AllowV4FoodDebits') -or $key.Equals('AllowLowFullnessReminder') -or $key.Equals('ShowLowFullnessDistance') -or $key.Equals('ShowFoodPicker') -or $key.Equals('ShowFoodSuggestion') -or $key.Equals('AvoidFoodWaste') -or $key.Equals('ShowFoodInfo') -or $key.Equals('ShowFoodCapacity') -or $key.Equals('FoodEnabled') -or $key.Equals('WaterEnabled') -or $key.Equals('StaminaEnabled')) {
            if ($value.ValueKind.ToString() -notin 'True','False') {
                throw "$Label requires a JSON boolean for $key."
            }
            $policy[$key] = $value.GetBoolean()
        } elseif ($key.Equals('LowFullnessHint')) {
            $policy[$key] = Get-DrnPolicyInteger $value 1 99 "$Label LowFullnessHint"
        } elseif ($survivalRanges.Contains($key)) {
            $range = $survivalRanges[$key]
            $policy[$key] = Get-DrnPolicyInteger $value $range[0] $range[1] "$Label $key"
        } elseif ($key.Equals('SecondsPerPoint')) {
            $seconds = 0
            if ($value.ValueKind -ne 'Number' -or !$value.TryGetInt32([ref]$seconds) -or
                $seconds -lt 1 -or $seconds -gt 3600) {
                throw "$Label requires a plain integer from 1 through 3600 for SecondsPerPoint."
            }
            $policy.SecondsPerPoint = $seconds
        } else { throw "$Label contains an unknown needs field. Check spelling and case." }
    }
    if ($policy['ShowFoodSuggestion'] -and $policy.Contains('ShowFoodPicker') -and !$policy.ShowFoodPicker) {
        throw "$Label requires ShowFoodPicker when ShowFoodSuggestion is true."
    }
    if ($policy['AvoidFoodWaste'] -and !$policy['ShowFoodSuggestion']) {
        throw "$Label requires ShowFoodSuggestion when AvoidFoodWaste is true."
    }
    if ($policy['ShowFoodCapacity'] -and $policy.Contains('ShowFoodInfo') -and !$policy.ShowFoodInfo) {
        throw "$Label requires ShowFoodInfo when ShowFoodCapacity is true."
    }
    if ($policy['ShowLowFullnessDistance'] -and !$policy.Contains('LowFullnessHint')) {
        throw "$Label requires LowFullnessHint when ShowLowFullnessDistance is true."
    }
    if ($policy['AllowLowFullnessReminder'] -and !$policy.Contains('LowFullnessHint')) {
        throw "$Label requires LowFullnessHint when AllowLowFullnessReminder is true."
    }
    $low = if ($policy.Contains('LowMoveSpeedPercent')) { $policy.LowMoveSpeedPercent } else { 85 }
    $empty = if ($policy.Contains('EmptyMoveSpeedPercent')) { $policy.EmptyMoveSpeedPercent } else { 70 }
    if ($empty -gt $low) { throw "$Label requires EmptyMoveSpeedPercent at most LowMoveSpeedPercent." }
    return $policy
}

function Read-DrnFoodApprovals([string] $Path, [string] $Label) {
    $idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'
    $fields = Read-DrnPolicyObject $Path $Label
    $points = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
    foreach ($key in $fields.Keys) {
        $value = $fields[$key]
        $number = 0
        if ($key -cnotmatch $idPattern) { throw "$Label contains an invalid product ID." }
        if ($value.ValueKind -ne 'Number' -or !$value.TryGetInt32([ref]$number) -or
            $number -lt 1 -or $number -gt 100) {
            throw "$Label requires plain integer points from 1 through 100."
        }
        $points.Add($key, $number)
    }
    return $points
}
