#Requires -Version 7.4
# Private authoring only. Public wording never opens a poll.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $ProposalId,
    [Parameter(Mandatory)][string] $Question,
    [Parameter(Mandatory)][ValidateCount(2,6)][string[]] $Labels
)
$ErrorActionPreference = 'Stop'
if ($ProposalId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.proposal ID.'
}

function Assert-ProposalText([string] $Field, [string] $Text, [int] $Limit) {
    if ([string]::IsNullOrWhiteSpace($Text) -or $Text.Length -gt $Limit -or
        $Text.Length -ne $Text.Trim().Length -or $Text.Contains('  ') -or $Text -match '[<>]|[^\S ]') {
        throw "Expected a plain $Field of 1 to $Limit UTF-16 units with single spaces."
    }
    [void][Text.UTF8Encoding]::new($false, $true).GetByteCount($Text)
    if (!$Text.IsNormalized()) { throw "Use NFC-normalized text for the $Field." }
    for ($i = 0; $i -lt $Text.Length; $i++) {
        if ([char]::GetUnicodeCategory($Text, $i) -in 'Control','Format','Surrogate') {
            throw "Remove control and format characters from the $Field."
        }
        if ([char]::IsHighSurrogate($Text[$i])) { $i++ }
    }
}

Assert-ProposalText question $Question 160
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($label in $Labels) {
    Assert-ProposalText label $label 48
    if (!$seen.Add($label)) { throw 'Proposal labels must be distinct even when ignoring case.' }
}

$pack, $proposal = $ProposalId.Split('.')
$ident = $pack + '_poll'
$device = '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'
$namespace = if ($pack -match $device) { "_$pack" } else { $pack }
if ($proposal -match $device) { $proposal = "_$proposal" }
$asset = "$namespace/polls/$proposal.drnpoll"
$definition = [ordered]@{
    ProposalId = $ProposalId; Question = $Question; Labels = $Labels
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Community Poll" -Asset $asset -Definition $definition
