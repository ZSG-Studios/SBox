<#
.SYNOPSIS
    The last check before an upload: the project file that is about to be opened for publishing.
.DESCRIPTION
    Refuses unless that file is the DarkRP Next project of the channel (organisation, name, Workshop item, no source
    files), references facepunch.sandbox next to the car packages darkrp_next.sbproj names and nothing else, and its
    Assets folder holds no Sandbox file and no compiled file of Buildkit's tools from before the last fetch. Reads only. Exit code 0 to publish, 1 not to.
.PARAMETER Project
    The .sbproj you are about to open in the editor.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-PublishProject.ps1 -Project "D:\upload\darkrp_next_dev.sbproj" -Channel DEV
#>
param(
    [Parameter(Mandatory)][string]$Project,
    [Parameter(Mandatory)][ValidateSet('DEV', 'Release')][string]$Channel,
    [string]$SboxDir
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'SandboxAssets.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir

$file = (Resolve-Path -LiteralPath $Project).Path
$p = [IO.File]::ReadAllText($file) | ConvertFrom-Json
$repo = [IO.File]::ReadAllText((Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'darkrp_next.sbproj')) | ConvertFrom-Json
$ident = if ($Channel -eq 'DEV') { 'darkrp_next_dev' } else { 'darkrp_next' }
$item = if ($Channel -eq 'DEV') { 3860518432L } else { 3860524690L }
$wrong = New-Object System.Collections.Generic.List[string]

if ($p.Org -cne 'zsg' -or $p.Ident -cne $ident) { $wrong.Add("it is $($p.Org).$($p.Ident), expected zsg.$ident") }
if ($p.Metadata.WorkshopId -ne $item) { $wrong.Add("its Workshop item is '$($p.Metadata.WorkshopId)', expected $item") }
if ($p.IncludeSourceFiles -ne $false) { $wrong.Add('IncludeSourceFiles is not false') }

if (!(Test-SandboxReference $p)) { $wrong.Add("PackageReferences does not list $ReleaseSandboxReference (players would have no Sandbox files)") }
$want = @($repo.PackageReferences) + $ReleaseSandboxReference
$have = @($p.PackageReferences | Where-Object { $_ })
$lack = @($want | Where-Object { $_ -ne $ReleaseSandboxReference -and $have -notcontains $_ })
$extra = @($have | Where-Object { $want -notcontains $_ })
if ($lack.Count) { $wrong.Add("PackageReferences lacks $($lack -join ', ')") }
if ($extra.Count) { $wrong.Add("PackageReferences has $($extra -join ', '), which darkrp_next.sbproj does not name") }

$assets = Join-Path (Split-Path $file) 'Assets'
if (!(Test-Path -LiteralPath $assets)) { $wrong.Add("there is no Assets folder beside it") }
else {
    $sandbox = Get-SandboxAssets $SboxDir
    $theirs = @(Get-SandboxLeaks $assets $sandbox $SboxDir)
    if ($theirs.Count) { $wrong.Add("Assets holds $($theirs.Count) Sandbox files: $(($theirs | Select-Object -First 8) -join ', ')") }
    # The list lies in this checkout; the folder checked here is usually a copy (Tools/Sandbox/Compiled.ps1).
    . (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/Compiled.ps1')
    $outdated = @(Get-OutdatedCopies (Split-Path (Split-Path $PSScriptRoot)) $assets)
    if ($outdated.Count) { $wrong.Add("Assets holds $($outdated.Count) compiled files older than their source: $(($outdated | Select-Object -First 8 | ForEach-Object { $_.Path }) -join ', '). Open the project once in the editor and copy them again") }
}

if ($wrong.Count) {
    $wrong | ForEach-Object { Write-Output "[publish-project] FAIL $_" }
    Write-Output "DO NOT PUBLISH $file"
    exit 1
}
Write-Output "[publish-project] zsg.$ident, item $item, references $($have -join ', '), no Sandbox file"
Write-Output "OK TO PUBLISH $file"
exit 0
