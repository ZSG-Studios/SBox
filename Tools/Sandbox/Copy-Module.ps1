<#
.SYNOPSIS
    Copies the fetched Sandbox files into a stage made with git archive, which cannot hold it.
.DESCRIPTION
    Takes the files sandbox.lock of -Commit names from this working tree, each checked against that lock, into the
    top folders -Target already has. Fails when one is absent or differs. A commit without a lock needs nothing.
.EXAMPLE
    Tools/Sandbox/Copy-Module.ps1 -Target <stage> -Commit HEAD
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Target,
    [string]$Commit = 'HEAD'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Common.ps1')
if (!(git -C $root ls-tree --name-only $Commit -- Tools/Sandbox/sandbox.lock)) { return }
$temp = [IO.Path]::GetTempFileName()
try {
    cmd /c "git -C `"$root`" show `"${Commit}:Tools/Sandbox/sandbox.lock`" > `"$temp`""
    if ($LASTEXITCODE) { throw "git show of $Commit failed" }
    $lock = Read-SandboxLock $temp
} finally { Remove-Item -LiteralPath $temp -Force }
$Target = (Resolve-Path -LiteralPath $Target).Path
$tops = @{}; foreach ($d in Get-ChildItem -LiteralPath $Target -Directory -Force) { $tops[$d.Name] = $true }
$copied = 0; $bad = @()
foreach ($path in $lock.Files.Keys) {
    if (!$tops[($path -split '/')[0]] -and !($tops['Code'] -and $path.StartsWith('Editor/'))) { continue }
    $to = Join-Path $Target $path
    if (Test-Path -LiteralPath $to) { continue }
    $from = Join-Path $root $path
    if (!(Test-Path -LiteralPath $from) -or (Get-SandboxHash $from) -ne $lock.Files[$path]) { $bad += $path; continue }
    $null = [IO.Directory]::CreateDirectory((Split-Path $to))
    [IO.File]::Copy($from, $to)
    if ((Test-Path -LiteralPath "$from.meta") -and !(Test-Path -LiteralPath "$to.meta")) { [IO.File]::Copy("$from.meta", "$to.meta") }
    $copied++
}
if ($bad.Count) { throw "Sandbox: $($bad.Count) file(s) absent or different from the lock of $Commit, such as $($bad[0]). Run Tools/Sandbox/Setup.ps1." }
Write-Output "[sandbox] $copied files copied into the stage"
