#Requires -Version 7.0
# Preview explicit local copies only. No mount discovery or server access.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Salaries,
    [Parameter(Mandatory)][string] $Tax,
    [Parameter(Mandatory)][string] $JobId,
    [AllowEmptyCollection()][string[]] $ActiveJobIds
)

$ErrorActionPreference = 'Stop'
$idPattern = '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z'

. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

if ($JobId -cnotmatch $idPattern) { throw 'Expected a canonical job ID.' }
$inputs = @{ Salaries = $Salaries; Tax = $Tax }
if ($PSBoundParameters.ContainsKey('ActiveJobIds')) { $inputs.ActiveJobIds = $ActiveJobIds }
$snapshot = Read-DrnSalarySnapshot @inputs
Get-DrnSalaryQuote $snapshot $JobId
