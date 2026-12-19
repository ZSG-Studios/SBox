<#
.SYNOPSIS
    Starts one s&box client that joins the local server from Start-LocalServer.ps1, minimised and never focused.

.DESCRIPTION
    Runs `sbox.exe -joinlocal +instanceid <Instance> +net_local_port <Port> -mcp`. With -joinlocal the engine connects to
    `local` (127.0.0.1:<Port>) once it has started, and uses a fake Steam ID (its base fake ID plus the instance id), so
    each index is its own DarkRP account. -mcp lets sbox-cli drive it: `sbox-cli --connect <pid>`.

    Team rules (CLAUDE.md "Safety"): a client is a rendered window, so hold the editor lock with your role name. The
    window opens with SW_SHOWMINNOACTIVE (minimised, not activated) and foreground changes are locked while it loads,
    the same way Tools/EditorSnapshot.ps1 launches the editor. Never give it focus or send it input.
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

if (-not ('DrnRelease.NoFocus' -as [type])) {
Add-Type -Namespace DrnRelease -Name NoFocus -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
[StructLayout(LayoutKind.Sequential)]
public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateProcess(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
[DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int cmd);
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool LockSetForegroundWindow(uint code);
public static int Start(string exe, string args, string dir)
{
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); si.dwFlags = 1; si.wShowWindow = 7;
    PROCESS_INFORMATION pi;
    if (!CreateProcess(exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, dir, ref si, out pi))
        throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    return pi.dwProcessId;
}
'@
}

[void][DrnRelease.NoFocus]::LockSetForegroundWindow(1)
try {
    $clientArgs = "-joinlocal +instanceid $Instance +net_local_port $Port -mcp"
    $id = [DrnRelease.NoFocus]::Start($sbox, $clientArgs, $SboxDir)
    $p = Get-Process -Id $id
    Add-Content -LiteralPath $list -Value "$id|$($p.StartTime.ToString('o'))|$Instance"
    Write-Host "Started client pid $id (instance $Instance): $sbox $clientArgs. Drive it only with: sbox-cli --connect $id"
    # Re-minimise without activating for two minutes, in case a window restores itself once loaded.
    $until = (Get-Date).AddMinutes(2)
    while ((Get-Date) -lt $until) {
        $p = Get-Process -Id $id -ErrorAction SilentlyContinue
        if (-not $p) { Write-Host "Client $id exited."; exit 1 }
        $w = $p.MainWindowHandle
        if ($w -ne [IntPtr]::Zero -and -not [DrnRelease.NoFocus]::IsIconic($w)) { [void][DrnRelease.NoFocus]::ShowWindowAsync($w, 7) }
        if ($w -ne [IntPtr]::Zero -and [DrnRelease.NoFocus]::GetForegroundWindow() -eq $w -and -not $warned) {
            $warned = $true; Write-Host 'WARNING: the client window became the foreground window. Stop the run; do not send it input.'
        }
        Start-Sleep -Milliseconds 500
    }
} finally { [void][DrnRelease.NoFocus]::LockSetForegroundWindow(2) }
exit 0
