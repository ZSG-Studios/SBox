# Shared by Start-LocalServer.ps1 and Start-LocalClient.ps1 (dot-source it). Windows PowerShell 5.1.

# Sends one console command to a process that was started with -mcp.
function Send-DrnConsole([string]$Engine, [int]$ProcessId, [string]$Command) {
    # \u0020 keeps Windows PowerShell 5.1 from splitting the JSON argument at its spaces.
    $json = (@{ command = $Command } | ConvertTo-Json -Compress).Replace(' ', '\u0020').Replace('"', '\"')
    Invoke-DrnCli $Engine @('--connect', $ProcessId, '--call', 'instance_console_command', $json)
}

function Invoke-DrnCli([string]$Engine, [object[]]$CliArgs) {
    $cli = Join-Path $Engine 'bin/managed/sbox-cli.exe'
    if (-not (Test-Path -LiteralPath $cli)) { return $null }
    $ErrorActionPreference = 'Continue'
    & $cli @CliArgs 2>$null
}

# The process recorded as "pid|start time|...", or nothing when it has exited or the pid now belongs to another program.
function Get-DrnRecorded([string]$Line, [string]$ProcessName) {
    $rec = $Line.Trim() -split '\|'
    $p = Get-Process -Id ([int]$rec[0]) -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq $ProcessName -and $p.StartTime.ToString('o') -eq $rec[1]) { return $p }
}

# Asks the process to quit, and forces it only when it is still there after the wait. Returns 'quit' or 'forced'.
function Stop-DrnProcess([string]$Engine, $Process, [int]$WaitSeconds) {
    $null = Send-DrnConsole $Engine $Process.Id 'quit'
    if ($Process.WaitForExit($WaitSeconds * 1000)) { return 'quit' }
    Stop-Process -Id $Process.Id -Force
    $null = $Process.WaitForExit(10000)
    return 'forced'
}

function Test-DrnPortFree([int]$Port) {
    -not (@(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue).Count -or
        @(Get-NetUDPEndpoint -LocalPort $Port -ErrorAction SilentlyContinue).Count)
}

# First base port from $From (steps of 10) where the loopback, game and query ports (base, +1, +2) are all free.
function Find-DrnPort([int]$From = 46371) {
    for ($base = $From; $base -lt $From + 500; $base += 10) {
        if ((Test-DrnPortFree $base) -and (Test-DrnPortFree ($base + 1)) -and (Test-DrnPortFree ($base + 2))) { return $base }
    }
    throw "No three free ports from $From."
}

# Starts a server in its own console window, shown on the user's desktop without taking focus, with its output in
# files. Start-Process cannot do that: -WindowStyle Normal activates the window.
function Start-DrnShownServer([string]$Exe, [string]$Arguments, [string]$Directory, [string]$Out, [string]$Err) {
    if (-not ('DrnRelease.ShownServer' -as [type])) {
        Add-Type -Namespace DrnRelease -Name ShownServer -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
[StructLayout(LayoutKind.Sequential)]
public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool CreateProcess(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
[DllImport("kernel32.dll")] public static extern IntPtr GetStdHandle(int id);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
public static int Start(string exe, string args, string dir, IntPtr stdout, IntPtr stderr)
{
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si);
    si.dwFlags = 0x101; // STARTF_USESHOWWINDOW | STARTF_USESTDHANDLES
    si.wShowWindow = 4; // SW_SHOWNOACTIVATE
    si.lpTitle = "DarkRP Next local test server (output in server.out)";
    si.hStdInput = GetStdHandle(-10); si.hStdOutput = stdout; si.hStdError = stderr;
    PROCESS_INFORMATION pi;
    if (!CreateProcess(exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), IntPtr.Zero, IntPtr.Zero, true, 0x10 /* CREATE_NEW_CONSOLE */, IntPtr.Zero, dir, ref si, out pi))
        throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    return pi.dwProcessId;
}
'@
    }
    # Inheritable so the server writes to these files itself; others may still read them.
    $share = [IO.FileShare]'ReadWrite, Inheritable'
    $outFile = New-Object IO.FileStream($Out, [IO.FileMode]::Create, [IO.FileAccess]::Write, $share)
    try {
        $errFile = New-Object IO.FileStream($Err, [IO.FileMode]::Create, [IO.FileAccess]::Write, $share)
        try {
            $id = [DrnRelease.ShownServer]::Start($Exe, $Arguments, $Directory, $outFile.SafeFileHandle.DangerousGetHandle(), $errFile.SafeFileHandle.DangerousGetHandle())
        } finally { $errFile.Dispose() }
    } finally { $outFile.Dispose() }
    $p = Get-Process -Id $id
    $null = $p.Handle # keeps HasExited and ExitCode readable after it exits
    return $p
}

function Get-DrnJoinCount([string]$ServerLog) {
    if (-not (Test-Path -LiteralPath $ServerLog)) { return 0 }
    @(Select-String -LiteralPath $ServerLog -Pattern ' joined in ').Count
}
