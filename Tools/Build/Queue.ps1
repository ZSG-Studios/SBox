<#
.SYNOPSIS
  Waits for a build slot, runs a command, gives the slot back. See Tools/Build/README.md.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Role hud -Run "dotnet run --project ServerTests/X/X.csproj --artifacts-path .data_drn/build/hud/x"

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Queue.ps1 -Status
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$Role,
    [string]$Run,          # a PowerShell command line, run from the repository root
    [switch]$Acquire,      # for bash (queue.sh): prints a slot id and returns; -OwnerPid keeps it
    [switch]$Release,      # with -Id, or -Role for all of that role's
    [switch]$Status,
    [string]$Id,
    [int]$OwnerPid,
    [switch]$Priority,
    [switch]$Exclusive,
    [switch]$SelfLocking,  # for a script that creates drn-build.lock itself (Tools/Multiplayer, Tools/Ops/Perf)
    [double]$MemGB = 4,
    [double]$WaitMinutes = 240
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'BuildQueue.ps1')

if ($Status) {
    Invoke-DrnQueueState { param($s)
        $blocked = Update-DrnQueue $s
        $text = Get-DrnLockText
        "lock file: $(if ($null -eq $text) { 'free' } else { $text.Trim() })"
        if ($blocked) { "blocked: $blocked" }
        foreach ($t in $s.holders) { 'running  {0,-14} pid {1} for {2:0} min{3}' -f $t.role, $t.pid, ((Get-DrnAge $t.granted) / 60), $(if ($t.exclusive) { ' (alone)' }) }
        foreach ($t in @($s.waiters | Sort-Object @{ e = { [int]$_.priority }; Descending = $true }, @{ e = { [long]$_.seq } })) {
            'waiting  {0,-14} pid {1}{2}{3}' -f $t.role, $t.pid, $(if ($t.priority) { ' (priority)' }), $(if ($t.exclusive) { ' (alone)' })
        }
    }
    exit 0
}
if ($Release) {
    if (!$Id -and !$Role) { throw '-Release needs -Id or -Role' }
    if ($Id) { Exit-DrnBuild -Id $Id } else { Exit-DrnBuild -Role $Role.ToLowerInvariant() }
    exit 0
}
if (!$Role) { throw '-Role <your role> is required' }
if (!$Run -and !$Acquire) { throw 'Give -Run "<command>", -Acquire, -Release or -Status' }
if ($Acquire -and !$OwnerPid) { throw '-Acquire needs -OwnerPid (the script that will hold the slot)' }
if ($Run) { & (Join-Path $PSScriptRoot '../Sandbox/Warn-Lock.ps1') }

$want = @{ Role = $Role; Priority = $Priority; Exclusive = $Exclusive; SelfLocking = $SelfLocking; MemGB = $MemGB; WaitMinutes = $WaitMinutes }
if ($OwnerPid) { $want.OwnerPid = $OwnerPid }
$slot = Enter-DrnBuild @want
if ($Acquire) { "$slot"; exit 0 }

$code = 1
try {
    $script = "`$ProgressPreference = 'SilentlyContinue'; `$global:LASTEXITCODE = 0`n$Run`n`$ok = `$?; if (`$LASTEXITCODE) { exit `$LASTEXITCODE }; if (!`$ok) { exit 1 }; exit 0"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    $p = Start-Process powershell.exe -ArgumentList "-NoProfile -ExecutionPolicy Bypass -EncodedCommand $encoded" `
        -WorkingDirectory (Split-Path (Split-Path $PSScriptRoot)) -NoNewWindow -PassThru
    $null = $p.Handle
    # The command keeps the slot even if this wrapper is stopped.
    if ($slot) {
        Invoke-DrnQueueState { param($s)
            foreach ($t in $s.holders) { if ($t.id -eq $slot) { $t.childPid = $p.Id; $t.childStart = Get-DrnStart $p.Id } }
        }
    }
    $p.WaitForExit()
    $code = $p.ExitCode
} finally {
    if ($slot) { Exit-DrnBuild $slot }
}
exit $code
