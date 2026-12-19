#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $JobId,
    [Parameter(Mandatory)][string] $DisplayName
)
$ErrorActionPreference = 'Stop'
if ($JobId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.job ID.'
}

if ($JobId -cin 'drn.citizen','drn.courier') { throw 'Choose a job ID distinct from the built-in jobs.' }
if ([string]::IsNullOrWhiteSpace($DisplayName) -or $DisplayName.Length -gt 48 -or
    $DisplayName.Length -ne $DisplayName.Trim().Length -or $DisplayName -match '[\p{Cc}<>]') {
    throw 'Expected a display name of up to 48 UTF-16 units without control characters, angle brackets or surrounding whitespace.'
}
[void][Text.UTF8Encoding]::new($false, $true).GetByteCount($DisplayName)

$pack, $job = $JobId.Split('.')
$ident = "${pack}_jobs"
$asset = "$ident/jobs/job_$job.drnjob"
$definition = [ordered]@{
    SchemaVersion = 1; JobId = $JobId; DisplayName = $DisplayName
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Jobs" -Asset $asset -Definition $definition
