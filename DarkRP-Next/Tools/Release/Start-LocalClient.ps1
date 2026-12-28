<#
.SYNOPSIS
    Starts one local s&box client on the test server from Start-LocalServer.ps1 and confirms that it joined.

.DESCRIPTION
    Runs `sbox.exe -joinlocal +instanceid <Instance> ... -mcp +game "<staged copy>.sbproj"`. With -joinlocal the engine
    uses a fake Steam ID (its base fake ID plus the instance id), so each index is its own DarkRP account. +game is
    needed: without the staged copy the client reports "Package local.drnlocalmp wasn't found!". Port, password and
    project come from the server's record. After loading, the script waits for the server log to report the join and
    sends "connect local" once if it does not.

    Both modes open a 1280x720 window on your desktop, never minimised, without taking focus; click it to play.
    Default: for automated checks. Hold the editor lock with your role name. Startup aborts if the foreground window
    changes, so leave the desktop alone for the first two minutes.
    -Play: for a person. No lock, and you can use other windows while it loads.
    -Stop: sends "quit" to the clients this script started (localmp\clients.txt) and forces only those that stay.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Instance 1 -Play
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Stop
#>
[CmdletBinding()]
param(
    [int]$Instance = 1,
    # 0 = the port in the server record.
    [int]$Port = 0,
    [switch]$Stop,
    [switch]$Play,
    # The server's -Instance name, when it has one.
    [ValidatePattern('^[a-z0-9]{0,16}$')][string]$ServerInstance = '',
    # The staged copy's .sbproj. Default: the one in the server record.
    [string]$Project,
    [int]$LoadSeconds = 300,
    [int]$JoinSeconds = 60,
    [int]$QuitSeconds = 30,
    [string]$Role = 'platform',
    # Default: the local master build (ReleaseRules.ps1). A Steam engine is refused.
    [string]$SboxDir,
    [string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
if (!$OutputRoot) { $OutputRoot = Get-DrnData runs 'platform\localmp' }
$list = Join-Path $OutputRoot 'clients.txt'

. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'LocalRun.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir

if ($Stop) {
    if (Test-Path -LiteralPath $list) {
        foreach ($line in Get-Content -LiteralPath $list) {
            $p = Get-DrnRecorded $line 'sbox'
            if ($p) { Write-Host "Stopped client $($p.Id) (instance $(($line -split '\|')[2]), $(Stop-DrnProcess $SboxDir $p $QuitSeconds))." }
        }
        Remove-Item -LiteralPath $list
    } else { Write-Host 'No clients started by this script.' }
    exit 0
}

$lock = Join-Path (Split-Path (Split-Path (Split-Path $PSScriptRoot))) '.drn-editor.lock'
if (-not $Play -and (-not (Test-Path -LiteralPath $lock) -or ((Get-Content -LiteralPath $lock -Raw).Trim() -ne $Role))) {
    throw "Hold the editor lock first ($lock must contain '$Role'). Rendered clients count as editor turns."
}
if ($Instance -lt 1) { throw '-Instance must be 1 or more (0 is the host).' }

$serverRecord = Join-Path $OutputRoot $(if ($ServerInstance) { "server-$ServerInstance.pid" } else { 'server.pid' })
$password = ''
if (Test-Path -LiteralPath $serverRecord) {
    $rec = (Get-Content -LiteralPath $serverRecord -Raw).Trim() -split '\|'
    if (-not $Port) { $Port = [int]$rec[2] }
    $password = $rec[3]
    if (-not $Project) { $Project = $rec[4] }
}
if (-not $Port -or -not $Project) { throw "No server record at $serverRecord. Start the server first (Start-LocalServer.ps1 -Start), or pass -Port and -Project." }
if (-not (Test-Path -LiteralPath $Project)) { throw "Staged project not found: $Project" }
$sbox = Join-Path $SboxDir 'sbox.exe'
if (-not (Test-Path -LiteralPath $sbox)) { throw "sbox.exe not found in $SboxDir" }
$null = New-Item -ItemType Directory -Force $OutputRoot

$clientArgs = "-joinlocal +instanceid $Instance +net_local_port $Port" + $(if ($password) { " +password $password" }) + " -mcp +game `"$Project`" -sw -w 1280 -h 720"
$serverLog = Join-Path (Split-Path $Project) 'server.out'
$joinsBefore = Get-DrnJoinCount $serverLog

function Wait-DrnJoin([int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        if ((Get-DrnJoinCount $serverLog) -gt $joinsBefore) { return $true }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Confirm-DrnJoin($Client) {
    $ident = 'local.' + [IO.Path]::GetFileNameWithoutExtension($Project)
    $deadline = (Get-Date).AddSeconds($LoadSeconds)
    while ((Get-Date) -lt $deadline -and -not $Client.HasExited) {
        if ("$(Invoke-DrnCli $SboxDir @('--connect', $Client.Id, '--call', 'instance_status'))" -match [regex]::Escape($ident)) { break }
        if ((Get-DrnJoinCount $serverLog) -gt $joinsBefore) { break }
        Start-Sleep -Seconds 2
    }
    if ($Client.HasExited) { Write-Host "CLIENT $Instance CLOSED while loading."; return $false }
    if (Wait-DrnJoin $JoinSeconds) { Write-Host "CLIENT $Instance JOINED (pid $($Client.Id))."; return $true }
    Write-Host "Client $Instance is not in the city yet. Sending connect local."
    $null = Send-DrnConsole $SboxDir $Client.Id 'connect local'
    if (Wait-DrnJoin ($JoinSeconds * 2)) { Write-Host "CLIENT $Instance JOINED (pid $($Client.Id))."; return $true }
    Write-Host "CLIENT $Instance DID NOT JOIN. Read $serverLog"
    return $false
}

if (-not ('DrnRelease.GuardedClient' -as [type])) {
Add-Type -Namespace DrnRelease -Name GuardedClient -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
[StructLayout(LayoutKind.Sequential)]
public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateProcess(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
[DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
[DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr handle, uint code);
[DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint owner);
[DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int cmd);
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool LockSetForegroundWindow(uint code);
public static bool OwnsWindow(IntPtr window, int pid)
{
    uint owner;
    return GetWindowThreadProcessId(window, out owner) != 0 && owner == (uint)pid;
}
public static bool Running(IntPtr handle)
{
    uint result = WaitForSingleObject(handle, 0);
    if (result == 0) return false;
    if (result == 258) return true;
    throw new System.ComponentModel.Win32Exception();
}
public static void Abort(IntPtr handle)
{
    // Only the original CreateProcess handle, never another client or a recycled PID.
    if (WaitForSingleObject(handle, 0) == 0) return;
    if (!TerminateProcess(handle, 1) && WaitForSingleObject(handle, 0) != 0)
        throw new System.InvalidOperationException("Could not stop the new client. Stop the run and verify its exit.");
    if (WaitForSingleObject(handle, 5000) != 0)
        throw new System.InvalidOperationException("Client exit unconfirmed. Stop the run and verify its exit.");
}
public static PROCESS_INFORMATION Start(string exe, string args, string dir)
{
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); si.dwFlags = 1; si.wShowWindow = 4; // STARTF_USESHOWWINDOW, SW_SHOWNOACTIVATE
    PROCESS_INFORMATION pi;
    if (!CreateProcess(exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
        throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.hThread);
    return pi;
}
'@
}

if ($Play) {
    # Shown without focus. Windows is asked to keep the foreground where it is while the client loads; it lets go as
    # soon as the person clicks another window or presses Alt. A refusal means this process may not take focus anyway.
    $locked = [DrnRelease.GuardedClient]::LockSetForegroundWindow(1)
    try {
        $launched = [DrnRelease.GuardedClient]::Start($sbox, $clientArgs, $SboxDir)
        try {
            $client = Get-Process -Id $launched.dwProcessId
            $null = $client.Handle
        } finally { [void][DrnRelease.GuardedClient]::CloseHandle($launched.hProcess) }
        Add-Content -LiteralPath $list -Value "$($client.Id)|$($client.StartTime.ToString('o'))|$Instance"
        $joined = Confirm-DrnJoin $client
    } finally {
        if ($locked) { [void][DrnRelease.GuardedClient]::LockSetForegroundWindow(2) }
    }
    if ($joined) { exit 0 } else { exit 1 }
}

function Assert-DrnClientForeground([IntPtr]$Expected) {
    # Compare the whole foreground, including splash windows before MainWindowHandle exists.
    if ($Expected -eq [IntPtr]::Zero -or [DrnRelease.GuardedClient]::GetForegroundWindow() -ne $Expected) {
        throw 'Foreground changed or unavailable. Stop the run. Do not send input.'
    }
}

function Assert-DrnClientOwner {
    if ([string]::IsNullOrWhiteSpace($Role) -or -not (Test-Path -LiteralPath $lock) -or
        (Get-Content -LiteralPath $lock -Raw).Trim() -ne $Role) {
        throw 'Editor lock lost. Stop the run.'
    }
}

function New-DrnClientTimer { [Diagnostics.Stopwatch]::StartNew() }

function Invoke-DrnClientStartup {
    $client = $null
    $completed = $false
    $aborted = $false
    $foreground = [DrnRelease.GuardedClient]::GetForegroundWindow()
    if ($foreground -eq [IntPtr]::Zero -or -not [DrnRelease.GuardedClient]::LockSetForegroundWindow(1)) {
        throw 'Foreground protection unavailable. No client started. Do not take focus to retry.'
    }
    try {
        try {
            Assert-DrnClientOwner
            Assert-DrnClientForeground $foreground
            $client = [DrnRelease.GuardedClient]::Start($sbox, $clientArgs, $SboxDir)
            $id = $client.dwProcessId
            Assert-DrnClientForeground $foreground
            $p = Get-Process -Id $id
            $started = $p.StartTime.ToString('o')
            if ($p.ProcessName -ne 'sbox' -or -not [DrnRelease.GuardedClient]::Running($client.hProcess)) {
                throw "Cannot verify launched client $id. Stop the run."
            }
            Add-Content -LiteralPath $list -Value "$id|$started|$Instance"
            $timer = New-DrnClientTimer
            do {
                Assert-DrnClientForeground $foreground
                Assert-DrnClientOwner
                if (-not [DrnRelease.GuardedClient]::Running($client.hProcess)) {
                    throw "Client $id exited during startup. Stop the run."
                }
                $p.Refresh()
                $w = $p.MainWindowHandle
                $finished = $timer.Elapsed.TotalMinutes -ge 2
                if ($w -ne [IntPtr]::Zero) {
                    if (-not [DrnRelease.GuardedClient]::OwnsWindow($w, $id)) {
                        throw 'Client window ownership changed. Stop the run.'
                    }
                    if ([DrnRelease.GuardedClient]::IsIconic($w)) {
                        Assert-DrnClientForeground $foreground
                        # SW_SHOWNOACTIVATE also restores a minimised window without focusing it.
                        if ($finished -or -not [DrnRelease.GuardedClient]::ShowWindowAsync($w, 4)) {
                            throw 'Client window stayed minimised. Stop the run.'
                        }
                    }
                } elseif ($finished) {
                    throw 'No client window to verify. Stop the run.'
                }
                Assert-DrnClientForeground $foreground
                if (-not $finished) { Start-Sleep -Milliseconds 50 }
            } until ($finished)
        } catch {
            if ($null -ne $client) {
                [DrnRelease.GuardedClient]::Abort($client.hProcess)
                $aborted = $true
            }
            throw
        } finally {
            if (-not [DrnRelease.GuardedClient]::LockSetForegroundWindow(2)) {
                throw 'Foreground protection release failed. Stop the run.'
            }
        }
        Assert-DrnClientForeground $foreground
        Assert-DrnClientOwner
        if (-not [DrnRelease.GuardedClient]::Running($client.hProcess)) { throw "Client $id exited." }
        if (-not [DrnRelease.GuardedClient]::OwnsWindow($w, $id) -or
            [DrnRelease.GuardedClient]::IsIconic($w)) { throw 'Lost the visible client window. Stop the run.' }
        Assert-DrnClientForeground $foreground
        $completed = $true
        $script:startedId = $id
        Write-Host "Started client pid $id (instance $Instance)."
    } finally {
        if ($null -ne $client) {
            try {
                if (-not $completed -and -not $aborted) { [DrnRelease.GuardedClient]::Abort($client.hProcess) }
            } finally {
                [void][DrnRelease.GuardedClient]::CloseHandle($client.hProcess)
            }
        }
    }
}

Invoke-DrnClientStartup
if (Confirm-DrnJoin (Get-Process -Id $script:startedId)) { exit 0 } else { exit 1 }
