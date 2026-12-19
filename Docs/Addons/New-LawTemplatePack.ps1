#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $TemplateId,
    [Parameter(Mandatory)][string] $SuggestedText
)
$ErrorActionPreference = 'Stop'
if ($TemplateId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.template ID.'
}

# Match AddonMetadata.Plain, including format characters outside the BMP.
if ([string]::IsNullOrWhiteSpace($SuggestedText) -or $SuggestedText.Length -gt 512 -or
    $SuggestedText.Length -ne $SuggestedText.Trim().Length -or $SuggestedText.Contains('  ') -or
    $SuggestedText -match '[<>]|[^\S ]') {
    throw 'Expected one plain line of 1 to 512 UTF-16 units with single spaces.'
}
[void][Text.UTF8Encoding]::new($false, $true).GetByteCount($SuggestedText)
if (!$SuggestedText.IsNormalized()) { throw 'Use NFC-normalized suggested text.' }
for ($i = 0; $i -lt $SuggestedText.Length; $i++) {
    if ([char]::GetUnicodeCategory($SuggestedText, $i) -in 'Control','Format','Surrogate') {
        throw 'Remove control and format characters from the suggested text.'
    }
    if ([char]::IsHighSurrogate($SuggestedText[$i])) { $i++ }
}

$pack, $template = $TemplateId.Split('.')
$ident = "${pack}_charter"
# Escape Windows device names only in the generated asset path.
$device = '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'
$namespace = if ($pack -match $device) { "_$pack" } else { $pack }
if ($template -match $device) { $template = "_$template" }
$asset = "$namespace/charter/$template.drnlaw"
$definition = [ordered]@{
    TemplateId = $TemplateId; SuggestedText = $SuggestedText
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack City Charter" -Asset $asset -Definition $definition
