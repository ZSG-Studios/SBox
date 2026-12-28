<#
.SYNOPSIS
    The official Sandbox game mode at one Facepunch commit, as a folder. Prints its path.
.DESCRIPTION
    Uses ../SandboxBase/<commit> when it is there and its checksums hold. Otherwise fetches it: the sources from
    Facepunch's public repository, the compiled files from the public artifact manifest of the same commit, each checked
    against the manifest's checksum. The folder is never changed afterwards. Needs git and the internet for a fetch.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Commit, [string]$Folder)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot 'Common.ps1')
if ($Commit -notmatch '^[0-9a-f]{40}$') { throw 'Give the full 40-character Facepunch commit.' }
if (!$Folder) { $Folder = Join-Path (Split-Path (Split-Path (Split-Path $PSScriptRoot))) "SandboxBase\$($Commit.Substring(0, 9))" }
$sandbox = Join-Path $Folder 'addons\sandbox'
$aboutPath = Join-Path $Folder 'SNAPSHOT.txt'
$sums = Join-Path $Folder 'checksums.sha256'

if (Test-Path -LiteralPath $aboutPath) {
    $about = @{}; foreach ($line in Get-Content -LiteralPath $aboutPath) { $k, $v = $line -split ' ', 2; $about[$k] = $v }
    if ($about['master-commit'] -ne $Commit) { throw "$Folder holds Sandbox $($about['master-commit']), not $Commit" }
    if ((Get-FileHash -LiteralPath $sums).Hash -ne $about['checksums-sha256']) { throw "The checksum list does not match SNAPSHOT.txt in $Folder" }
    $listed = [IO.File]::ReadAllLines($sums)
    foreach ($line in $listed) {
        $hash, $file = $line -split '  ', 2
        $at = Join-Path $sandbox $file
        if (!(Test-Path -LiteralPath $at) -or (Get-FileHash -LiteralPath $at).Hash -ne $hash) { throw "$at was changed. Move $Folder away and run this again." }
    }
    if (@(Get-ChildItem -LiteralPath $sandbox -Recurse -File -Force).Count -ne $listed.Count) { throw "Files were added to $Folder" }
    return $sandbox
}
if (Test-Path -LiteralPath $Folder) { throw "$Folder exists without a SNAPSHOT.txt. Move it away." }

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$work = "$Folder.partial"
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$null = [IO.Directory]::CreateDirectory($work)
try {
    $git = Join-Path $work 'git'
    git init -q $git
    git -C $git config core.autocrlf false
    git -C $git config core.longpaths true
    git -C $git sparse-checkout set --no-cone "/$SandboxPath/"
    git -C $git fetch -q --depth 1 --filter=blob:none $SandboxRepository $Commit
    if ($LASTEXITCODE) { throw "Could not fetch $Commit from $SandboxRepository" }
    git -C $git -c "remote.origin.url=$SandboxRepository" checkout -q FETCH_HEAD
    if ($LASTEXITCODE) { throw 'git checkout failed' }
    $tree = git -C $git rev-parse "FETCH_HEAD:$SandboxPath"
    $null = [IO.Directory]::CreateDirectory((Join-Path $work 'addons'))
    [IO.Directory]::Move((Join-Path $git $SandboxPath), (Join-Path $work 'addons\sandbox'))

    $manifest = (New-Object Net.WebClient).DownloadString("$SandboxArtifacts/manifests/$Commit.json") | ConvertFrom-Json
    if ($manifest.commit -ne $Commit) { throw "The artifact manifest is for $($manifest.commit)" }
    $web = New-Object Net.WebClient
    foreach ($file in $manifest.files) {
        $path = $file.path.Replace('\', '/')
        if (!$path.StartsWith("$SandboxPath/") -or $path -match '(^|/)\.\.(/|$)') { continue }
        $at = Join-Path (Join-Path $work 'addons\sandbox') $path.Substring($SandboxPath.Length + 1)
        if (Test-Path -LiteralPath $at) { continue }
        $null = [IO.Directory]::CreateDirectory((Split-Path $at))
        $web.DownloadFile("$SandboxArtifacts/artifacts/$($file.sha256)", $at)
        if ((Get-FileHash -LiteralPath $at).Hash -ne $file.sha256) { throw "Checksum of $path does not match the manifest" }
    }
    Remove-Item -LiteralPath $git -Recurse -Force

    $base = (Get-Item -LiteralPath (Join-Path $work 'addons\sandbox')).FullName
    $lines = @(Get-ChildItem -LiteralPath $base -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
            (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.FullName.Substring($base.Length + 1).Replace('\', '/') })
    $utf8 = New-Object Text.UTF8Encoding $false
    [IO.File]::WriteAllText((Join-Path $work 'checksums.sha256'), ($lines -join "`n") + "`n", $utf8)
    $sum = (Get-FileHash -LiteralPath (Join-Path $work 'checksums.sha256')).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $work 'SNAPSHOT.txt'), "master-commit $Commit`nsandbox-tree $tree`nfiles $($lines.Count)`nchecksums-sha256 $sum`n", $utf8)
    [IO.Directory]::Move($work, $Folder)
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
$sandbox
