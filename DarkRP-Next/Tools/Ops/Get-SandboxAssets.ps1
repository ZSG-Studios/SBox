<#
.SYNOPSIS
    Copies Sandbox's asset files from your own s&box install into this server folder.
.DESCRIPTION
    A DarkRP Next bundle holds our code and our own assets only. The Sandbox models, sounds and other assets a server
    also needs ship with s&box, so they come from your install. SANDBOX-FILES.txt in the server folder names them.
    Only absent files are written: nothing is overwritten, and the s&box install is only read. Safe to run again.
    SANDBOX-HASHES.txt, when the bundle has it, holds what each file was in the build of the release. Files that differ are
    named as a warning: your s&box is another version. That is not an error.
    Run it once after unpacking a bundle, and again after each new bundle. Exit code 1 when more than 1 in 100 files are missing.
.PARAMETER Into
    Where the files go. Cloud (default): <server>/.sbox/cloud, which the engine reads and never sends, because players load
    Sandbox from their own install; all of Sandbox's files that the engine itself opens (models, sounds, textures and so on) are copied.
    Assets (fallback): every file, and the server sends them to joining players. A server folder holds one or the other.
.PARAMETER SandboxFolder
    s&box's own Sandbox folder (<s&box>/addons/sandbox). Default: the first one found in your Steam libraries.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Get-SandboxAssets.ps1
#>
param(
    [string]$InstallRoot = (Split-Path (Split-Path $PSScriptRoot)),
    [string]$SandboxFolder,
    [ValidateSet('Assets', 'Cloud')][string]$Into = 'Cloud'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
$list = Join-Path $InstallRoot 'SANDBOX-FILES.txt'
if (!(Test-Path -LiteralPath $list)) { throw "No SANDBOX-FILES.txt in $InstallRoot. A copy from GitHub uses Tools/Sandbox/Setup.ps1 instead." }
if (!$SandboxFolder) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (!$steam) { $steam = Join-Path ${env:ProgramFiles(x86)} 'Steam' }
    $libraries = @($steam)
    $vdf = Join-Path $steam 'steamapps/libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf) { $libraries += [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value.Replace('\\', '\') } }
    $SandboxFolder = $libraries | ForEach-Object { Join-Path $_ 'steamapps/common/sbox/addons/sandbox' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$SandboxFolder) { throw 'No s&box found in your Steam libraries. Install s&box, or pass -SandboxFolder <s&box>/addons/sandbox.' }
}
$from = Join-Path $SandboxFolder 'Assets'
if (!(Test-Path -LiteralPath $from)) { throw "No Sandbox assets at $from" }
$from = (Resolve-Path -LiteralPath $from).Path
$targets = $DrnSandboxTargets
$to = [IO.Path]::GetFullPath((Join-Path $InstallRoot $targets[$Into])).TrimEnd('\') + '\'
# One folder, one way: what lies in Assets is sent to every player, so a second copy there would undo the Cloud way.
$other = @('Assets', 'Cloud' | Where-Object { $_ -ne $Into })[0]
$old = @(Get-DrnSandboxNames $InstallRoot $other | Where-Object { [IO.File]::Exists((Join-Path (Join-Path $InstallRoot $targets[$other]) $_)) })
if ($old.Count) {
    throw "$($old.Count) Sandbox files are already in $($targets[$other]) (first: $($old[0])). This server folder was filled with -Into $other. Unpack the bundle into an empty folder, or run with -Into $other."
}
$project = @(Get-ChildItem -LiteralPath $InstallRoot -Filter '*.sbproj' -File)
if ($Into -eq 'Assets' -and $project.Count -eq 1 -and ![IO.File]::ReadAllText($project[0].FullName).Contains('ui/*.png')) {
    Write-Warning 'This bundle was made for players who load Sandbox from their own s&box. Sending the files needs a bundle made with Test-DedicatedBundle.ps1 -ServeSandboxFiles; without it some Sandbox pictures are not sent.'
}
$names = @(Get-DrnSandboxNames $InstallRoot $Into)
# Players and the mount use all of the installed Sandbox, and its materials can be picked in the Q menu: a server that has
# only the listed files would lack those a newer s&box added. The list still decides what counts as missing.
if ($Into -eq 'Cloud') {
    $root = $from.TrimEnd('\') + '\'
    $listed = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($name in $names) { [void]$listed.Add($name) }
    $names += @(foreach ($file in [IO.Directory]::EnumerateFiles($root, '*_c', 'AllDirectories')) {
        $name = $file.Substring($root.Length).Replace('\', '/')
        if ($name -match $DrnSandboxEngineFiles -and $listed.Add($name)) { $name }
    })
}
$copied = 0; $there = 0; $lack = @()
foreach ($name in $names) {
    $target = [IO.Path]::GetFullPath((Join-Path $to $name))
    if (!$target.StartsWith($to, [StringComparison]::OrdinalIgnoreCase)) { throw "SANDBOX-FILES.txt names a file outside $($targets[$Into]): $name" }
    if ([IO.File]::Exists($target)) { $there++; continue }
    $source = Join-Path $from $name
    if (![IO.File]::Exists($source)) { $lack += $name; continue }
    $null = [IO.Directory]::CreateDirectory((Split-Path $target))
    [IO.File]::Copy($source, $target)
    $copied++
}
Write-Output "Sandbox files: $copied copied from $SandboxFolder, $there already there, $($lack.Count) not found."
$hashes = Join-Path $InstallRoot 'SANDBOX-HASHES.txt'
if (Test-Path -LiteralPath $hashes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $latin = [Text.Encoding]::GetEncoding(28591)
    $differ = @(foreach ($line in [IO.File]::ReadAllLines($hashes)) {
        if (!$line -or $line.StartsWith('#')) { continue }
        $want, $name = $line -split '  ', 2
        $file = [IO.Path]::GetFullPath((Join-Path $to $name))
        if (!$file.StartsWith($to, [StringComparison]::OrdinalIgnoreCase) -or ![IO.File]::Exists($file)) { continue }
        $bytes = [IO.File]::ReadAllBytes($file)
        # As the release hashed it (Get-SandboxHash): no NUL byte in the first 8000 means text, compared with LF.
        if ([Array]::IndexOf($bytes, [byte]0, 0, [Math]::Min($bytes.Length, 8000)) -lt 0) { $bytes = $latin.GetBytes($latin.GetString($bytes).Replace("`r`n", "`n")) }
        if (([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '') -ne $want) { $name }
    })
    if ($differ.Count) {
        Write-Warning "$($differ.Count) Sandbox files differ from the ones this release was built with. The server can run; they may look or behave differently."
        $differ | ForEach-Object { Write-Output "  differs: $_" }
    } else { Write-Output 'Sandbox files: the same as in the release.' }
} else { Write-Output 'No SANDBOX-HASHES.txt: file contents were not compared.' }
if (!$lack.Count) { exit 0 }
$lack | Select-Object -First 10 | ForEach-Object { Write-Output "  not found: $_" }
if ($lack.Count * 100 -le ($copied + $there)) {
    Write-Output 'Your s&box does not have these few files. The server can run; what uses them stays silent or invisible.'
    exit 0
}
Write-Output 'Too many files are missing: your s&box is older or newer than this release. Update s&box, then run this again.'
exit 1
