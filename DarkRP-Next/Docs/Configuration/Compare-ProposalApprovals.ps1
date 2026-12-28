#Requires -Version 7.0
# Compare explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $Proposals
)

$ErrorActionPreference = 'Stop'
$idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Get-ProposalText([System.Text.Json.JsonElement] $Value, [int] $Limit, [bool] $PublicText) {
    if ($Value.ValueKind -ne 'String') { throw 'Expected a question or label string.' }
    $text = $Value.GetString()
    if ([string]::IsNullOrWhiteSpace($text) -or $text.Length -gt $Limit) {
        throw "Expected nonblank proposal text up to $Limit UTF-16 units."
    }
    # Public discovery enforces plain text. Reviews must match the discovered strings exactly.
    if ($PublicText) {
        if (!$text.Equals($text.Trim()) -or $text -match '  |[<>]' -or !$text.IsNormalized()) {
            throw 'Invalid proposal text or spacing.'
        }
        for ($i = 0; $i -lt $text.Length; $i++) {
            $c = $text[$i]
            if (([char]::IsWhiteSpace($c) -and $c -ne ' ') -or
                [char]::GetUnicodeCategory($text, $i).ToString() -in 'Control','Format','Surrogate') {
                throw 'Invalid proposal character.'
            }
            if ([char]::IsHighSurrogate($c)) { $i++ }
        }
    }
    return $text
}

function Get-ProposalWording($Fields, [bool] $PublicText) {
    if (!$Fields.ContainsKey('Question') -or !$Fields.ContainsKey('Labels') -or
        $Fields['Labels'].ValueKind -ne 'Array') { throw 'Expected Question and a Labels array.' }
    $question = Get-ProposalText $Fields['Question'] 160 $PublicText
    $count = $Fields['Labels'].GetArrayLength()
    if ($count -lt 2 -or $count -gt 6) { throw 'Expected 2 to 6 proposal labels.' }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $labels = foreach ($item in $Fields['Labels'].EnumerateArray()) {
        $label = Get-ProposalText $item 48 $PublicText
        if (!$seen.Add($label)) { throw 'Repeated proposal label.' }
        $label
    }
    return [pscustomobject]@{ Question = $question; Labels = $labels }
}

function Read-ProposalReviews([string] $Path, [string] $Label) {
    $entries = Read-DrnPolicyObject $Path $Label
    $reviews = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($id in $entries.Keys) {
        if ($id -cnotmatch $idPattern -or $entries[$id].ValueKind -ne 'Object') {
            throw "$Label requires canonical proposal IDs and review objects."
        }
        $fields = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
        foreach ($entry in $entries[$id].EnumerateObject()) {
            if (!$fields.TryAdd($entry.Name, $entry.Value)) { throw "$Label repeats a field for $id." }
        }
        if ($fields.Count -ne 2) { throw "$Label requires only Question and Labels for $id." }
        $reviews.Add($id, (Get-ProposalWording $fields $false))
    }
    return $reviews
}

function Compare-ProposalWording($Left, $Right) {
    if (!$Left.Question.Equals($Right.Question)) { return 'QuestionMismatch' }
    if ($Left.Labels.Count -ne $Right.Labels.Count) { return 'LabelsMismatch' }
    for ($i = 0; $i -lt $Left.Labels.Count; $i++) {
        if (!$Left.Labels[$i].Equals($Right.Labels[$i])) { return 'LabelsMismatch' }
    }
    return 'ExactMatch'
}

$old = Read-ProposalReviews $Before 'Before'
$next = Read-ProposalReviews $Candidate 'Candidate'
$local = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach ($path in $Proposals) {
    if ([IO.Path]::GetExtension($path) -cne '.drnpoll') { throw 'Expected a .drnpoll file.' }
    $fields = Read-DrnPolicyObject $path 'Proposal'
    if ($fields.Count -ne 3 -or $fields['ProposalId'].ValueKind -ne 'String') {
        throw 'Expected only ProposalId, Question and Labels.'
    }
    $id = $fields['ProposalId'].GetString()
    if ($id -cnotmatch $idPattern -or $local.ContainsKey($id)) { throw 'Invalid or duplicate proposal ID.' }
    $local.Add($id, (Get-ProposalWording $fields $true))
}

$ids = [Collections.Generic.SortedSet[string]]::new($local.Keys, [StringComparer]::Ordinal)
$ids.UnionWith($old.Keys)
$ids.UnionWith($next.Keys)
$valid = $true
$results = foreach ($id in $ids) {
    $changed = $old.ContainsKey($id) -ne $next.ContainsKey($id)
    if ($old.ContainsKey($id) -and $next.ContainsKey($id)) {
        $changed = (Compare-ProposalWording $old[$id] $next[$id]) -ne 'ExactMatch'
    }
    $result = if (!$next.ContainsKey($id)) {
        if ($old.ContainsKey($id)) { 'Withdrawn' } else { 'Unreviewed' }
    } elseif (!$local.ContainsKey($id)) { 'MissingProposal' }
    else { Compare-ProposalWording $next[$id] $local[$id] }
    if ($result -in 'QuestionMismatch','LabelsMismatch','MissingProposal') { $valid = $false }
    [pscustomobject]@{ ProposalId = $id; Result = $result; ReviewChanged = $changed }
}
foreach ($row in $results) {
    $row | Add-Member -NotePropertyName CandidateValid -NotePropertyValue $valid -PassThru
}