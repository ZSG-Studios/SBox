<#
.SYNOPSIS
    Starts one minimised local s&box client only when foreground protection is available.

.DESCRIPTION
    Runs `sbox.exe -joinlocal +instanceid <Instance> +net_local_port <Port> -mcp`. With -joinlocal the engine connects to
    `local` (127.0.0.1:<Port>) once it has started, and uses a fake Steam ID (its base fake ID plus the instance id), so
    each index is its own DarkRP account. -mcp lets sbox-cli drive it: `sbox-cli --connect <pid>`.

    Team rules (CLAUDE.md "Safety"): a client is a rendered window, so hold the editor lock with your role name. The
    launcher requests SW_SHOWMINNOACTIVE and requires a foreground lock before creation. Windows can revoke
    that lock. Any observed foreground change during startup aborts this attempt. Never focus it or send input.
    -Stop stops only the clients this script started (pid and start time in localmp\clients.txt).

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Instance 1
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalClient.ps1 -Stop
#>
[CmdletBinding()]
param(
    [int]$Instance = 1,
    [int]$Port = 45333,
    [switch]$Stop,
    [string]$Role = 'platform',
    [string]$SboxDir = 'C:/Program Files (x86)/Steam/steamapps/common/sbox',
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetTempPath()) 'drn-platform/localmp')
)
$ErrorActionPreference = 'Stop'
$list = Join-Path $OutputRoot 'clients.txt'

if ($Stop) {
    if (Test-Path -LiteralPath $list) {
        foreach ($line in Get-Content -LiteralPath $list) {
            $rec = $line -split '\|'
            $p = Get-Process -Id ([int]$rec[0]) -ErrorAction SilentlyContinue
            if ($p -and $p.ProcessName -eq 'sbox' -and $p.StartTime.ToString('o') -eq $rec[1]) { Stop-Process -Id $p.Id -Force; Write-Host "Stopped client $($p.Id) (instance $($rec[2]))." }
        }
        Remove-Item -LiteralPath $list
    } else { Write-Host 'No clients started by this script.' }
    exit 0
}

$lock = Join-Path (Split-Path (Split-Path (Split-Path $PSScriptRoot))) '.drn-editor.lock'
if (-not (Test-Path -LiteralPath $lock) -or ((Get-Content -LiteralPath $lock -Raw).Trim() -ne $Role)) {
    throw "Hold the editor lock first ($lock must contain '$Role'). Rendered clients count as editor turns."
}
if ($Instance -lt 1) { throw '-Instance must be 1 or more (0 is the host).' }
$sbox = Join-Path $SboxDir 'sbox.exe'
if (-not (Test-Path -LiteralPath $sbox)) { throw "sbox.exe not found in $SboxDir" }
$null = New-Item -ItemType Directory -Force $OutputRoot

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
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); si.dwFlags = 1; si.wShowWindow = 7;
    PROCESS_INFORMATION pi;
    if (!CreateProcess(exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
        throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.hThread);
    return pi;
}
'@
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
    $clientArgs = "-joinlocal +instanceid $Instance +net_local_port $Port -mcp"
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
                    if (-not [DrnRelease.GuardedClient]::IsIconic($w)) {
                        Assert-DrnClientForeground $foreground
                        if ($finished -or -not [DrnRelease.GuardedClient]::ShowWindowAsync($w, 7)) {
                            throw 'Client minimisation unconfirmed. Stop the run.'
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
            -not [DrnRelease.GuardedClient]::IsIconic($w)) { throw 'Lost the minimised client window. Stop the run.' }
        Assert-DrnClientForeground $foreground
        $completed = $true
        Write-Host "Started client pid $id (instance $Instance): $sbox $clientArgs"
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
exit 0
