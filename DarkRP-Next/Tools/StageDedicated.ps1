# Private local test bundle. Never publish this directory to Workshop.
# Runs in Windows PowerShell 5.1 and PowerShell 7 (server owners never need PowerShell 7). The fuller operator check is
# Tools/Release/Test-DedicatedBundle.ps1.
[CmdletBinding()]
param([string]$ExpectedPackage)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$rootPrefix = (Resolve-Path -LiteralPath $root).Path.TrimEnd('\') + '\'
# Ruling "Dedicated staging": never under .drn-data (live data). One folder, replaced by each run.
. (Join-Path $PSScriptRoot 'DataRoot.ps1')
$stage = Get-DrnData runs 'platform\dedicated'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
Remove-Item -LiteralPath "$stage.sha256" -ErrorAction SilentlyContinue
$project = 'darkrp_next.sbproj'
function Get-DedicatedInputs {
    $project
    foreach ($folder in 'Code','Assets','Localization','ProjectSettings') {
        $path = Join-Path $root $folder
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked folder $folder" }
        foreach ($entry in Get-ChildItem -LiteralPath $path -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path $entry" }
            if ($entry.PSIsContainer) { continue }
            $relative = $entry.FullName.Substring($rootPrefix.Length).Replace('\','/')
            if ($relative -match '(^|/)(obj|bin|\.git|\.vs|\.data_drn|\.drn-data|\.reference)/|\.(csproj|user|slnx|pdb)$') { continue }
            $relative
        }
    }
}
$files = @(Get-DedicatedInputs)
$expected = @{}
foreach ($relative in $files) {
    $expected.Add($relative, (Get-FileHash -LiteralPath (Join-Path $root $relative) -Algorithm SHA256).Hash)
}
$projectJson = [IO.File]::ReadAllText((Join-Path $root $project))
# ConvertFrom-Json may unwrap a single-element array on the pipeline.
if ($projectJson -notmatch '\A\s*\{') {
    throw 'Check dedicated launch mode and source settings before staging. Expected a project object.'
}
$metadata = $projectJson | ConvertFrom-Json
# Opt in when comparing the private project against a reviewed parent package.
if ($PSBoundParameters.ContainsKey('ExpectedPackage')) {
    $identity = "$($metadata.Org).$($metadata.Ident)"
    if ($metadata.Type -isnot [string] -or $metadata.Type -cne 'game' -or $metadata.Org -isnot [string] -or $metadata.Ident -isnot [string] -or
        $ExpectedPackage -cnotmatch '\A[^.\s]+\.[^.\s]+\z' -or $identity -cne $ExpectedPackage) {
        throw 'Dedicated project does not match the expected game package.'
    }
}
if ($metadata -isnot [System.Management.Automation.PSCustomObject] -or $metadata.Metadata -isnot [System.Management.Automation.PSCustomObject] -or
    $metadata.Metadata.LaunchMode -isnot [string] -or $metadata.Metadata.LaunchMode -cne 'DedicatedServerOnly' -or
    $metadata.IncludeSourceFiles -isnot [bool] -or $metadata.IncludeSourceFiles -or
    $metadata.Metadata.StartupScene -isnot [string] -or [string]::IsNullOrWhiteSpace($metadata.Metadata.StartupScene)) {
    throw 'Check dedicated launch mode and source settings before staging.'
}
foreach ($required in 'Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs','ProjectSettings/Networking.config',('Assets/' + $metadata.Metadata.StartupScene)) {
    if ($files -cnotcontains $required) { throw "Missing $required" }
}
$manifest = foreach ($relative in $files) {
    $from = Join-Path $root $relative
    $to = Join-Path $stage $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to)) | Out-Null
    [IO.File]::Copy($from,$to,$false)
    $hash = (Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash
    if ($hash -ne $expected[$relative]) { throw "Changed while staging $relative" }
    "$hash  $relative"
}
# Withhold the manifest if an earlier input changed while later files were copied.
$current = @(Get-DedicatedInputs)
if (Compare-Object $files $current -CaseSensitive) { throw 'Input paths changed during staging.' }
foreach ($relative in $current) {
    if ($expected[$relative] -ne (Get-FileHash -LiteralPath (Join-Path $root $relative) -Algorithm SHA256).Hash) {
        throw "Changed before sealing $relative"
    }
}
# UTF-8 without a BOM in both PowerShell editions.
[IO.File]::WriteAllLines("$stage.sha256", [string[]]$manifest, (New-Object Text.UTF8Encoding $false))
Write-Output "Private test snapshot of $($files.Count) files at $stage"
Write-Output "Manifest at $stage.sha256. No server started."
