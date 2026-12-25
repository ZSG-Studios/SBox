<#
Fails when code names a project asset that a published package would leave out (darkrp_next.sbproj has
PublishUsedAssetsOnly). Text walk only: no engine, no compile, writes nothing. Not a publish preview.

    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-PublishResources.ps1
    -Root <folder>   check another copy of the project
#>
param([string]$Root = (Split-Path (Split-Path $PSScriptRoot)))
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/ReleaseRules.ps1"
$project = [IO.File]::ReadAllText((Join-Path $Root 'darkrp_next.sbproj')) | ConvertFrom-Json
$gaps = @(Get-PublishGaps $Root $project)
if (!$gaps.Count) { 'PASSED: every asset path named in code is covered by Resources or a startup reference.'; exit 0 }
$gaps
"FAILED: $($gaps.Count) assets named in code would not be published. Add Resources rules to darkrp_next.sbproj (see Docs/Release/publish-resources.md)."
exit 1
