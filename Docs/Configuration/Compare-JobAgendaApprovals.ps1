#Requires -Version 7.0
# Compare explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Briefs
)

$ErrorActionPreference = 'Stop'
$idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Get-AgendaText([System.Text.Json.JsonElement] $Value, [string] $Label) {
    if ($Value.ValueKind -ne 'String') { throw "$Label requires string Instructions." }
    $text = $Value.GetString()
    if (!$text.Length -or $text.Length -gt 240 -or $text -match '^ | $|  |[<>]' -or !$text.IsNormalized()) {
        throw "$Label requires 1-240 plain NFC units with single interior spaces."
    }
    for ($i = 0; $i -lt $text.Length; $i++) {
        $c = $text[$i]
        if (([char]::IsWhiteSpace($c) -and $c -ne ' ') -or
            [char]::GetUnicodeCategory($text, $i).ToString() -in 'Control','Format','Surrogate') {
            throw "$Label contains invalid characters."
        }
        if ([char]::IsHighSurrogate($c)) { $i++ }
    }
    return $text
}

function Read-AgendaReviews([string] $Path, [string] $Label) {
    $fields = Read-DrnPolicyObject $Path $Label
    $reviews = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($id in $fields.Keys) {
        $review = $fields[$id]
        if ($id -cnotmatch $idPattern -or $review.ValueKind -ne 'Object') {
            throw "$Label requires canonical job IDs and review objects."
        }
        $lines = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        foreach ($entry in $review.EnumerateObject()) {
            $key = $entry.Name
            if ((!$key.Equals('Instructions') -and !$key.Equals('FrenchInstructions')) -or $lines.ContainsKey($key)) {
                throw "$Label has an unknown or duplicate field for $id."
            }
            $lines.Add($key, (Get-AgendaText $entry.Value "$Label $id $key"))
        }
        if (!$lines.ContainsKey('Instructions')) { throw "$Label requires Instructions for $id." }
        $reviews.Add($id, $lines)
    }
    return $reviews
}

$old = Read-AgendaReviews $Before 'Before'
# The setup preflight supplies the same path for both sides.
$next = if ($Before.Equals($Candidate)) { $old } else { Read-AgendaReviews $Candidate 'Candidate' }
$local = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($path in $Briefs) {
    if ([IO.Path]::GetExtension($path) -cne '.drnbrief') { throw 'Expected a .drnbrief file.' }
    $fields = Read-DrnPolicyObject $path 'Brief'
    if ($fields.Count -ne 2 -or $fields['JobId'].ValueKind -ne 'String' -or !$fields.ContainsKey('Instructions')) {
        throw 'Expected only JobId and Instructions in the brief.'
    }
    $id = $fields['JobId'].GetString()
    if ($id -cnotmatch $idPattern) { throw 'Invalid brief job ID.' }
    if ($local.ContainsKey($id)) { throw "Duplicate brief for $id." }
    $local.Add($id, (Get-AgendaText $fields['Instructions'] "Brief $id"))
}

$ids = [Collections.Generic.SortedSet[string]]::new($local.Keys, [StringComparer]::Ordinal)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
foreach ($id in $ids) {
    $result = if (!$next.ContainsKey($id)) {
        if ($old.ContainsKey($id)) { 'Withdrawn' } else { 'Unreviewed' }
    } elseif (!$local.ContainsKey($id)) { 'MissingBrief' }
    elseif ($next[$id]['Instructions'].Equals($local[$id])) { 'ExactMatch' }
    else { 'TextMismatch' }

    [pscustomobject]@{
        JobId = $id
        Result = $result
        BriefPresent = $local.ContainsKey($id)
        ReviewChanged = $old.ContainsKey($id) -ne $next.ContainsKey($id) -or
            ($old.ContainsKey($id) -and $next.ContainsKey($id) -and
                (!$old[$id]['Instructions'].Equals($next[$id]['Instructions']) -or
                 ![string]::Equals($old[$id]['FrenchInstructions'], $next[$id]['FrenchInstructions'], [StringComparison]::Ordinal)))
        BlocksReload = $result -in 'MissingBrief','TextMismatch'
    }
}