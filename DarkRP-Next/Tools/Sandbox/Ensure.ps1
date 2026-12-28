<#
.SYNOPSIS
    Before a build: Sandbox and the copies of Buildkit's tools are the locked ones, or the build stops and says why.
.DESCRIPTION
    Runs Check.ps1. When it passes, nothing else happens. Otherwise each file that fails is sorted:
      missing                                   -> fetched
      an untouched copy of an earlier lock      -> replaced ("outdated": the lock moved, this folder did not)
      a pulled compiled file (*_c) the editor rewrote -> replaced
      anything else (a hand edit, an added file, a link) -> the build stops, nothing written
    Fetching is Setup.ps1, always at the commits the locks name. The locks are never moved here: Pull.ps1 and Get-Addons.ps1 do that.
    If fetching fails, what was set aside is put back. DRN_MODULE_READY=1 skips it: a caller has just done it, or made a stage.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($env:DRN_MODULE_READY -eq '1') { exit 0 }
$root = Split-Path (Split-Path $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Common.ps1')

function Stop-Build([string[]]$Lines) {
    foreach ($line in $Lines) { Write-Output "[ensure] $line" }
    Write-Output '[ensure] BUILD STOPPED: the Sandbox or Buildkit files here are not the locked version. Nothing was changed.'
    exit 1
}
function Invoke-Tool([string]$Name) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $Name) | ForEach-Object { "$_" }
}

# Two builds at once must not fetch into one folder.
$mutex = New-Object Threading.Mutex $false, 'Local\drn-sandbox-ensure'
try { $null = $mutex.WaitOne() } catch [Threading.AbandonedMutexException] { }
$aside = Join-Path $root ".data_drn\tmp\sandbox-ensure\$([guid]::NewGuid().ToString('N'))"
$moved = @()
try {
    $said = @(Invoke-Tool 'Check.ps1')
    if (!$LASTEXITCODE) { $said | Select-Object -Last 1; exit 0 }

    $lock = Read-SandboxLock (Join-Path $PSScriptRoot 'sandbox.lock')
    $addons = Read-SandboxLock (Join-Path $PSScriptRoot 'addons.lock')
    if (!$lock.Files.Count -or !$addons.Files.Count) { Stop-Build 'sandbox.lock or addons.lock is absent or empty.' }

    # What earlier locks held, so an old copy can be told from a hand edit.
    $old = New-Object 'Collections.Generic.HashSet[string]'
    foreach ($file in 'Tools/Sandbox/sandbox.lock', 'Tools/Sandbox/addons.lock') {
        foreach ($commit in git -C $root log -n 40 --format=%H -- $file) {
            foreach ($line in git -C $root -c core.quotepath=off show "${commit}:$file") { if ($line -match '^[0-9a-f]{64}  ') { $null = $old.Add($line) } }
        }
    }
    $names = @{}
    foreach ($set in $lock, $addons) { foreach ($path in $set.Files.Keys) { $names[$path] = $set.Files[$path] } }
    $missing = @(); $replace = @(); $refused = @()
    foreach ($path in $names.Keys) {
        $at = Join-Path $root $path
        if (!(Test-Path -LiteralPath $at)) { $missing += $path; continue }
        # The editor writes the sidecars and Check.ps1 leaves an addon's alone.
        if ($path -match '\.meta$' -and $addons.Files.Contains($path)) { continue }
        $hash = Get-SandboxHash $at
        if ($hash -eq $names[$path]) { continue }
        if ($old.Contains("$hash  $path") -or ($path -match '^Assets/.*_c$' -and $lock.Files.Contains($path))) { $replace += $path } else { $refused += "edited here: $path" }
    }
    # Files the locked commit no longer has: only an untouched old copy may go.
    foreach ($line in $said) {
        if ($line -notmatch '^\[sandbox\] (added|link, not a copy|old Sandbox file|left over|hook not pulled|hook absent|not allowed): (.+)$') { continue }
        $path = $Matches[2]
        if ($Matches[1] -eq 'added' -and $old.Contains("$(Get-SandboxHash (Join-Path $root $path))  $path")) { $replace += $path } else { $refused += $line -replace '^\[sandbox\] ', '' }
    }
    if ($refused.Count) {
        Stop-Build (@($refused | Select-Object -First 20) + "$($refused.Count) file(s) need a decision. Take the edit or the file away; Tools/Sandbox/Check.ps1 lists them.")
    }

    Write-Output "[ensure] fetching at the locked commits: $($missing.Count) missing, $($replace.Count) outdated or rewritten"
    foreach ($path in $replace) {
        $to = Join-Path $aside $path
        $null = [IO.Directory]::CreateDirectory((Split-Path $to))
        [IO.File]::Move((Join-Path $root $path), $to)
        $moved += $path
    }
    $said = @(Invoke-Tool 'Setup.ps1')
    if ($LASTEXITCODE) {
        foreach ($path in $moved) {
            $at = Join-Path $root $path
            if (!(Test-Path -LiteralPath $at)) { [IO.File]::Move((Join-Path $aside $path), $at) }
        }
        $moved = @()
        $said | Select-Object -Last 15 | ForEach-Object { Write-Output "[ensure] $_" }
        Write-Output "[ensure] BUILD STOPPED: could not fetch Sandbox $($lock.Head.commit) or Buildkit $($addons.Head.commit). It needs ../SandboxBase and ../buildkit, or the internet; run Tools/Sandbox/Setup.ps1 to see it alone."
        exit 1
    }
    $said | Select-Object -Last 1
    exit 0
} finally {
    foreach ($path in $moved) {
        $at = Join-Path $root $path
        # Stopped halfway: nothing may be lost.
        if ($names.ContainsKey($path) -and !(Test-Path -LiteralPath $at)) { [IO.File]::Move((Join-Path $aside $path), $at) }
    }
    if (Test-Path -LiteralPath $aside) { Remove-Item -LiteralPath $aside -Recurse -Force -ErrorAction SilentlyContinue }
    $mutex.ReleaseMutex(); $mutex.Dispose()
}
