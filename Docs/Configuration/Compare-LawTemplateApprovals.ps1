#Requires -Version 7.0
# Compare explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Suggestions
)

$ErrorActionPreference = 'Stop'
$idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Get-LawText([System.Text.Json.JsonElement] $Value, [string] $Label) {
    if ($Value.ValueKind -ne 'String') { throw "$Label requires string SuggestedText." }
    $text = $Value.GetString()
    if (!$text.Length -or $text.Length -gt 512 -or $text -match '^ | $|  |[<>]' -or !$text.IsNormalized()) {
        throw "$Label requires 1-512 plain NFC units with single interior spaces."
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

function Read-LawReviews([string] $Path, [string] $Label) {
    $fields = Read-DrnPolicyObject $Path $Label
    $reviews = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($id in $fields.Keys) {
        $review = $fields[$id]
        if ($id -cnotmatch $idPattern -or $review.ValueKind -ne 'Object') {
            throw "$Label requires canonical template IDs and review objects."
        }
        $entries = @($review.EnumerateObject())
        if ($entries.Count -ne 1 -or !$entries[0].Name.Equals('SuggestedText')) {
            throw "$Label requires exactly one SuggestedText field for $id."
        }
        $reviews.Add($id, (Get-LawText $entries[0].Value "$Label $id"))
    }
    return $reviews
}

$old = Read-LawReviews $Before 'Before'
$next = Read-LawReviews $Candidate 'Candidate'
$local = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($path in $Suggestions) {
    if ([IO.Path]::GetExtension($path) -cne '.drnlaw') { throw 'Expected a .drnlaw file.' }
    $fields = Read-DrnPolicyObject $path 'Suggestion'
    if ($fields.Count -ne 2 -or $fields['TemplateId'].ValueKind -ne 'String' -or !$fields.ContainsKey('SuggestedText')) {
        throw 'Expected only TemplateId and SuggestedText in the suggestion.'
    }
    $id = $fields['TemplateId'].GetString()
    if ($id -cnotmatch $idPattern) { throw 'Invalid template ID.' }
    if ($local.ContainsKey($id)) { throw "Duplicate suggestion for $id." }
    $local.Add($id, (Get-LawText $fields['SuggestedText'] "Suggestion $id"))
}

$ids = [Collections.Generic.SortedSet[string]]::new($local.Keys, [StringComparer]::Ordinal)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
# A single unresolved review rejects the complete candidate, even for other exact matches.
$valid = $true
foreach ($id in $next.Keys) {
    if (!$next[$id].Equals($local[$id])) {
        $valid = $false
        break
    }
}
foreach ($id in $ids) {
    $result = if (!$next.ContainsKey($id)) {
        if ($old.ContainsKey($id)) { 'Withdrawn' } else { 'Unreviewed' }
    } elseif (!$local.ContainsKey($id)) { 'MissingSuggestion' }
    elseif ($next[$id].Equals($local[$id])) { 'ExactMatch' }
    else { 'TextMismatch' }

    [pscustomobject]@{
        TemplateId = $id
        Result = $result
        ReviewChanged = ![string]::Equals($old[$id], $next[$id], [StringComparison]::Ordinal)
        CandidateValid = $valid
        ReviewedUnits = if ($next.ContainsKey($id)) { $next[$id].Length }
        ExceedsDefaultLimit = if ($next.ContainsKey($id)) { $next[$id].Length -gt 256 }
    }
}