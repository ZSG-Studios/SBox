#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $JobId,
    [Parameter(Mandatory)][string] $Instructions
)
$ErrorActionPreference = 'Stop'
if ($JobId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.job ID.'
}

# Match AddonMetadata.Plain, including format characters outside the BMP.
if ([string]::IsNullOrWhiteSpace($Instructions) -or $Instructions.Length -gt 240 -or
    $Instructions.Length -ne $Instructions.Trim().Length -or $Instructions.Contains('  ') -or
    $Instructions -match '[<>]|[^\S ]') {
    throw 'Expected one plain line of 1 to 240 UTF-16 units with single spaces.'
}
[void][Text.UTF8Encoding]::new($false, $true).GetByteCount($Instructions)
if (!$Instructions.IsNormalized()) { throw 'Use NFC-normalized instructions.' }
for ($i = 0; $i -lt $Instructions.Length; $i++) {
    if ([char]::GetUnicodeCategory($Instructions, $i) -in 'Control','Format','Surrogate') {
        throw 'Remove control and format characters from the instructions.'
    }
    if ([char]::IsHighSurrogate($Instructions[$i])) { $i++ }
}

$pack, $job = $JobId.Split('.')
$namespace = "${pack}agenda"
$ident = "${namespace}_briefs"
# Keep Windows device names out of the asset filename.
if ($job -match '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$') { $job = "_$job" }
$asset = "$namespace/briefs/$job.drnbrief"
$definition = [ordered]@{
    JobId = $JobId; Instructions = $Instructions
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Job Agenda" -Asset $asset -Definition $definition
